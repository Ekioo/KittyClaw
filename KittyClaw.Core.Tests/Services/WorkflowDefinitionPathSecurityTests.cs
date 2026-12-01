using KittyClaw.Core.Services;
using KittyClaw.Core.Tests.Helpers;

namespace KittyClaw.Core.Tests.Services;

public sealed class WorkflowDefinitionPathSecurityTests
{
    [Fact]
    public async Task Schedule_save_preserves_external_definition_behind_linked_root()
    {
        using var temp = new TempDir();
        using var outside = new TempDir();
        var projects = new ProjectService(temp.Path);
        var project = await projects.CreateProjectAsync("Linked schedules");
        var workspace = projects.ResolveWorkspacePath(project);
        var column = (await new ColumnService(projects).ListColumnsAsync(project.Slug))[0];
        var externalFolder = Path.Combine(outside.Path, $"column-{column.Id}");
        Directory.CreateDirectory(externalFolder);
        var externalFile = Path.Combine(externalFolder, "tasks.json");
        var original = $$"""{"version":1,"column":"column-{{column.Id}}","tasks":[]}""";
        await File.WriteAllTextAsync(externalFile, original);
        var link = Path.Combine(workspace, ".agents", "schedules");
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        CreateLink(link, outside.Path);
        try
        {
            var service = new ColumnScheduledTaskService(projects);
            var error = await Record.ExceptionAsync(() => service.SaveColumnAsync(project.Slug, column.Id,
            [new ColumnScheduledTask
            {
                Id = "synthetic", Name = "Synthetic task", Cron = "0 9 * * 1", TimeZoneId = TimeZoneInfo.Utc.Id,
                Actions = [new ColumnProcessorAction("create", new CreateTicketActionSpec { Title = "Synthetic" })],
            }]));
            Assert.Equal(original, await File.ReadAllTextAsync(externalFile));
            Assert.IsType<InvalidOperationException>(error);
        }
        finally { Directory.Delete(link); }
    }

    [Fact]
    public async Task Processor_save_preserves_external_definition_behind_linked_column()
    {
        using var temp = new TempDir();
        using var outside = new TempDir();
        var projects = new ProjectService(temp.Path);
        var project = await projects.CreateProjectAsync("Linked processor definition");
        var workspace = projects.ResolveWorkspacePath(project);
        var column = (await new ColumnService(projects).ListColumnsAsync(project.Slug))[0];
        var service = new ColumnProcessorService(projects, new ProjectSkillService(projects));
        await service.ListAsync(project.Slug);
        var externalFile = Path.Combine(outside.Path, "processor.json");
        var original = $$"""{"version":2,"column":"column-{{column.Id}}","name":"Synthetic external original","mission":"Synthetic mission","enabled":false}""";
        await File.WriteAllTextAsync(externalFile, original);
        var link = Path.Combine(workspace, ".agents", "processors", $"column-{column.Id}");
        CreateLink(link, outside.Path);
        try
        {
            var error = await Record.ExceptionAsync(() => service.SaveAsync(project.Slug, column.Id,
                "Synthetic replacement", "Synthetic mission", null, enabled: false, maxTurns: 10, availableSkills: [], recommendedSkills: [], requiredSkills: []));
            Assert.Equal(original, await File.ReadAllTextAsync(externalFile));
            Assert.IsType<InvalidOperationException>(error);
        }
        finally { Directory.Delete(link); }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Discovery_does_not_project_external_definitions(bool processor, bool directoryLink)
    {
        using var temp = new TempDir();
        using var outside = new TempDir();
        var f = await SetupAsync(temp);
        var path = await SaveDefinitionAsync(f.Projects, f.Slug, f.ColumnId, processor);
        var (link, external, original) = ReplaceWithLink(f.Workspace, path, outside.Path, directoryLink);
        try
        {
            if (processor)
                Assert.Empty(await new ColumnProcessorService(f.Projects, new ProjectSkillService(f.Projects)).ListAsync(f.Slug));
            else Assert.Empty(await new ColumnScheduledTaskService(f.Projects).ListAsync(f.Slug));
            Assert.Equal(original, await File.ReadAllTextAsync(external));
        }
        finally { RemoveLink(link, directoryLink); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Deletion_preserves_external_definition_behind_linked_column(bool processor)
    {
        using var temp = new TempDir();
        using var outside = new TempDir();
        var f = await SetupAsync(temp);
        var path = await SaveDefinitionAsync(f.Projects, f.Slug, f.ColumnId, processor);
        var (link, external, original) = ReplaceWithLink(f.Workspace, path, outside.Path, directoryLink: true);
        try
        {
            var error = processor
                ? await Record.ExceptionAsync(() => new ColumnProcessorService(f.Projects, new ProjectSkillService(f.Projects)).DeleteAsync(f.Slug, f.ColumnId))
                : await Record.ExceptionAsync(() => new ColumnScheduledTaskService(f.Projects).PrepareColumnDeletionAsync(f.Slug, f.ColumnId));
            Assert.Equal(original, await File.ReadAllTextAsync(external));
            Assert.IsType<InvalidOperationException>(error);
        }
        finally { RemoveLink(link, directory: true); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Discovery_does_not_follow_directory_cycles(bool processor)
    {
        using var temp = new TempDir();
        var f = await SetupAsync(temp);
        var path = await SaveDefinitionAsync(f.Projects, f.Slug, f.ColumnId, processor);
        var root = Path.GetDirectoryName(Path.GetDirectoryName(path)!)!;
        var link = Path.Combine(root, "cycle");
        CreateLink(link, root);
        try
        {
            if (processor)
                Assert.Single(await new ColumnProcessorService(f.Projects, new ProjectSkillService(f.Projects)).ListAsync(f.Slug).WaitAsync(TimeSpan.FromSeconds(5)));
            else Assert.Single(await new ColumnScheduledTaskService(f.Projects).ListAsync(f.Slug).WaitAsync(TimeSpan.FromSeconds(5)));
        }
        finally { Directory.Delete(link); }
    }

    [Fact]
    public async Task Legacy_processor_migration_does_not_create_an_external_definition()
    {
        using var temp = new TempDir();
        using var outside = new TempDir();
        var f = await SetupAsync(temp);
        var path = await SaveDefinitionAsync(f.Projects, f.Slug, f.ColumnId, processor: true);
        var folder = Path.GetDirectoryName(path)!;
        var root = Path.GetDirectoryName(folder)!;
        DeleteOwnedFolder(f.Workspace, folder);
        File.Delete(Path.Combine(root, ".source-of-truth-v1"));
        CreateLink(folder, outside.Path);
        try
        {
            var service = new ColumnProcessorService(f.Projects, new ProjectSkillService(f.Projects));
            var error = await Record.ExceptionAsync(() => service.ListAsync(f.Slug));
            Assert.False(File.Exists(Path.Combine(outside.Path, "processor.json")));
            Assert.IsType<InvalidOperationException>(error);
        }
        finally { Directory.Delete(folder); }
    }

    [Theory]
    [InlineData("processors", false)]
    [InlineData("processors", true)]
    [InlineData("schedules", false)]
    [InlineData("schedules", true)]
    public async Task Kit_import_refuses_linked_destinations_and_rolls_back_project_state(string kind, bool linkedColumn)
    {
        using var temp = new TempDir();
        using var outside = new TempDir();
        var f = await SetupAsync(temp);
        var skills = new ProjectSkillService(f.Projects);
        var processors = new ColumnProcessorService(f.Projects, skills);
        var columns = new ColumnService(f.Projects, processors);
        var pipelines = new PipelineService(f.Projects);
        var importer = new PipelineImportService(f.Projects, pipelines, columns, processors,
            new ProjectSecretVault(temp.Path, new TestSecretProtector()));
        var before = (await pipelines.ListAsync(f.Slug)).Select(p => p.Id).ToArray();
        var nextId = (await columns.ListColumnsAsync(f.Slug)).Max(c => c.Id) + 1;
        var root = Path.Combine(f.Workspace, ".agents", kind);
        var link = linkedColumn ? Path.Combine(root, $"column-{nextId}") : root;
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        var sentinel = Path.Combine(outside.Path, "sentinel.txt");
        await File.WriteAllTextAsync(sentinel, "Synthetic outside content");
        CreateLink(link, outside.Path);
        try
        {
            var archive = PipelineImportServiceTests.BuildKit(pythonScheduledTask: kind == "schedules");
            if (linkedColumn)
                await Assert.ThrowsAsync<InvalidOperationException>(() => importer.InstallAsync(f.Slug, archive, new()));
            else
            {
                var preview = await importer.AnalyzeAsync(f.Slug, archive);
                Assert.Contains(preview!.Blockages, issue => issue.Category == "linked-definition-root");
                await Assert.ThrowsAsync<PipelineImportRejectedException>(() => importer.InstallAsync(f.Slug, archive, new()));
            }
            Assert.Equal(before, (await pipelines.ListAsync(f.Slug)).Select(p => p.Id));
            Assert.Equal("Synthetic outside content", await File.ReadAllTextAsync(sentinel));
            Assert.Single(Directory.EnumerateFileSystemEntries(outside.Path, "*", SearchOption.AllDirectories));
            Assert.False(Directory.Exists(Path.Combine(f.Workspace, ".agents", "skills", "demo")));
        }
        finally { Directory.Delete(link); }
    }

    private static async Task<(ProjectService Projects, string Slug, string Workspace, int ColumnId)> SetupAsync(TempDir temp)
    {
        var projects = new ProjectService(temp.Path);
        var project = await projects.CreateProjectAsync("Definition boundary fixture");
        var column = (await new ColumnService(projects).ListColumnsAsync(project.Slug))[0];
        return (projects, project.Slug, projects.ResolveWorkspacePath(project), column.Id);
    }

    private static async Task<string> SaveDefinitionAsync(ProjectService projects, string slug, int columnId, bool processor)
    {
        if (processor)
        {
            var service = new ColumnProcessorService(projects, new ProjectSkillService(projects));
            await service.SaveAsync(slug, columnId, "Owned fixture", "Synthetic mission", null, false, 10, [], [], []);
            return await service.GetDefinitionPathAsync(slug, columnId);
        }
        var schedules = new ColumnScheduledTaskService(projects);
        await schedules.SaveColumnAsync(slug, columnId,
        [new ColumnScheduledTask
        {
            Id = "owned-fixture", Name = "Owned fixture", Cron = "0 9 * * 1", TimeZoneId = TimeZoneInfo.Utc.Id,
            Actions = [new ColumnProcessorAction("create", new CreateTicketActionSpec { Title = "Synthetic" })],
        }]);
        return await schedules.GetDefinitionPathAsync(slug, columnId);
    }

    private static (string Link, string External, string Original) ReplaceWithLink(
        string workspace, string path, string outside, bool directoryLink)
    {
        var original = File.ReadAllText(path).Replace("Owned fixture", "Synthetic outside marker", StringComparison.Ordinal);
        var external = Path.Combine(outside, Path.GetFileName(path));
        File.WriteAllText(external, original);
        if (!directoryLink)
        {
            File.Delete(path);
            File.CreateSymbolicLink(path, external);
            return (path, external, original);
        }
        var folder = Path.GetDirectoryName(path)!;
        DeleteOwnedFolder(workspace, folder);
        CreateLink(folder, outside);
        return (folder, external, original);
    }

    private static void DeleteOwnedFolder(string workspace, string folder)
    {
        Assert.StartsWith(Path.GetFullPath(workspace) + Path.DirectorySeparatorChar, Path.GetFullPath(folder));
        Assert.Equal(0, (int)(File.GetAttributes(folder) & FileAttributes.ReparsePoint));
        Directory.Delete(folder, recursive: true);
    }

    private static void RemoveLink(string path, bool directory)
    {
        Assert.NotEqual(0, (int)(File.GetAttributes(path) & FileAttributes.ReparsePoint));
        if (directory) Directory.Delete(path);
        else File.Delete(path);
    }

    private static void CreateLink(string link, string target)
    {
        if (OperatingSystem.IsWindows()) DurableWriteRouter.CreateDirectoryJunction(link, target);
        else Directory.CreateSymbolicLink(link, target);
    }
}
