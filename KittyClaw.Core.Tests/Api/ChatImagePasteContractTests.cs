using System.IO;
using System.Text.RegularExpressions;

namespace KittyClaw.Core.Tests.Api;

/// <summary>
/// Source-text contract tests for ticket #115 (image paste in chat). The plan in
/// comment #867 specifies the wiring across JS, Razor, contracts, endpoint,
/// runner, and service. Tests assert the contract on the committed source so
/// they are RED before the implementation lands and GREEN after.
/// </summary>
public class ChatImagePasteContractTests
{
    private static string LocateRepoFile(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException($"Could not locate {relative} from {AppContext.BaseDirectory}");
    }

    private static string Read(string relative) => File.ReadAllText(LocateRepoFile(relative));

    [Fact]
    public void Contracts_define_ChatImageDto_and_Images_field_on_ChatStartRequest()
    {
        var src = Read("KittyClaw.Web/Api/Contracts.cs");

        Assert.Matches(new Regex(@"record\s+ChatImageDto\s*\("), src);
        Assert.Contains("DataUrl", src);
        Assert.Contains("Mime", src);
        Assert.Contains("SizeBytes", src);

        // ChatStartRequest must expose an Images collection of ChatImageDto.
        Assert.Matches(new Regex(@"ChatStartRequest[\s\S]{0,400}?Images"), src);
        Assert.Matches(new Regex(@"IReadOnlyList<\s*ChatImageDto\s*>"), src);
    }

    [Fact]
    public void AgentRunContext_exposes_ImagePaths()
    {
        var src = Read("KittyClaw.Core/Automation/AgentRunner.cs");
        Assert.Matches(new Regex(@"AgentRunContext[\s\S]+?ImagePaths"), src);
        Assert.Matches(new Regex(@"IReadOnlyList<\s*string\s*>\??\s+ImagePaths"), src);
    }

    [Fact]
    public void AgentRunner_prompt_appends_attached_images_block_when_paths_present()
    {
        var src = Read("KittyClaw.Core/Automation/AgentRunner.cs");
        // Plan: BuildPromptAsync must emit an "[Attached images]" header listing the absolute paths.
        Assert.Contains("[Attached images]", src);
        // The block must be guarded by an ImagePaths null/empty check.
        Assert.Matches(new Regex(@"ImagePaths[\s\S]{0,200}?(Count\s*>\s*0|Any\(\)|!=\s*null)"), src);
    }

    [Fact]
    public void AgentRunner_cleans_up_image_temp_files_after_run()
    {
        var src = Read("KittyClaw.Core/Automation/AgentRunner.cs");
        // Plan: best-effort File.Delete on each ImagePaths entry after the process exits.
        Assert.Contains("CleanupImageTempFiles(ctx, ctx.ImagePaths)", src);
        Assert.Matches(new Regex(@"foreach[\s\S]{0,200}?paths[\s\S]{0,300}?File\.Delete"), src);
    }

    [Fact]
    public void ChatStart_endpoint_validates_images_and_returns_image_rejected_400()
    {
        var src = Read("KittyClaw.Web/Api/Endpoints.Chat.cs");
        // Plan: validation envelope uses error code "image_rejected".
        Assert.Contains("image_rejected", src);
        // Enforces a MIME allow-list (JPEG/PNG/GIF/WebP).
        Assert.Contains("image/png", src);
        Assert.Contains("image/jpeg", src);
        Assert.Contains("image/gif", src);
        Assert.Contains("image/webp", src);
        // Enforces a per-image size cap (5 MB) and a per-turn count cap (5).
        Assert.Matches(new Regex(@"5\s*\*\s*1024\s*\*\s*1024|5_?242_?880|5\s*\*\s*1_?048_?576"), src);
        // Returns 400 BadRequest on rejection.
        Assert.Matches(new Regex(@"Results\.BadRequest|StatusCode\s*=\s*400|return\s+BadRequest"), src);
    }

    [Fact]
    public void ChatStart_endpoint_writes_images_outside_the_repository_and_forwards_paths_to_runner()
    {
        var src = Read("KittyClaw.Web/Api/Endpoints.Chat.cs");
        // Temporary transport files must not dirty the project checkout, including after a crash.
        Assert.Contains("Path.GetTempPath()", src);
        Assert.DoesNotContain("Path.Combine(workspacePath, \".agents\", \"channel\", \"tmp\")", src);
        // Forwards to AgentRunContext.ImagePaths.
        Assert.Matches(new Regex(@"ImagePaths\s*="), src);
    }

    [Fact]
    public void ChatService_persists_images_column_for_history_rerender()
    {
        var src = Read("KittyClaw.Core/Services/ChatService.cs");
        // Plan: inline ALTER TABLE adds imagesJson column for history re-render.
        Assert.Matches(new Regex(@"ALTER\s+TABLE[\s\S]{0,200}?imagesJson", RegexOptions.IgnoreCase), src);
        Assert.Contains("JsonSerializer.Serialize(images)", src);
        Assert.Contains("DeserializeImages", src);
    }

    [Fact]
    public void Sent_images_are_returned_by_history_and_rendered_in_the_message_bubble()
    {
        var contracts = Read("KittyClaw.Web/Api/Contracts.cs");
        var endpoint = Read("KittyClaw.Web/Api/Endpoints.Chat.cs");
        var drawer = Read("KittyClaw.Web/Components/ChatDrawer.razor");

        Assert.Matches(new Regex(@"ChatMessageDto[\s\S]{0,300}?IReadOnlyList<\s*ChatImageDto\s*>\??\s+Images"), contracts);
        Assert.Contains("ChatService.DeserializeImages(r.ImagesJson)", endpoint);
        Assert.Contains("images: req.Images?", endpoint);
        Assert.Contains("data-testid=\"chat-message-images\"", drawer);
        Assert.Contains("data-testid=\"chat-message-image\"", drawer);
        Assert.Contains("new ChatMessage(\"user\", text, sentImages)", drawer);
        Assert.Contains("ChatService.DeserializeImages(row.ImagesJson)", drawer);
    }

    [Fact]
    public void ChatDrawer_razor_installs_paste_handler_and_wires_jsinvokable_callbacks()
    {
        var src = Read("KittyClaw.Web/Components/ChatDrawer.razor");
        Assert.Contains("chatDrawerInstallPasteHandler", src);
        Assert.Contains("OnImagePasted", src);
        Assert.Contains("OnImagePasteError", src);
        Assert.DoesNotContain("chat-paste-hint", src);
        // Per plan: image-only turn must be sendable (Send enabled when text empty but images attached).
        Assert.Matches(new Regex(@"_pendingImages[\s\S]{0,400}?Count\s*>\s*0|_pendingImages\.Count\s*>\s*0"), src);
    }

    [Fact]
    public void ChatDrawer_js_exports_paste_handler_with_mime_and_size_validation()
    {
        var src = Read("KittyClaw.Web/wwwroot/js/chat-drawer.js");
        Assert.Contains("chatDrawerInstallPasteHandler", src);
        // Reads clipboard items and filters images.
        Assert.Matches(new Regex(@"clipboardData[\s\S]{0,200}?items"), src);
        Assert.Matches(new Regex(@"image/"), src);
        // Per-image cap (5 MB) enforced client-side.
        Assert.Matches(new Regex(@"5\s*\*\s*1024\s*\*\s*1024|5242880|5_?242_?880"), src);
        // JSInvokable bridge.
        Assert.Contains("invokeMethodAsync", src);
        Assert.Contains("OnImagePasted", src);
        Assert.Contains("getData('text/plain')", src);
        Assert.Contains("OnImagePasteStarted", src);
        Assert.Contains("OnImagePasteCompleted", src);
        Assert.Contains("el.__pasteDotnetRef = dotnetRef", src);
        Assert.Contains("await bridge.invokeMethodAsync('OnImagePasteStarted'", src);
        Assert.Contains("await bridge.invokeMethodAsync('OnImagePasteCompleted'", src);
    }

    [Fact]
    public void ChatDrawer_js_snapshots_clipboard_files_synchronously_before_any_await()
    {
        var src = Read("KittyClaw.Web/wwwroot/js/chat-drawer.js");
        // Browsers neuter DataTransferItems once the paste handler returns, so getAsFile()
        // must run before the async pipeline starts — otherwise real pastes lose every image.
        var getAsFile = src.IndexOf("getAsFile()", StringComparison.Ordinal);
        var asyncStart = src.IndexOf("el.__acceptImageFiles(files)", StringComparison.Ordinal);
        Assert.True(getAsFile >= 0 && asyncStart > getAsFile,
            "getAsFile() must be called synchronously in the paste handler, before the async block");
        Assert.DoesNotContain("getAsFile", src[asyncStart..]);
    }

    [Fact]
    public void Blazor_hub_accepts_base64_image_payloads_larger_than_the_32kb_default()
    {
        var src = Read("KittyClaw.Web/Program.cs");
        // A 5 MB image becomes a ~6.7 MB base64 data URL crossing JS -> .NET interop; the
        // SignalR default of 32 KB kills the circuit and leaves paste preparation stuck.
        Assert.Contains("AddHubOptions", src);
        Assert.Matches(new Regex(@"MaximumReceiveMessageSize\s*=\s*10\s*\*\s*1024\s*\*\s*1024"), src);
    }

    [Fact]
    public void ChatDrawer_preserves_draft_until_start_succeeds_and_localizes_accessible_controls()
    {
        var src = Read("KittyClaw.Web/Components/ChatDrawer.razor");
        var post = src.IndexOf("PostAsJsonAsync($\"/api/projects/{ProjectSlug}/chat/start\"", StringComparison.Ordinal);
        var clear = src.IndexOf("_pendingImages.Clear();", post, StringComparison.Ordinal);
        Assert.True(post >= 0 && clear > post);
        Assert.Contains("role=\"alert\"", src);
        Assert.Contains("ChatImageRemove", src);
        Assert.Contains("_pasteLoading", src);
        Assert.Contains("EndStalledPasteAsync", src);
        Assert.Contains("TimeSpan.FromSeconds(10)", src);
    }

    [Fact]
    public void Active_session_injection_transmits_persists_and_clears_images_only_after_success()
    {
        var contracts = Read("KittyClaw.Web/Api/Contracts.cs");
        var endpoint = Read("KittyClaw.Web/Api/Endpoints.Runs.cs");
        var drawer = Read("KittyClaw.Web/Components/ChatDrawer.razor");

        Assert.Matches(new Regex(@"SteerRunRequest[\s\S]{0,200}?Images"), contracts);
        Assert.Contains("PersistChatImagesAsync(req.Images", endpoint);
        Assert.Contains("new ChatMessageImage(i.DataUrl", endpoint);
        Assert.Contains("[Attached images]", endpoint);

        var inject = drawer.IndexOf("private async Task Inject()", StringComparison.Ordinal);
        var post = drawer.IndexOf("/steer\"", inject, StringComparison.Ordinal);
        var clear = drawer.IndexOf("_pendingImages.Clear();", post, StringComparison.Ordinal);
        Assert.True(inject >= 0 && post > inject && clear > post,
            "Injected images must remain retryable until the steer endpoint accepts them");
        Assert.Contains("new ChatMessage(\"inject\", text, sentImages)", drawer);
        Assert.Contains("images = imagesPayload", drawer);
        var injectRender = drawer.IndexOf("msg.Role == \"inject\"", StringComparison.Ordinal);
        var injectImage = drawer.IndexOf("data-testid=\"chat-message-image\"", injectRender, StringComparison.Ordinal);
        Assert.True(injectRender >= 0 && injectImage > injectRender,
            "Injected images must render in their corresponding stream message");
    }

    [Fact]
    public void ChatDrawer_places_paste_state_and_previews_above_the_prompt_box()
    {
        var src = Read("KittyClaw.Web/Components/ChatDrawer.razor");
        Assert.Contains("<ConversationComposer", src);
        Assert.Contains("class=\"chat-paste-tray\"", src);
        var shared = Read("KittyClaw.Web/Components/ConversationComposer.razor");
        var composer = shared.IndexOf("class=\"chat-composer", StringComparison.Ordinal);
        var tray = shared.IndexOf("@Tray", composer, StringComparison.Ordinal);
        var prompt = shared.IndexOf("class=\"chat-input-area", composer, StringComparison.Ordinal);

        Assert.True(composer >= 0 && tray > composer && prompt > tray);
        Assert.Contains("aria-live=\"polite\"", src);
    }

    [Fact]
    public void App_css_styles_paste_previews_and_error_banner()
    {
        var src = KittyClaw.Core.Tests.Helpers.AppCssHelper.ReadAll();
        Assert.Contains(".chat-paste-preview", src);
        Assert.Contains(".chat-paste-error", src);
        Assert.Contains(".chat-paste-tray", src);
        Assert.Contains(".chat-composer", src);
    }
}
