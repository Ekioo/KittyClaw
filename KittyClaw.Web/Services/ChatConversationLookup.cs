using KittyClaw.Core.Automation;
using KittyClaw.Core.Models;
using KittyClaw.Core.Services;
using KittyClaw.Web.Api;

namespace KittyClaw.Web.Services;

public sealed class ChatConversationLookup(
    ProjectService projects, MemberService members, ChatService chats, SessionRegistry sessions, AgentRunRegistry runs)
{
    public async Task<ChatTargetsResponse?> GetTargetsAsync(string slug)
    {
        if (await projects.GetProjectAsync(slug) is null) return null;

        var targets = new List<ChatTargetDto> { new("owner-chat", "KittyClaw", "claude") };
        foreach (var member in await members.ListMembersAsync(slug))
            targets.Add(new(member.Slug, member.Name, "member"));

        return new(await chats.LastTargetAsync(slug), targets);
    }

    public async Task<ChatModelResponse?> GetModelAsync(string slug, string target, bool? hasMessages = null)
    {
        var project = await projects.GetProjectAsync(slug);
        if (project is null) return null;

        var (model, effort) = sessions.GetLastChatOptions(projects.ResolveWorkspacePath(project), target);
        if (model is null && (hasMessages ?? await chats.AnyAsync(slug, target)))
            model = runs.LastCompletedForChatTarget(slug, target)?.Model;

        return new(model, ModelEffort.Effective(model ?? ClaudeModelCatalog.DefaultModel, effort));
    }

    public ActiveChatResponse GetActive(string slug, string target)
    {
        var group = $"chat:{slug}:{target}";
        var active = runs.ActiveForProject(slug).FirstOrDefault(run => run.ConcurrencyGroup == group);
        return new(active?.RunId, active is null && runs.LastInterruptedForChatTarget(slug, target) is not null);
    }
}
