using System.Collections.Concurrent;
using System.Diagnostics;
using KittyClaw.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace KittyClaw.Core.Services;

public sealed record TicketWorktree(string Path, string Branch, int RootTicketId, string RepositoryPath);
public sealed record TicketWorktreeState(string Path, string Branch, int RootTicketId, bool Exists, bool IsDirty, string? Error);

/// <summary>Resolves and creates the canonical Git worktree used by a ticket family.</summary>
public sealed class TicketWorktreeService(ProjectService projects, TicketService tickets)
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> CreationGates =
        new(StringComparer.OrdinalIgnoreCase);

    public async Task<TicketWorktree?> ResolveAsync(string projectSlug, int ticketId, CancellationToken ct)
    {
        var project = await projects.GetProjectAsync(projectSlug)
            ?? throw new InvalidOperationException($"Project '{projectSlug}' does not exist.");
        if (!project.WorktreesEnabled)
            return null;
        if (string.IsNullOrWhiteSpace(project.IntegrationBranch))
            throw new InvalidOperationException("Configure the integration branch in the project worktree settings before starting work.");

        var rootTicketId = await ResolveRootTicketIdAsync(projectSlug, ticketId);
        var repositoryRoot = projects.ResolveRepositoryPath(project);
        var branch = $"ticket/{rootTicketId}";
        var repositoryName = Path.GetFileName(Path.TrimEndingDirectorySeparator(repositoryRoot));
        var parent = Directory.GetParent(repositoryRoot)?.FullName
            ?? throw new InvalidOperationException($"Git repository '{repositoryRoot}' has no parent directory.");
        var path = Path.GetFullPath(Path.Combine(parent, $"{repositoryName}.worktrees", $"ticket-{rootTicketId}"));
        var key = $"{repositoryRoot}|{rootTicketId}";
        var gate = CreationGates.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));

        await gate.WaitAsync(ct);
        try
        {
            var existing = FindRegisteredWorktree(repositoryRoot, path);
            if (existing is not null)
            {
                var existingBranch = ParseLocalBranch(existing, path);
                VerifyWorktree(path, existingBranch);
                if (!string.Equals(existingBranch, branch, StringComparison.Ordinal))
                    VerifyCleanWorktree(path);
                return new TicketWorktree(path, existingBranch, rootTicketId, repositoryRoot);
            }

            if (Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).Any())
                throw new InvalidOperationException($"Canonical worktree path '{path}' already exists but is not registered with Git.");

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var branchExists = RunGit(repositoryRoot, ["show-ref", "--verify", "--quiet", $"refs/heads/{branch}"], throwOnError: false).ExitCode == 0;
            if (branchExists)
                RunGit(repositoryRoot, ["worktree", "add", path, branch]);
            else
                RunGit(repositoryRoot, ["worktree", "add", "-b", branch, path, project.IntegrationBranch!]);

            VerifyWorktree(path, branch);
            return new TicketWorktree(path, branch, rootTicketId, repositoryRoot);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<int> ResolveRootTicketIdAsync(string projectSlug, int ticketId)
    {
        var visited = new HashSet<int>();
        var currentId = ticketId;
        while (true)
        {
            if (!visited.Add(currentId))
                throw new InvalidOperationException($"Ticket parent cycle detected at ticket #{currentId}.");
            var ticket = await tickets.GetTicketAsync(projectSlug, currentId)
                ?? throw new InvalidOperationException($"Ticket #{currentId} does not exist in project '{projectSlug}'.");
            if (ticket.ParentId is not int parentId)
                return currentId;
            currentId = parentId;
        }
    }

    /// <summary>Lists registered ticket worktrees without creating or changing them.</summary>
    public async Task<IReadOnlyList<TicketWorktree>> ListRegisteredAsync(string projectSlug)
    {
        var project = await projects.GetProjectAsync(projectSlug)
            ?? throw new InvalidOperationException($"Project '{projectSlug}' does not exist.");
        var repositoryRoot = projects.ResolveRepositoryPath(project);
        var output = RunGit(repositoryRoot, ["worktree", "list", "--porcelain"]).Output;
        var result = new List<TicketWorktree>();
        string? currentPath = null;
        foreach (var line in output.Replace("\r", "").Split('\n'))
        {
            if (line.StartsWith("worktree ", StringComparison.Ordinal))
            {
                currentPath = Path.GetFullPath(line[9..]);
                continue;
            }
            if (currentPath is null || !line.StartsWith("branch refs/heads/", StringComparison.Ordinal))
                continue;
            var directoryName = Path.GetFileName(Path.TrimEndingDirectorySeparator(currentPath));
            if (directoryName.StartsWith("ticket-", StringComparison.Ordinal)
                && int.TryParse(directoryName[7..], out var rootTicketId)
                && string.Equals(currentPath, GetCanonicalPath(repositoryRoot, rootTicketId),
                    StringComparison.OrdinalIgnoreCase))
                result.Add(new(currentPath, line[18..], rootTicketId, repositoryRoot));
        }
        return result;
    }

    public async Task<IReadOnlyList<int>> ListTerminalRootTicketsAsync(string projectSlug)
    {
        await using var db = projects.GetProjectDb(projectSlug);
        return await (from ticket in db.Tickets
            join column in db.BoardColumns on ticket.ColumnId equals column.Id
            where ticket.ParentId == null
                && (column.Role == ColumnRole.Success || column.Role == ColumnRole.Failure)
            select ticket.Id)
            .ToListAsync();
    }

    private static string? FindRegisteredWorktree(string repositoryRoot, string desiredPath)
    {
        var output = RunGit(repositoryRoot, ["worktree", "list", "--porcelain"]).Output;
        string? currentPath = null;
        foreach (var line in output.Replace("\r", "").Split('\n'))
        {
            if (line.StartsWith("worktree ", StringComparison.Ordinal))
                currentPath = Path.GetFullPath(line[9..]);
            else if (currentPath is not null && line.StartsWith("branch ", StringComparison.Ordinal)
                && string.Equals(currentPath, desiredPath, StringComparison.OrdinalIgnoreCase))
                return line[7..];
            else if (line.Length == 0)
                currentPath = null;
        }
        return null;
    }

    private static string GetCanonicalPath(string repositoryRoot, int rootTicketId)
    {
        var repositoryName = Path.GetFileName(Path.TrimEndingDirectorySeparator(repositoryRoot));
        var parent = Directory.GetParent(repositoryRoot)?.FullName
            ?? throw new InvalidOperationException($"Git repository '{repositoryRoot}' has no parent directory.");
        return Path.GetFullPath(Path.Combine(parent, $"{repositoryName}.worktrees", $"ticket-{rootTicketId}"));
    }

    private static void VerifyWorktree(string path, string branch)
    {
        var topLevel = Path.GetFullPath(RunGit(path, ["rev-parse", "--show-toplevel"]).Output.Trim());
        if (!string.Equals(topLevel, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Git resolved '{path}' to unexpected worktree '{topLevel}'.");
        var actualBranch = RunGit(path, ["branch", "--show-current"]).Output.Trim();
        if (!string.Equals(actualBranch, branch, StringComparison.Ordinal))
            throw new InvalidOperationException($"Worktree '{path}' uses branch '{actualBranch}', expected '{branch}'.");
    }

    private static string ParseLocalBranch(string reference, string path)
    {
        const string prefix = "refs/heads/";
        if (!reference.StartsWith(prefix, StringComparison.Ordinal) || reference.Length == prefix.Length)
            throw new InvalidOperationException($"Worktree '{path}' is not registered on a local branch.");
        return reference[prefix.Length..];
    }

    private static void VerifyCleanWorktree(string path)
    {
        var status = RunGit(path, ["status", "--porcelain"]);
        if (!string.IsNullOrWhiteSpace(status.Output))
            throw new InvalidOperationException(
                $"Worktree '{path}' uses a non-canonical branch and contains uncommitted changes.");
    }

    private static GitResult RunGit(string workingDirectory, IReadOnlyList<string> arguments, bool throwOnError = true)
    {
        try
        {
            var startInfo = new ProcessStartInfo("git")
            {
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            startInfo.Environment["LC_ALL"] = "C";
            foreach (var argument in arguments) startInfo.ArgumentList.Add(argument);
            var execution = ProcessRunner.RunAsync(startInfo, TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
            if (execution.TimedOut)
                throw new InvalidOperationException($"Git command timed out: git {string.Join(' ', arguments)}");
            var result = new GitResult(execution.ExitCode ?? -1, execution.Stdout, execution.Stderr);
            if (throwOnError && result.ExitCode != 0)
                throw new InvalidOperationException($"Git command failed ({result.ExitCode}): git {string.Join(' ', arguments)}\n{result.Error.Trim()}");
            return result;
        }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            throw new InvalidOperationException($"Git command failed to start in '{workingDirectory}': {ex.Message}", ex);
        }
    }
    public async Task<TicketWorktreeState?> InspectAsync(string projectSlug, int ticketId)
    {
        var project = await projects.GetProjectAsync(projectSlug)
            ?? throw new InvalidOperationException($"Project '{projectSlug}' does not exist.");

        var rootTicketId = await ResolveRootTicketIdAsync(projectSlug, ticketId);
        var repositoryRoot = projects.ResolveRepositoryPath(project);
        // A new project can enable worktrees before its workspace has a repository.
        // Check ancestors too: Git supports both parent repositories and .git files.
        // Existing metadata must still be inspected so corruption remains an error.
        var repository = RunGit(repositoryRoot, ["rev-parse", "--git-dir"], throwOnError: false);
        if (repository.ExitCode == 128
            && repository.Error.Contains("not a git repository", StringComparison.Ordinal)
            && !HasGitMetadata(repositoryRoot))
            return null;
        var branch = $"ticket/{rootTicketId}";
        var repositoryName = Path.GetFileName(Path.TrimEndingDirectorySeparator(repositoryRoot));
        var parent = Directory.GetParent(repositoryRoot)?.FullName
            ?? throw new InvalidOperationException($"Git repository '{repositoryRoot}' has no parent directory.");
        var path = Path.GetFullPath(Path.Combine(parent, $"{repositoryName}.worktrees", $"ticket-{rootTicketId}"));
        var registered = FindRegisteredWorktree(repositoryRoot, path);
        if (registered is null)
            return new(path, branch, rootTicketId, false, false, null);
        try
        {
            branch = ParseLocalBranch(registered, path);
        }
        catch (InvalidOperationException ex)
        {
            return new(path, branch, rootTicketId, true, false, ex.Message);
        }
        var status = RunGit(path, ["status", "--porcelain"], throwOnError: false);
        return new(path, branch, rootTicketId, true, !string.IsNullOrWhiteSpace(status.Output),
            status.ExitCode == 0 ? null : status.Error.Trim());
    }

    private sealed record GitResult(int ExitCode, string Output, string Error);

    private static bool HasGitMetadata(string path)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var ceilings = (Environment.GetEnvironmentVariable("GIT_CEILING_DIRECTORIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(Path.IsPathFullyQualified)
            .Select(directory => Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)))
            .ToHashSet(comparison);
        var workspace = new DirectoryInfo(path);
        for (var directory = workspace; directory is not null; directory = directory.Parent)
        {
            // Match Git's search boundary before considering an ancestor's metadata.
            if (!ReferenceEquals(directory, workspace)
                && ceilings.Contains(Path.TrimEndingDirectorySeparator(directory.FullName)))
                return false;
            try
            {
                File.GetAttributes(Path.Combine(directory.FullName, ".git"));
                return true;
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
        return false;
    }
}
