# Changelog

All notable changes to KittyClaw.

## [v0.35.2] — 2026-12-17

Refresh model choices and improve Windows reconnections.

### Highlights

Copilot users can select Kimi K3.1 Pro where their plan allows it. Existing workflows keep their saved model IDs. If a provider has retired your model, choose a replacement before the next run.

### Added

- Animate ticket covers using images from descriptions and attachments.
- Estimate token costs for saved Mistral Large 3 configurations using historical rates.

### Changed

- Remove retired Copilot choices including Claude Fable 5, Gemini 3.8 Flash, Gemini 4 Argon and Grok 4.6.
- Hide GPT-5.6 Sol and Terra in Codex and deprecated Large 3, Medium and Devstral Small choices in Vibe.

### Fixed

- Rediscover the Codex desktop executable when an update removes its cached version directory.
- Stop the Windows remote connector when its host exits abruptly and reuse identical verified executables during reconnection.

---

## [v0.35.1] — 2026-12-13

Keep Windows conversations usable and handle unreadable project vaults.

### Highlights

Current-format vaults keep secret names visible when their values can no longer be decrypted. Readable older vaults upgrade automatically on the next read. Names in older vaults that are already unreadable still require the original key.

### Fixed

- Keep conversation drawers below native Windows window controls.
- Stop agent runs with a specific vault error before provider launch when a project vault cannot be opened, leaving the vault file intact.
- Show known secret names from current-format vault metadata when decryption fails, and prevent edits until vault access is restored.

---

## [v0.35] — 2026-12-13

Simplify projects and refresh agent model choices.

### Highlights

Project member management and manual ticket assignment are removed. New instruction chats select a model directly. Existing member and assignment records are removed during project database migration; integrations using member endpoints or assignee fields must be updated.

### Added

- Offer GPT-6.3 Astra in Codex, Mistral Large 4 in Vibe, and GPT-6.3 Astra, Claude Fable, and Gemini 4 Neon in Copilot selectors.

### Changed

- Refresh estimated model prices, including GPT-5.6, older selectable Claude models, Grok 4.3, and GLM 5.4; prefer the current DeepSeek Flash alias.

### Fixed

- Detect Codex in registered Windows app packages.
- Allow clearing a configured project integration branch.

### Security

- Prevent ticket data from expanding program-action secret environment bindings.

### Removed

- **Breaking API change:** remove project members, manual ticket assignments, member endpoints, and assignee fields.
- Remove automatic and manual creation of project release analysis tickets and the associated project settings.

---

## [v0.34] — 2026-12-06

Add ticket images and make agent conversations load faster.

### Highlights

Paste images into ticket descriptions, or attach and insert them through REST and MCP. Assisted ticket creation now exposes model and image controls. Instruction chat opens with recent history, accepts drafts while restoring the session, and loads older messages on demand. A shared model catalog discovers providers after startup and caches Ollama results across projects.

API and MCP history reads now use bounded pages. List responses change from bare arrays to `{ items, pagination }`; clients must read the new envelope and follow its navigation metadata. Ticket details default to five comments and five activities, run details to five buffered events, and chat messages use an older-message cursor. Refresh MCP tool schemas after upgrading. See `docs/rest-api.md` and `docs/mcp.md` for defaults, limits and examples.

### Added

- Inline ticket images through paste, REST attachment upload with `inline=true`, and MCP `insert_ticket_image`, including project-scoped previews and safe retries.
- Model and image controls in assisted ticket creation, with pasted-image drafts preserved when reopening the form.
- Independent ticket-history pages, merged activity pages, and pagination for ticket lists, runs, column executions and approval histories.
- A load-older-messages control in instruction chat, with translations in all eight supported languages.

### Changed

- **Breaking API/MCP change:** paginated list reads return `items` and `pagination` instead of an array. Numbered lists expose totals and `nextPage`; chat messages expose `nextBeforeId`. There is no unlimited history option.
- Discover conversation models in the background after HTTP startup, reuse provider probes, cache Ollama models by endpoint, and refresh explicitly from project settings or `?refresh=true`.
- Save worktree activation immediately from project settings and report a missing integration branch before creating a worktree.
- Add Mistral GLM 5.3 consumption cost estimates and complete migration-wizard translations.

### Fixed

- Complete ticket-image paste and save messages in all eight supported languages.
- Respect Git's repository-discovery limits when inspecting worktrees, while still reporting damaged metadata inside the workspace.
- Preserve image attachment links in ticket descriptions and discussions when transferring tickets between projects.
- Keep drafts editable during session restoration and preserve the selected conversation model while background discovery completes.
- Allow access to column execution history beyond the previous 200-entry cutoff.

### Security

- Reject existing symbolic links and reparse points along workflow-definition save, deletion, migration and pipeline-kit installation paths. Discovery skips linked definitions outside the configured workspace boundary.

---

## [v0.33.2] — 2026-11-28

Attach files to tickets and approve remote agents from your own browser.

### Highlights

Keep briefs and deliverables with the ticket, displayed as clickable file rows below its description. The attachment API supports uploads up to 100 MiB, downloads, removal and safe retries without duplicate files. Owners can approve a headless agent through the account portal with 2FA, select project permissions and expiry, and revoke the resulting token. Pairing uses a fixed portal URL and a separate confirmation code; links contain no secret or token.

### Added

- Ticket attachment API, local storage, English/French file rows, and local file-location actions.
- Attachment deletion, deferred orphan cleanup, idempotent upload retries and attachment-preserving project transfers.
- Headless agent API pairing and project-scoped bearer access through authenticated remote entry points. Pairing requires the corresponding account portal update.

### Changed

- Document attachment storage, size limits, retry behavior and remote agent authorization.
- Exclude local verification scratch and attachment staging from repository tracking.

### Fixed

- Complete attachment and workspace-pipeline import translations for all eight supported languages.
- Preserve remote access boundaries: API tokens do not grant MCP, account management or instance configuration access.

---

## [v0.32.3] — 2026-11-27

Import workspace pipelines with a single clear confirmation.

### Highlights

Choose to import a detected pipeline and it installs directly. When the kit declares executable actions such as Python, the same short confirmation describes those capabilities and authorizes them, without opening the detailed kit-review dialog. No script runs during import.

### Changed

- Replace the onboarding import review with one concise import-and-allow confirmation.
- Show import or activation issues on the board without another modal.

### Fixed

- Apply confirmed Python and other declared action permissions during workspace import.
- Keep archive validation and missing-credential or prerequisite checks intact.

---

## [v0.32.2] — 2026-11-27

Review existing workspace pipelines and their execution approvals during project creation.

### Highlights

Creating a project now detects pipeline kits in the selected folder even when the workflow assistant is skipped. A separate confirmation lists the files, then opens the standard import review so the owner can inspect actions, grant individual approvals such as Python execution, and confirm installation.

### Changed

- Ask for an explicit import decision before creating the project in both guided and skipped setup.
- Explain the independent workflow-help and pipeline-import choices in English and French.
- Review scheduled-task actions alongside processor actions before approving an import.

### Fixed

- Keep existing workspace pipelines discoverable after skipping workflow help.
- Preserve executable-action approval and activation requirements when importing detected kits.
- Replace the raw missing-approval notice with an actionable import review; keep pipelines disabled when approvals are withheld.

---

## [v0.32.1] — 2026-11-27

Recover released public addresses and authenticate managed tunnel ownership.

### Highlights

Released tunnel names can be claimed again after server cleanup. KittyClaw clears a confirmed revoked address and lets the owner explicitly activate Internet access with a fresh tunnel identity.

### Fixed

- Send server-verifiable account ownership when registering and reconnecting managed tunnels.
- Clear the public URL and disable remote access when the broker confirms tunnel revocation; keep retired credentials unusable and generate a fresh identity on explicit activation.
- Preserve pipeline-kit JEV configuration and validate ticket-creation destinations and parent references.

---

## [v0.32] — 2026-11-26

Live tunnel activation and native Claude Code ticket tracking.

### Highlights

Activate or resume Internet access without restarting KittyClaw. Remote account and access links now show authenticated status pages instead of an unexplained forbidden response. An optional Claude Code plugin adds ticket selection, work-prompt preparation, and reviewed result publication inside Claude Code.

### Added

- Native Claude Code ticket-tracking plugin, available from the repository marketplace with Claude Code 2.1.332 or later. Publication remains an explicit user action and preserves the ticket's current column.
- Account-authenticated, read-only association and connection summaries for LAN and tunnel browsers.

### Changed

- Start the dedicated tunnel origin at runtime while keeping existing local requests and agent work running.
- Match access-mode radios, public-address fields, and consent controls to the application theme.
- Use explicit status labels for remote setup links while keeping ownership and access changes local-only.

### Fixed

- Retry tunnel activation after an internal port conflict without restarting the application.
- Preserve the assigned tunnel hostname and local API boundary during first activation and subsequent pause/resume operations.
- Clarify that skipping template setup also skips automatic workspace pipeline-kit import.
- Revalidate active remote sessions every monitoring cycle without delaying revocation through the positive authentication cache.

---

## [v0.31] — 2026-11-26

Experimental macOS installers, portable scheduled tasks, and unified instance access.

### Highlights

Install KittyClaw on Apple Silicon or Intel Macs with .NET included and Velopack updates. macOS packages remain experimental, ad-hoc signed and not notarized, without requiring an Apple Developer subscription. Release publication now validates and includes Windows and both macOS architectures together.

### Added

- Experimental macOS installers, portable application bundles, and architecture-specific update feeds, verified on native GitHub Actions runners.
- Portable scheduled tasks and cross-platform workflow actions, with REST API and MCP management.
- Protected account association with the central portal and account two-factor authentication for LAN and managed tunnel access.
- Project initials avatars with dark and light color variants.
- Import workspace pipeline kits when creating a project.

### Changed

- Unify instance access into local, network, and Internet modes, with access controls centralized in Advanced settings.
- Apply access-mode radio selections directly and improve account navigation and recovery.
- Make guided workflow onboarding optional when creating a project.
- Update Mistral estimated token rates.

### Security

- Prevent project templates, automatic context, and processor memory from traversing linked workspace paths.

---

## [v0.30.1] — 2026-11-21

Audited security hardening and GPT-6.2 token cost estimates.

### Highlights

Harden workflow actions, dashboard files, project skills, and secret redaction. Update the build SDK to include runtime security fixes and add estimated token costs for GPT-6.2 models.

### Changed

- Add estimated token costs for GPT-6.2 models.
- Require .NET SDK 10.0.404 and verify the installer's embedded ASP.NET Core security minimum.

### Security

- Pass PowerShell action inputs as literal arguments and reserved environment values instead of interpolating untrusted text into scripts.
- Validate HTTP action destinations against the actual connection and bypass default proxies for protected requests.
- Reject linked dashboard and project skill paths, and prevent pipeline skill reuse through symbolic links or reparse points.
- Keep dashboard migration and script paths within the dashboard directory.
- Redact decoded provider JSON string values, including equivalent Unicode escape sequences, before publishing or storing events.

---

## [v0.30] — 2026-11-18

GitHub Copilot CLI support, clearer model selection, and updated provider models.

### Highlights

Use GitHub Copilot CLI as an agent provider and choose models from a shared picker with colored vendor logos. New chats default to the recommended model of an installed provider, while undetected providers stay out of model pickers.

### Added

- GitHub Copilot CLI provider detection, agent dispatch, and model support.
- Claude Fable 5.2 and updated provider model catalogs with estimated token costs.

### Changed

- Share a model picker with colored vendor logos across chats, dashboards, processors, and project settings.
- Default new chats to the recommended model of an installed provider and hide undetected providers in model pickers.

### Fixed

- Refresh the board after internal ticket column changes.

### Security

- Prevent tool input from bypassing approval hooks before effects are executed.

---

## [v0.29.1] — 2026-11-01

Consistent desktop headers, restored dictation, and faster project settings.

### Highlights

Keep the web layout in the Windows app with window controls integrated into the existing header. Headers stay visible while scrolling, and project settings open before provider discovery completes.

### Changed

- Load project settings diagnostics and provider catalogs after the first interactive render.

### Fixed

- Remove duplicate desktop branding and preserve page header layout without an extra title bar.
- Keep desktop headers pinned while scrolling and remove the empty scrollbar gutter on utility pages.
- Work around the WebView2 speech service regression that interrupts dictation with a network error.
- Preserve the saved fallback model while provider catalogs load.

---

## [v0.29] — 2026-11-01

Persistent project navigation, editable speech dictation, and clearer mobile workflows.

### Highlights

Move between projects with a persistent, resizable sidebar and a compact mobile navigation drawer. Dictate editable text in ticket comments and chats, customize project icon themes, and manage pipelines directly from project workflows.

### Added

- Editable speech dictation in ticket comments and chat composers.
- Persistent, resizable project sidebar and mobile navigation drawer.
- Configurable project icon themes.
- Pipeline and ticket deletion from project workflows.

### Changed

- Unify page headers and compact the project header on mobile.
- Refine sidebar controls and project navigation.

### Fixed

- Preserve the selected pipeline and view when returning from project settings.
- Paginate ticket timelines across all activity types.
- Correct dynamic kanban column header alignment.

---

## [v0.28] — 2026-10-30

Configurable network access filtering, GPT-6.1 Terra, and more reliable ticket creation.

### Highlights

Control direct remote access with an optional IP and CIDR allowlist, and select GPT-6.1 Terra with token cost estimates. Ticket creation preserves the intake conversation until the ticket is created and better respects the requested language and acceptance criteria.

### Added

- Optional persistent IPv4/IPv6 and CIDR allowlist for direct network access, with immediate enforcement on active connections.
- GPT-6.1 Terra in the Codex model selector and cost estimates.

### Changed

- Update the pinned .NET SDK to 10.0.403.

### Fixed

- Preserve ticket intake conversations until ticket creation completes.
- Correct assisted ticket language, project labels, and acceptance criteria.
- Restore mobile kanban page scrolling.

### Security

- Bound CLI version and RTK probes and ticket worktree Git subprocesses, and cap or discard captured output.
- Stream repository file hashes to avoid loading entire files into memory.

---

## [v0.27.2] — 2026-10-27

More reliable project setup, provider installation, and Windows navigation.

### Highlights

Create projects in empty folders, create workspace folders directly in the picker, and return to the board after viewing uploaded images in the Windows app.

### Added

- Folder creation in the workspace picker.
- Automated availability checks for provider installation links.

### Fixed

- Allow project creation in empty folders and cover project creation browser journeys.
- Correct provider installation links and Windows back navigation for uploaded images.

### Security

- Bound Git subprocess execution and pipe completion, and preserve binary output during durable file transfers.

---

## [v0.27.1] — 2026-10-26

Remove the duplicate logo in the Windows desktop header.

### Highlights

The Windows desktop header now shows a single KittyClaw logo while preserving browser navigation branding.

### Fixed

- Hide the global navigation logo link when the Windows desktop shell supplies its own logo.

---

## [v0.27] — 2026-10-26

Conversational ticket creation, project release reviews, and clearer navigation.

### Highlights

Create tickets through the shared chat drawer, analyze and apply deeper AI improvements, and review project releases with focused kanban views. Persistent global navigation and consistent page layouts make project tools easier to reach.

### Added

- Conversational ticket creation and AI improvement analysis and application through the UI, REST API, and MCP.
- Project release reviews, ticket focus options, and ticket URL copying with sub-kanban context.
- Per-conversation model effort selection, resizable chat drawers, and acceptance criterion review states.
- Per-run working folders, project folder shortcuts, and a temporary storage overview.

### Changed

- Keep global navigation available across pages and unify utility page headers and responsive widths.
- Load ticket comments in batches and display activity timestamps in the browser's local timezone.
- Preserve existing project roles and members without seeding legacy role templates.
- Consolidate architecture documentation under docs and add Grok 4.6 and 4.7 cost estimates.

### Fixed

- Correct Windows desktop logo sizing, network setup navigation, model picker groups, and column display names.
- Route dashboard tile saves through durable writes and correct API documentation contracts.
- Complete ticket intake translations in all supported languages and update the timeline display regression check.

### Security

- Block executable URL schemes in rendered Markdown.
- Prevent command injection when creating Windows dependency junctions.

---

## [v0.26] — 2026-10-24

Persistent agent questions, a redesigned Windows desktop, and Simplified Chinese support.

### Highlights

Agents can ask durable questions with multiple-choice answers, wait for the owner, and resume processing after an answer. A borderless Windows window keeps navigation in a persistent toolbar, while dedicated mobile layouts and unified conversations improve everyday project work.

### Added

- Persistent ticket questions, owner answers, and processor resumption through the UI, REST API, and MCP.
- Borderless Windows desktop window with a persistent toolbar and localized tray menus and update notifications.
- Simplified Chinese localization and automatic system language detection.

### Changed

- Unify agent conversations across project instructions, run logs, and dashboard tile creation.
- Simplify project navigation, add dedicated mobile layouts, and refine project creation.
- Separate AI ticket improvement from scoped ticket breakdown.
- Remove the legacy automation engine and associated unused code.

### Fixed

- Preserve JEV review continuity during ticket startup.
- Keep conversation drawers below the Windows toolbar and preserve toolbar styling after logo navigation.
- Correct ticket recovery overflow and dashboard example focus and hover styles.

### Security

- Harden browser responses, local documentation requests, file intake, and secret handling.
- Bound native secret processes and server-sent event subscriber queues.

---

## [v0.25.2] — 2026-10-24

Security hardening for remote access and untrusted project content.

### Highlights

This security update prevents script injection through Markdown attributes, protects the local API from cross-origin browser actions, revokes sessions on logout, and isolates failed-login cooldowns by source address. Existing authenticator enrollment and public instance URLs remain compatible.

### Security

- Reject active Markdown attributes across chats, ticket descriptions and comments, agent logs, and dashboards while preserving rich text formatting.
- Validate browser origins before granting local API trust and reject cross-site form actions against localhost.
- Revoke the signed-out session on the server, persist revocation across restarts, and close its active remote transports without signing out other devices.
- Apply failed-login cooldowns per verified source address so one source cannot globally block valid logins.

### Verification

- Added regression coverage for the four security issues and compatibility with existing enrollment and session data.
- Verified a real Cloudflare tunnel with trusted HTTPS, authenticator login, interactive Blazor, uploads, logout, and pause/resume.

---

## [v0.25] — 2026-10-24

Public instance URLs, smartphone access, and clearer column workflows.

### Highlights

Opted-in installations can open a stable HTTPS address through Cloudflare, choose an available public name, and display a QR code for smartphone access. The invitation-only beta keeps authenticator login mandatory and requires the host PC to remain running.

Column configuration follows the ticket journey from entry checks to processing, evidence, routing, and final actions. Explicit execution states improve recovery, while optional AI ticket improvements remain editable before saving.

### Added

- Invitation-only public instance access with a verified Cloudflare connector, local activation, pause/resume, and a stable address per installation.
- Optional public address names and locally generated QR codes in settings and the access setup page.
- Editable AI proposals for ticket descriptions and acceptance criteria, available from ticket actions and board context menus.
- A column workflow editor organized by processing phase, with explicit agent, JEV triage, and evidence-review modes.

### Changed

- Track column execution through explicit states and transitions, and preserve saved settings for inactive processing stages.
- Present ticket diagnostics as collapsible context and simplify board cards.
- Keep JEV context within budget by selecting recent comments.

### Fixed

- Restore network login origin handling and provide mobile-friendly six-digit code entry with automatic submission.
- Load tickets promptly when their activity history is large, and restore initial column and acceptance criteria content.
- Preserve column visit counters when transferring tickets and their sub-tickets between projects.
- Complete new feature translations in every supported language and repair malformed column-editor accents.
- Restore the normal cursor over empty board columns.

### Security

- Keep the public tunnel origin separate from localhost trust, require authenticator sessions for remote UI and API access, and revoke sessions when access is paused.
- Keep Cloudflare account credentials in the provisioning service; installations receive only their own protected connector identity.

---
## [v0.24] — 2026-10-23

Authenticator QR enrollment, reliable processor sessions, and explicit JEV routing.

### Highlights

Authenticator enrollment now displays a QR code that can be scanned directly from a phone. Processor sessions follow column visits, preserving continuity within a visit while starting fresh after a column transition.

Post-agent JEV routing is an explicit processor option, with clearer review modes and configuration guidance.

### Added

- QR code for authenticator enrollment, alongside the manual setup key.

### Changed

- Make post-agent JEV routing explicit and clarify review modes in processor configuration.

### Fixed

- Reuse processor sessions within the same column visit and start a fresh session after column transitions.

---

## [v0.23] — 2026-10-23

Secured local network access, clearer acceptance criteria, and reliable workflow recovery.

### Highlights

Optional HTTPS access lets other devices on the local network connect after authenticator enrollment. Local automation remains accessible through localhost, while remote sessions protect the UI, APIs, uploads, and MCP endpoints.

Columns can require acceptance criteria before a ticket enters. Criteria use clearer localized statuses and preserve evidence across desktop and mobile layouts. Workflow recovery distinguishes agent retries from memory-only recovery so a failed memory checkpoint does not undo successful routing.

### Added

- Local-network HTTPS access with TOTP enrollment, protected sessions, replay protection, throttling, and local-only setup.
- Optional acceptance-criteria requirements for column entry, preserved by pipeline import and export.
- Visible execution recovery actions, including retrying saved memory without rerunning the agent.
- Isolated performance benchmarks for core operations, SQLite concurrency, complex boards, and API reads, with regression comparison in CI.

### Changed

- Clearer acceptance-criteria layout and localized statuses with desktop and mobile coverage.
- Memory persistence and recovery are tracked independently from completed business routing.

### Fixed

- Resume tickets after owner feedback and workflow interruptions without losing their durable execution context.
- Inspect ticket worktrees safely when a project has no Git repository.
- Keep board context menus within the viewport.
- Report QA runtime failures as structured results and isolate update checks in test instances.

---

## [v0.22] — 2026-10-23

Configurable column capacity, recoverable ticket drafts, and smoother update restarts.

### Highlights

Columns can define an optional ticket limit, either as a visible warning or an enforced arrival limit. Ticket creation no longer stops across the entire project because the blocked queue is full.

Ticket drafts preserve their title and description after failed creation and browser reloads. Installing an update can gracefully interrupt active agents, preserve recoverable work, and reconnect the browser after restart.

### Added

- Optional per-column ticket capacity with warning and blocking modes, visible on project and unified boards.
- Capacity settings in column APIs and pipeline import/export.
- Session-backed title and description drafts for ticket creation.

### Changed

- Replace the project-wide blocked-ticket creation limit with explicit column capacity settings.
- Allow update installation while agents are active, closing dispatch admission and preserving interrupted work for startup recovery.

### Fixed

- Preserve ticket input and display errors when creation fails.
- Enforce blocking column limits atomically for concurrent arrivals while permitting edits and departures.
- Retry browser reconnection while the application restarts after an update.
- Hide worktree details when the project has worktrees disabled, and display tickets before loading secondary details and Git state.

---

## [v0.21] — 2026-10-23

Background updates, clearer ticket qualification, mobile boards, and more reliable delivery workflows.

### Highlights

Installed Windows builds download updates in the background and keep installation and restart under owner control. The notification-area menu can check for updates on demand and report the result.

Tickets gain acceptance criteria and optional processor assessments. JEV recommendations expose suggested destinations and actions more directly, with improved automatic routing and classic fallbacks. Boards adapt better to mobile screens and support sorting tickets by token usage.

### Added

- A "Check for updates" action in the Windows notification-area icon menu, with background download and result notifications.
- Ticket acceptance criteria and opt-in processor assessments.
- Column ticket sorting by token count and full-width description-image covers on kanban cards.

### Changed

- Installed Windows builds download available updates automatically in the background; installation and restart still require owner confirmation.
- Clearer JEV recommendations and destination actions, improved automatic routing, and classic workflow fallbacks.
- Improved mobile layouts, kanban column navigation, keyboard access, reduced-motion support, and dashboard tile controls.

### Fixed

- Prevent column processors from claiming tickets with unresolved dependencies.
- Correct cost estimates and deduplicate usage reported by resumed Codex sessions.
- Repair audited ticket-transfer, budget, and dashboard-worktree defects.
- Complete localization across supported languages and align the API and MCP documentation with the implemented endpoints and tools.
- Recognize root-relative ticket cover images consistently on Windows and Linux.
- Commit native processor-memory changes immediately, including replay repairs and writes without new lessons, while preserving unrelated staged work.
- Preserve new-instruction drafts during server refreshes and asynchronous submissions, and avoid server keydown events for ordinary typing.
- Refresh the ticket timeline when delayed JEV observations or routing decisions arrive.

---

## [v0.20] — 2026-10-23

Optional JEV qualification, editable workflows, and self-contained Windows installation with incremental updates.

### Highlights

Projects can use optional JEV qualification to observe ticket routing, review completed work against acceptance criteria, and select execution profiles. Owners can approve proposed routes or enable automatic routing above a configured confidence threshold. JEV usage and estimated costs appear alongside provider costs.

Windows users gain a self-contained installer with embedded runtimes and incremental update packages. The workflow assistant can edit existing pipelines while preserving their established identity and ordering.

### Added

- Optional JEV observation, structured ticket triage, post-run routing proposals, manual work reviews, and execution profiles.
- Human approval and rejection of JEV routing proposals, plus optional confidence-gated automatic routing.
- Encrypted JEV settings, local API-key detection, usage totals, and cost-page filters.
- Self-contained Windows x64 installer, desktop and Start menu shortcuts, update feeds, and incremental update packaging.
- Expanded MCP tools for project management and agent supervision, and an application version indicator in the board footer.

### Changed

- The workflow assistant supports editing existing pipelines.
- Companion tools and language preferences share global settings; ticket properties use a more compact layout.
- Refreshed branding, model cost estimates, and guidance for JEV and pipeline kits.

### Fixed

- Reload visible dashboard tiles after background refresh and improve their initial content and onboarding guidance.
- Isolate ad-hoc memory fallback tests from installed Codex binaries.
- Complete JEV and RTK translations in Spanish, German, Italian, Brazilian Portuguese, and Japanese.
- Keep the update banner behind dialogs so it cannot intercept their controls.
- Refresh QA scenarios for the current model catalog, global language settings, and viewport fields.

---

## [v0.19] — 2026-10-22

Recoverable integrations, clearer delivery evidence, project agent permissions, and current provider models.

### Highlights

Worktree integration now separates repository integration from synchronization of the local checkout. Queued changes are integrated in isolation, with durable recovery for interrupted writes, reviewed quarantines, duplicate queue entries, and late commits. Projects expose these states separately so a completed integration does not conceal pending local synchronization.

Delivery evidence is more explicit and retains its provenance across retries and long runs. Dependency resolution uses column roles instead of the English status label "Done", including across pipelines. Project owners can configure observation or required authorization for protected agent actions; unsupported providers are blocked before launch when enforcement is enabled.

New projects gain a guided first-ticket workflow, repository intake diagnostics, and activation metrics. Model selectors now offer current Claude, OpenAI, Grok, and DeepSeek models, with Sonnet 5.5 as the default for selections without an explicit override.

### Added

- Project-level agent permission settings, a pending-request badge, and temporary approvals scoped to matching ticket actions and resources.
- Separate integration and local-checkout synchronization states, with recovery documentation.
- Guided first-ticket drafting, minimal workflow setup, provider readiness checks, repository intake state, and first-project activation metrics.
- Nested ticket lookup by number, browser-local activity timestamps, and expanded repeatable evidence benchmarks.
- Claude Fable 5.1, Opus/Sonnet/Haiku 5.5, GPT-6 Astra/Sol/Luna, GPT-6.1 Sol, Grok 4.7 fallback discovery, and canonical DeepSeek Pro/Flash identifiers. Availability depends on the account and installed CLI.

### Changed

- Default Claude selections now use Sonnet 5.5. Selectors hide superseded Claude generations, GPT-5.4/5.5 retired from Codex ChatGPT sign-in, and redundant DeepSeek aliases; saved identifiers still route unchanged.
- Workflow migration permits semantic column enrichment and inserted stages while preserving existing column identity and relative order.
- Processor memory writes use recoverable worktrees; append-only memory conflicts can be merged while preserving original bytes.
- The pinned build SDK is .NET 10.0.402.

### Fixed

- Preserve the dispatched provider in run snapshots and evidence attribution, including fallback attempts, instead of re-detecting installed CLIs after completion.
- Resolve dependency gates and blocker counts by successful column role, including localized columns and dependencies across pipelines.
- Recover interrupted maintenance writes, reviewed quarantines, partial cleanup, duplicate merge queue entries, and already-integrated worktrees without discarding pending changes.
- Serialize maintenance preparation, checkpoint work before target blocking, respect project pause state, and attribute primary-checkout changes using observable activity.
- Prevent Git worktree pipe deadlocks and preserve deterministic terminal worktree recovery across restarts.
- Keep scheduled tickets in waiting columns, avoid claiming them prematurely, and resume parents after terminal child failure.
- Register chat runs before asynchronous preparation, reap orphaned interactive runs, deliver injected images to active sessions, and preserve quota fallback during memory consolidation.
- Route dashboard output writes through maintenance worktrees and retain explicit delivery evidence across bounded run logs.
- Localize decision-brief diagnostics and restore translation-key parity across board bundles.

### Known limitations

- Git for Windows can reject deeply nested worktree paths with `'$GIT_DIR' too big`. Use a shorter repository or temporary-directory path; `core.longpaths` alone may not resolve this error.

---

## [v0.18] — 2026-08-23

Recoverable durable worktrees, safer automation lifecycles, progressive startup, and clearer operational state.

### Highlights

KittyClaw now routes every durable project write through recoverable worktrees, including ticketless automations, processor migrations, memory updates, and project chat. Completed worktrees are finalized deterministically: late commits are requeued, stale or already-merged histories are recognized, interrupted rebases resume safely, and conflicts or external changes remain preserved for explicit review.

Automation execution is more resilient under real operating conditions. Process trees are confined and cancelled completely, inherited pipes no longer strand sessions, stale retries are rejected, routing locks are released between actions, and failures that happen outside an attached agent session remain visible in run history.

Startup and navigation now become usable before historical maintenance finishes. The dashboard shell renders immediately, run history loads in the background, project dependencies are made available inside maintenance worktrees, and recovery continues independently without blocking HTTP availability.

### Added

- A durable-write router that isolates project-owned files in recoverable maintenance worktrees and serializes their integration into the configured target branch.
- Autonomous recovery for interrupted maintenance writes, late commits, terminal ticket worktrees, disabled-worktree projects, and resumable rebase checkpoints.
- Persistent, visible recovery outcomes for dirty targets, uncommitted worktrees, divergent histories, merge conflicts, and external changes that require review.
- Integration and QA coverage for automation process lifecycles, durable routing, worktree recovery, dirty-target alerts, progressive startup, and cross-platform pipeline-kit export.

### Changed

- Ticketless agent automations, project chat, memory capitalization, processor migration, and scheduled column work now use the same durable worktree boundary as ticket delivery.
- The integration queue prioritizes recoverable work, reuses registered worktree branches, and cleans integrated branches whose upstream metadata is stale.
- Run history and startup maintenance load asynchronously after HTTP begins serving, while the dashboard exposes its shell before project data finishes loading.
- Maintenance worktrees resolve project-local dependencies without falling back to writes in the primary checkout.

### Fixed

- Completed worktrees are no longer abandoned when worktrees are later disabled, commits arrive after initial finalization, branches are already merged, or a rebase was interrupted.
- Uncommitted or conflicted worktrees are preserved for review instead of being deleted, silently blocked, or incorrectly marked complete.
- Cancelled automations terminate their complete child-process trees; inherited standard streams no longer keep sessions alive after the command exits.
- Process runs cancelled before launch now stop before creating any child process, consistently on Windows and Linux.
- Stale trigger retries cannot overwrite newer ticket evidence, and processor results survive subsequent evidence updates.
- Detached automation failures remain recorded in run logs even when no live agent session owns them.
- The dashboard remains responsive during startup, ticket status indicators no longer overlap, and RTK savings use a visually distinct color.
- Linux pipeline-kit HTTP tests use an isolated test secret protector instead of depending on the host credential service.

### Security

- Project skill inspection is read-only, project chat writes are isolated, and runtime state stays outside project checkouts.
- Durable boundary checks ignore only explicitly consolidated memory artifacts while continuing to reject unrelated primary-checkout contamination.

---

## [v0.17] — 2026-08-20

Secure project secrets, portable pipeline kits, DeepSeek V4, configurable MCP, and stronger runtime delivery controls.

### Highlights

Projects can now keep credentials in an encrypted vault and inject them only into the agent processes that need them. Pipelines can be exported as sanitized, self-contained `.kittyclaw-pipeline` kits with their processor skills, then inspected and imported atomically into another project.

DeepSeek V4 joins the supported providers through Claude Code and DeepSeek's Anthropic-compatible API. Global settings now report provider readiness, MCP can be enabled without an environment variable or restart, and RTK optimization is available per project with visible cost savings.

Delivery safety is reinforced end to end: native runtime approvals protect sensitive commands, ticket worktrees are enabled for new projects, owner comments steer active sessions immediately, interrupted chats resume after restart, and legacy automation migrations extend existing pipelines instead of regenerating them.

### Added

- Encrypted project-scoped secret vaults with write-only UI handling, structured values, cross-platform protection, agent-process injection, and compatibility tests.
- Portable `.kittyclaw-pipeline` export and atomic import with bundled processor skills, versioned manifests, compatibility metadata, parameters, secret placeholders, integrity hashes, and pre-import safety inspection.
- DeepSeek V4 provider support through Claude Code and DeepSeek's Anthropic-compatible API, including vault credentials, model routing, session isolation, cost estimates, readiness checks, settings, and documentation.
- Safe project-scoped RTK optimization, measured savings ingestion, and measured/estimated/saved stacked cost reporting.
- Native runtime approval enforcement through provider hooks, persisted observations and receipts, resumable processors, and a complete mock-backed QA matrix.
- Brazilian Portuguese and Japanese localizations across the board, workflows, settings, costs, approvals, dashboard, tips, and editors.
- One-click local Git repository initialization from project settings and optional initialization during project creation.
- Live dashboard tile freshness indicators showing elapsed time and the next scheduled refresh.
- Immediate forwarding of new owner comments to every active run for the same ticket without agent-comment feedback loops.

### Changed

- The embedded MCP server is enabled or disabled instantly from global settings; `KITTYCLAW_MCP_ENABLED` and application restarts are no longer required.
- New projects enable per-ticket Git worktrees by default while migrated projects retain their existing choice.
- Legacy automation migration removes remaining automation definitions and extends existing pipelines with equivalent actions instead of recreating those pipelines.
- Automation management APIs are restricted to inspection, disabling, and deletion.
- Project cards use a fixed grid, remove redundant slugs, improve paused-state layout, and show tickets waiting for owner action.
- The Costs page shows a visible-items total, project RTK savings, and stacked measured, estimated, and saved values.
- Supported model catalogs, provider readiness guidance, onboarding documentation, tips, and plain-language ticket-writing instructions are expanded.
- Column processors capitalize reusable lessons after execution, and pipeline/workflow documentation now describes the secure kit lifecycle and runtime boundaries.

### Fixed

- Interrupted New Instruction sessions resume automatically after KittyClaw restarts.
- Pasted images no longer remain stuck in preparation; previews sit above the prompt and remain visible after the message is sent.
- Saving a column after adding a routing rule closes the editor and preserves the rule after reopening.
- Routine CLI stderr diagnostics remain available in run logs without appearing as alarming chat warnings; real terminal errors stay visible.
- Parent tickets resume after child completion, invalid scheduled-task projects no longer block healthy projects, and retry capacity cannot starve work in other projects.
- Stale Git workspace inspections are ignored and ticket worktree boundaries are enforced before delivery.
- The MCP registry server name, translated tips, provider model catalogs, and cross-platform secret-vault compatibility are aligned with runtime behavior.

### Security

- Secrets are encrypted at rest, cannot be read back through the UI, and are injected only into processes for their owning project.
- Pipeline export rejects probable credentials, authentication headers, absolute paths, and unsafe skill references; import treats kits as untrusted and commits changes atomically only after validation.
- Sensitive runtime operations require explicit approvals enforced through native provider hooks.
- Repository policy tests prevent synthetic export secrets and private evidence from entering published history.

---

## [v0.16] — 2026-08-19

Durable worktree delivery, fast per-project cost reporting, safer agent context, and a fully replayable post-v0.14 verification campaign.

### Highlights

Ticket families can now execute in canonical Git worktrees and enter a durable, serialized integration queue. Successful changes are rebased and fast-forwarded into the configured integration branch, while conflicts remain visible and resumable from the ticket instead of being hidden in an agent log.

The Costs page now opens from a durable snapshot and reports each project separately. Project selection controls the available pipelines, quick date ranges and model filters make investigation immediate, and the legend distinguishes measured and estimated usage.

Reliability work extends from startup to final delivery: memory consolidation is asynchronous and cooperative, stale agent success cannot overwrite newer owner feedback, board refreshes reject old responses, and every feature shipped since v0.14 has been replayed through an isolated sequential QA campaign.

### Added

- Embedded MCP server (Streamable HTTP) at `/mcp` via the official `ModelContextProtocol.AspNetCore` SDK: seven v1 tools (`list_projects`, `list_tickets`, `get_ticket`, `create_ticket`, `comment_ticket`, `move_ticket`, `board_overview`) proxying the existing board services, so any MCP client (e.g. `claude mcp add --transport http kittyclaw http://localhost:5230/mcp`) can drive the board. The server is disabled by default; enable it with `KITTYCLAW_MCP_ENABLED=1`, then remove the variable or set it to `0` and restart KittyClaw to disable it. Registry metadata in `server.json`; docs in `docs/mcp.md`.
- Canonical per-ticket-family Git worktrees, separate control-workspace and code-repository settings, and a durable per-project merge queue with conflict diagnosis and safe resume actions.
- A global Costs entry point backed by durable report snapshots, per-project cards, project-aware pipeline choices, model filtering, quick date ranges, daily trends, and measured-versus-estimated legends.
- Clipboard image paste support for chat instructions, including PNG, JPEG, GIF, and WebP validation without a permanent prompt-area hint.
- Inactive ad-hoc conversation memory consolidation with explicit manual triggering and bounded cooperative batches.

### Changed

- The unified home, boards, and Costs page stream and coalesce data so navigation remains responsive under active runs and large historical datasets.
- Legacy automation configuration pages are removed from the main interface while existing automation files and background compatibility remain intact.
- Project and pipeline unread badges now count only tickets visible in their corresponding scope.
- Approval screens and runtime-approval actions are fully localized alongside the refined Costs interface.

### Fixed

- Successful processor outcomes are rejected when they do not consume the current ticket version or the exact triggering owner-feedback comment; rejected work stays in its source column and follows the configured technical retry path.
- Scheduled and latest-board refreshes no longer strand overdue tickets or replace newer UI state with stale responses.
- Routing-loop protection distinguishes real progress from timestamp, punctuation, case, or other cosmetic changes.
- Startup no longer waits for the historical memory scan, and consolidation batches yield between sessions instead of monopolizing the host.
- Cost snapshots avoid repeated full-history scans, coalesce concurrent loads, and batch legacy ticket lookups.
- Missing assignee definitions are reported as actionable warnings instead of silent skips.
- Post-v0.14 QA scenarios now create isolated Git repositories, escape Windows paths safely in JSON bodies, report failing HTTP actions with their response, and run all 18 UI/API journeys deterministically.

### Security

- Repository data-policy checks are scoped to controlled paths, private evidence is excluded from history, and purged sensitive blobs are blocked from remaining reachable through branch ancestry.

---

## [v0.15.1] — 2026-08-11

### Fixed

- Hermetic agent-runner tests now honor late CLI test overrides even when an earlier readiness probe resolved the production fallback first, eliminating the Windows/Linux CI initialization race seen on v0.15.0.

## [v0.15] — 2026-08-11

Provider-neutral approval enforcement, verifiable delivery evidence, explicit ticket dependencies, and a more resilient high-load interface.

### Highlights

KittyClaw can now enforce temporary human approvals at sensitive runtime boundaries independently of the selected agent provider. Approval requests, decisions, enforcement receipts, and boundary observations are persisted and exposed through dedicated APIs and an operator-facing approval screen.

Implementation reviews gain structured, provider-neutral evidence. Runs capture observable repository and command results, attach provenance and freshness metadata, and compose decision briefs with explicit accept, correct, or stop actions instead of relying on unverified agent claims.

Ticket dependencies are now first-class and atomic. The API validates dependency changes, the board displays blockers and dependants, and automated dispatch cannot start work while unresolved dependencies remain. Saturation controls also prevent blocked queues from growing silently while preserving an audited recovery path.

### Added

- Persistent temporary approval registry, approval workflow, boundary-observation mode, enforcement receipts, APIs, and localized approval interface.
- Provider-neutral evidence schema, provenance and freshness rules, run/ticket evidence storage, recovery guidance, repeatable benchmark coverage, and decision briefs for review.
- Atomic ticket-dependency creation and removal with cycle validation, migration support, board visibility, QA scenarios, and dispatch gating.
- Configurable blocked-ticket saturation guard with structured API failures and an owner-only audited recovery override.
- Onboarding readiness checks for every supported agent CLI through a centralized asynchronous service.
- GitHub issue, pull-request, contribution, and community-standard templates.

### Changed

- The board page, ticket creation dialog, ticket cards, filters, and stylesheet bundle are split into focused components while preserving behavior and improving responsiveness under agent load.
- Automation actions are decomposed into focused ticket-mutation, network, and agent-memory handlers with structural consistency tests guarding their contracts.
- Waiting-column guidance falls back to semantic column roles when a workflow has no explicit user guidance.
- Agent prompts receive the canonical project slug so API interactions remain scoped to the correct project.

### Fixed

- Automated dispatch remains blocked until every dependency is resolved, including after the action-executor refactor.
- Overdue scheduled tickets recover safely instead of remaining stranded after an interruption.
- Workflow migration preserves tickets already in terminal success columns and reports actionable diagnostics when migration fails.
- The board stays responsive during sustained agent activity and no longer depends on a monolithic stylesheet or page component.
- Onboarding provider contract tests now follow the centralized readiness model without weakening provider coverage.
- Owner decision actions resolve their destinations from processor routing instead of a historical `Todo` column name, and correction requests no longer terminate the UI circuit on renamed workflows.

---

## [v0.14] — 2026-08-05

Native Mistral Vibe support, cross-platform workspace selection, and safer guided workflow setup and migration.

### Highlights

KittyClaw can now run processors, scheduled tasks, dashboard agents, and conversations through **Mistral Vibe**, with provider-qualified models, resumable sessions, normalized streaming activity, onboarding detection, and cost estimates.

Project creation now uses a **cross-platform in-app folder browser** instead of relying on an operating-system dialog that could open behind the browser. After initialization, the setup wizard clearly analyzes the selected workspace, asks targeted questions when it is empty, and creates only the workflow explicitly approved by the owner.

Legacy migration and manual routing are safer: completed tickets remain completed, and drag-and-drop makes allowed destinations visible while subduing forbidden workflow transitions.

### Added

- Native Mistral Vibe provider support with `mistral:*` model routing, resumable provider-scoped sessions, streaming normalization, model discovery, version probing, onboarding checks, documentation, and rate-card entries.
- Integrated Windows, macOS, and Linux workspace browser with home and root shortcuts, mounted drives, breadcrumbs, parent navigation, and direct absolute-path entry.

### Changed

- New-project initialization uses dedicated setup terminology and progress states, distinct from legacy-board migration.
- The workflow setup wizard analyzes populated folders and asks about purpose, deliverables, human decisions, and scheduled work when the workspace is empty.
- Allowed ticket destinations receive a light visual emphasis during drag-and-drop while forbidden columns remain visible but subdued.
- README and architecture documentation now describe processor-driven projects, contextual column configuration, Mistral Vibe, and the current setup and migration flows.

### Fixed

- Legacy workflow migration preserves tickets that were already in semantic `Success` columns instead of reopening historical work.
- Project folder selection no longer depends on a native Windows dialog that may appear behind the browser window.
- New-project wizard buttons, progress messages, errors, and completion copy no longer incorrectly refer to migration.

---

## [v0.13] — 2026-08-04

Visual project pipelines, deterministic column processors, guided workflow migration, human hand-off guidance, and a broad reliability and interface polish pass.

### Highlights

KittyClaw projects can now contain **multiple independently named pipelines** backed by stable identifiers. Each column can own one deterministic processor with a mission, model, prompt, skills, ordered actions, schedules, routing rules, retries, and persistent memory. Processor and skill definitions live in the project workspace so workflows are reviewable, versioned, and reproducible through Git.

Legacy automation boards gain a **guided visual migration wizard**. KittyClaw analyzes the existing board, proposes distinct pipelines and columns, lets the user refine every stage conversationally, executes a resumable migration plan, and disables migrated legacy automations. New projects receive the same workflow-planning assistance, including targeted questions when the workspace is empty.

Human hand-offs are now first-class workflow states. Waiting columns can declare owner-action guidance, tickets clearly show what the user must do to unblock them, and manual moves are constrained by the processor's existing routing rules so users cannot accidentally skip required gates.

### Added

- Multiple stable-key pipelines per project, with pipeline-aware URLs, navigation, unread counts, duplication, renaming, and cross-pipeline ticket moves.
- Column processors with project-file persistence, dedicated prompts and memory, selectable Claude/Codex/Grok/Ollama models, recommended or required skills, bounded retries, ordered actions, scheduled tasks, and conditional routing.
- Durable non-agent processor actions for scripts, HTTP requests, ticket updates, comments, child-ticket creation, and column moves.
- Visual scheduled-task editor and column-local scheduling, replacing raw cron entry for normal workflows.
- Right-click column and ticket menus for configuration, insertion, duplication, sorting, marking read, and moving tickets between project pipelines.
- Pipeline-aware waiting guidance and the distinct owner-action role, visually highlighting tickets that require human intervention.
- Guided migration and new-project workflow wizards with graphical pipeline/column proposals, iterative prompting, progress feedback, resumable execution, and completion validation.
- Provider-aware onboarding checks for Claude, Codex, Grok, and Ollama.
- Claude Opus 5 model selection alongside Fable 5, Sonnet 5, active Opus 4.x models, and Haiku 4.5.
- Tips covering pipelines, processors, routing, schedules, migration, owner hand-offs, and contextual board controls.

### Changed

- Workflow configuration is centered on the kanban: column structure, processor, actions, schedules, and routing are edited from one contextual dialog.
- Processor routing is the single source of truth for both automatic outcomes and allowed manual moves.
- Conversation creation remembers the last chosen model while each established conversation keeps its own model.
- Pipeline tabs share the board's visual language, remain vertically balanced, and expose visible unread-ticket counts without counting hidden child tickets.
- Project and column menus, keyboard focus states, tooltips, loading indicators, and workflow screens use harmonized interaction styles.
- Legacy automations remain compatible for existing projects but migrated workflows disable their replaced automations.

### Fixed

- Prevented processor retry and routing loops, duplicate dispatches, inherited Codex notifications, memory-commit retriggers, and concurrent ownership races.
- Paused projects no longer execute column processors or scheduled workflow tasks, and resumable work recovers safely after restart.
- Parent tickets now resume correctly when blocking children reach pipeline-defined success columns, including shared success columns.
- Ticket drawers preserve the selected secondary pipeline, remain mounted during URL updates, and no longer flash or break stale Blazor circuits.
- Conversation history renders immediate loading feedback, discovers providers in parallel, avoids loading the same history twice, and animates its progress indicator.
- Oversized and legacy chat sessions recover their persisted model and resume safely after provider or application restarts.
- Column processor schema migration runs before claims against older project databases.
- Static web assets are replaced cleanly during stable publication so stale immutable browser caches cannot serve truncated scripts.
- Scheduled routes survive renamed columns and are cleaned when columns are deleted.
- Codex and Grok token costs are estimated when their CLIs omit a monetary total.

---

## [v0.12] — 2026-08-01

OpenAI Codex support, a unified multi-project home, lossless cross-project ticket transfers, expanded localization, and safer concurrent board updates.

### Highlights

KittyClaw now supports the **OpenAI Codex CLI** alongside Claude and Grok while preserving chat context across provider changes and falling back cleanly when a configured model is unavailable.

The home screen is now a **unified multi-project workspace** with project-card and kanban-swimlane modes, plus an extracted ticket-panel overlay that keeps navigation and unread state consistent across views.

Tickets can be **transferred losslessly between projects** through an atomic cross-database operation. Ticket and history identifiers, immutable timestamps, comments, activities, labels, relationships, schedules, assignments, and token/cost metadata are preserved; unsupported mappings and collisions are rejected without mutating the source. Transfer-audit IDs are allocated above both databases so sequential migrations remain safe.

### Added

- **OpenAI Codex CLI backend** with provider-aware session handling and model fallback.
- **Unified multi-project home** with project cards and kanban swimlanes.
- **Lossless cross-project ticket transfer API** with preflight validation, atomic rollback, provenance audit events, and sequential-transfer regression coverage.
- **Spanish, German, and Italian localization**, extending the existing English and French UI.
- **Tip of the day** on the unified home.
- **Onboarding and ticket-scheduling documentation**.

### Changed

- **License: MIT → AGPL-3.0-or-later.** All versions after v0.11 are licensed under the GNU Affero General Public License v3 or later; versions up to and including v0.11 remain available under MIT. A new `NOTICE.md` documents the license history and grants an explicit additional permission: the `ProjectTemplate/` files copied into user workspaces stay MIT-licensed, and everything the app produces (tickets, logs, agent memory, commits) carries no license obligation — initializing a project with KittyClaw never places it under the AGPL.
- **Anti-silent-rebrand terms (AGPL §7)**: derivative works must preserve the KittyClaw attribution (license notices, the new in-app legal-notice footer on the home page, and a "based on KittyClaw" statement in their README), must not misrepresent their origin (§7(c)), and receive no trademark rights to the KittyClaw name or logos (§7(e)).
- **Atomic ticket updates**: multi-field ticket PATCH operations apply in one write, support expected-status concurrency checks, and reject unknown fields instead of silently ignoring them.
- **Merge-safe label updates** prevent concurrent writers from replacing each other's ticket labels.
- **SQLite reliability**: every connection uses WAL mode and a busy timeout.

### Fixed

- Cross-project transfer audit activities can no longer consume identifiers still used by source-project history.
- Unread ticket state remains per-ticket and survives board refreshes and moves.
- Large stderr output is collapsed in the run drawer instead of overwhelming the interface.
- Chat context survives provider changes, and unavailable configured models fall back correctly.
- `statusChange` snapshots are isolated per automation, preventing one workflow from consuming another workflow's transition.
- Post-run action chains execute exactly once instead of silently skipping `createTicket` or `moveTicketStatus` actions.
- Project workspace paths are validated before being persisted.

### Security

- Project workspace paths are constrained and validated at write time.
- Allowed hosts are pinned to local loopback names.
- The repository is now licensed under **AGPL-3.0-or-later** with explicit attribution and project-template exceptions documented in `NOTICE.md`.

---

## [v0.11] — 2026-07-30

macOS/Linux support, a second agent backend (Grok CLI), outbound webhooks, and a deep automation-engine reliability pass driven by real production incidents.

### Highlights

KittyClaw now **runs on macOS and Linux**: a DI binding bug made the app crash at startup on every non-Windows host (thanks to Pedro R Zabala / @FoodBreakPedro for the diagnosis and fix in PR #3), `run.sh` ships executable, and CI now builds and tests on Ubuntu alongside Windows so this class of regression can't come back.

Agents can now be dispatched through the **Grok CLI (xAI)** as an alternative backend: per-member/per-action model routing picks the right binary, Grok's streaming JSON is adapted onto the existing run drawer, sessions are namespaced per backend, and payment/quota errors feed the same quota-fallback machinery as Claude. The dispatch pipeline was renamed provider-neutral (`AgentRunner`, `AgentStreamPump`, `ChatDrawer`) to reflect it.

Automations gain an **`httpRequest` action** — outbound webhooks to Discord/Slack/CI with placeholder support — hardened against SSRF at the socket level: loopback/link-local/cloud-metadata targets are refused at connect time (DNS rebinding can't bypass it), redirects are disabled, responses are capped, and neither URLs nor header values are ever logged.

The engine went through a **reliability pass driven by four documented production outages** (tickets #112–#115): `automations.json` saves can no longer erase concurrently-added automations, the same owner comment can no longer re-fire an agent on every poll (up to 8 phantom runs observed), two column-poll automations can no longer race on the same ticket, and a reload can no longer silently unregister scheduled tasks. A new `GET /api/engine/health` endpoint makes any future silent outage visible: engine tick age, per-project registered/overdue schedules, and last-fired timestamps.

### Added

- **Grok CLI backend**: binary detection (incl. `~/.grok/bin`), `ModelRouting`, `GrokStreamAdapter` for streaming-json chunks, `GET /api/grok-models`, prompt delivery via `--prompt-file`, per-backend session namespacing, payment-error → quota signal, curated model fallback.
- **`httpRequest` automation action**: GET/POST/PUT/PATCH/DELETE with `{ticketId}`/`{ticketTitle}`/`{ticketStatus}`/`{assignee}` placeholders in URL, body and headers; per-action timeout and `abortOnFailure`; SSRF guard enforced in the connect callback with an explicit `allowLocalTargets` opt-in; full editor UI (en/fr).
- **`GET /api/engine/health`** (ticket #114): engine `startedAt`/`lastTickAt`/`lastTickAgeSeconds`, and per project the automation counts, registered cron schedules, next/overdue fire times, and last-fired automation — three independent signals that make a dead scheduler visible.
- **Optimistic concurrency for `automations.json`** (ticket #115): `GET …/automations` returns a `fileStamp`, `PUT` accepts `?baseStamp=` — a stale stamp triggers a conservative merge that preserves concurrently-added automations and reports `preservedIds`.
- **`{now}` and `{time}` placeholders** in `createTicket` title/description, alongside `{date}`/`{monday}`/`{firstOfMonth}`.
- **Quota parking**: an agent run that fails on provider quota parks its ticket in Blocked with a comment instead of looping.
- **Release tooling**: `RELEASING.md` ritual + `tools/publish-release.ps1` (zip build, MinVer/tag verification, GitHub release from the CHANGELOG entry).
- **CI**: `ubuntu-latest` added to the build-test matrix.

### Changed

- **Provider-neutral dispatch pipeline**: `ClaudeRunner` → `AgentRunner`, `ClaudeStreamPump` → `AgentStreamPump`, `ClaudeChatDrawer` → `ChatDrawer`; owner-chat target renamed "KittyClaw".
- **Round-trip-faithful automation config**: unknown/optional JSON fields (e.g. per-automation `model` pins) survive UI/API saves via `[JsonExtensionData]` across the spec hierarchy.
- **First-match-wins dispatch** (ticket #112): column-poll automations evaluate in file order and the first one that matches and dispatches consumes the ticket for that tick — order routing automations before dispatch ones.

### Fixed

- **App crashed at startup on macOS/Linux** (GitHub issue #2 / PR #3 by @FoodBreakPedro): `IFolderPicker` is now bound from DI with `[FromServices]`; `run.sh` ships with the exec bit.
- **`automations.json` saves erased concurrent edits** (ticket #115): saves now merge under a per-project lock with atomic write; divergences are logged with the preserved IDs.
- **Same comment re-fired agents on every poll** (ticket #113, up to 8 phantom runs in production): consumed-comment state is now per automation and persisted via an atomic monotonic merge; the urgent signal path consumes at dispatch time, after conditions, and survives reloads (ticket #136).
- **Column conditions never passed on the fast path** (ticket #135): signal firings carry no status snapshot — `ticketInColumn` conditions now resolve the live ticket status instead of always failing.
- **Reload could leave automations without registered triggers** (ticket #114): the new trigger map is built before swapping config in, so a failed reload keeps the previous coherent state.
- **Two column-poll automations raced on the same ticket** (ticket #112, tickets stuck for 2 days in production): per-tick per-ticket consumption ends the race.
- **Root `PATCH /tickets/{id}` silently dropped the `status` field**: it now returns 400 pointing to the dedicated `/status` endpoint (which validates the column and notifies automations).
- **Create/move into a non-existent board column is refused** instead of corrupting the board.
- **Empty comment returned an SQLite 500** — now a clean 400.
- **Quota fallback** preserves the configured fallback model across reloads and can fall back to any available model.

### Security

- **Prompt-injection spotlighting** (ticket #131): ticket-derived text (title, and by instruction description/comments) is wrapped in a delimited `<TICKET_UNTRUSTED>` block with a do-not-obey notice in every agent prompt; embedded delimiters are stripped recursively so fragments cannot reassemble and escape the block.
- **`httpRequest` SSRF hardening**: connect-time target validation (immune to DNS rebinding), loopback/link-local/metadata/multicast blocked by default, no redirects, capped response reads, secret-safe logging.

---

## [v0.10] — 2026-07-24

Scheduled tickets, per-ticket token cost, a rebuilt cron scheduler — and a deep security & reliability hardening pass.

### Highlights

Tickets can now be **scheduled**: park a ticket in the new "Scheduled" column with a fire date and a target column, and a background service auto-promotes it once due — calendar-dated work gets a dedicated home instead of polluting "Blocked". The schedule is visible and editable directly in the ticket panel, and scheduled cards show a countdown badge on the board.

Agent runs now report **what they cost**: token usage and USD cost are captured from the CLI, accumulated per run, and persisted as durable per-ticket totals — with badges on board cards, the ticket panel, and the run drawer, which also makes the daily budget gate real.

Interval/cron triggers were rebuilt around a **persisted NextRunAt schedule**: a restart that straddles the scheduled moment still fires on time, a missed occurrence catches up with one immediate fire, external edits to `automations.json` are picked up automatically, and raw cron text entry is replaced with a day/time picker. A **concurrency-lock dead man's switch** force-stops hung runs that would otherwise hold their group's lock forever, with a new endpoint listing currently-locked groups.

This release also lands a broad hardening pass: stored XSS in markdown rendering, path traversal in dashboard tiles and project/agent slugs, and unsafe image uploads are all fixed, two vulnerable transitive dependencies are pinned, and a series of concurrency defects (lost session-registry writes, a dashboard tile gate permit leak, engine-tick starvation, deadlock-prone subprocess runners) are resolved.

### Added

- **Scheduled tickets** (feature #99): "Scheduled" status/column with `FireAt` + target column, 30s auto-promotion service, `PATCH …/tickets/{id}/schedule` endpoint, countdown badge and soonest-first sort on the board.
- **Ticket panel schedule editor**: view/edit the schedule in local time, "Schedule…" button on non-scheduled tickets; moving a ticket out of Scheduled clears its schedule.
- **Per-ticket token cost**: usage and `total_cost_usd` captured from CLI result events, per-run accumulation, durable per-ticket totals and workspace cost-log; badges on board card, ticket panel, and run drawer; runs API exposes token fields.
- **Concurrency-lock dead man's switch** (ticket #98): opt-in per-automation inactivity timeout (`LockTimeoutMinutes`), per-run activity heartbeat, a reaper that force-stops idle runs, and `GET /projects/{slug}/concurrency-groups` for lock observability.
- **Anonymous daily usage heartbeat** to Umami Cloud: one event per instance per 24h (instance GUID, version, OS family), silent-fail, disabled in Development.
- **Isolated debug instance**: `kittyclaw-web-debug` launch config on :5232 with its own data dir and a mock claude CLI, so end-to-end verification never touches real projects.
- **CI**: GitHub Actions build + test workflow on every push/PR to main/dev, with the mock claude built explicitly for hermetic integration tests.
- **Memory index links**: agent `MEMORY.md` index lines are now markdown links to their topic files; the consolidation pass rewrites legacy lines on touch.

### Changed

- **Interval/cron triggers reworked** around a persisted `NextRunAt`: cron-only schedule computed at registration, restart-safe firing, one-shot catch-up of missed occurrences, automatic reload when `automations.json` changes on disk, day/time picker instead of raw cron text (legacy `Seconds` migrated to cron).
- **Dashboard tile registration is no longer required**: tiles appear as soon as their `.dashboard/<slug>/` folder exists; layout rows are created lazily on first move/resize.
- **MaxRunDuration contract honored**: chat sessions are no longer force-killed at 60 min; automation runs and memory consolidation get 30 min, dashboard tile refreshes 15 min, and `null` genuinely means no wall-clock timeout.
- **Column sort by due date replaced with modified date** — the due-date sort was a no-op (tickets have no due-date field); persisted sort preferences remain valid.

### Fixed

- **Duplicate board columns crashed the board**: self-healing dedupe migration, UNIQUE index on column names, idempotent column creation, rename-onto-taken-name refused, and the board now degrades instead of crashing on corrupted data.
- **SessionRegistry lost concurrent writes**: read-modify-write cycles are now atomic under the file lock, ending lost session IDs and regressed commit cursors.
- **DashboardTileGate permit leak**: a cancelled refresh winner permanently blocked all subsequent tile refreshes across all projects.
- **Engine tick starvation**: long inline automation actions (memory consolidation, PowerShell) detach to a background task instead of blocking every trigger in every project.
- **Ad-hoc subprocess runners consolidated** onto a hardened `ProcessRunner`: concurrent pipe drain (no more deadlocks), enforced wall-clock timeouts, process-tree kill, and a per-repository git semaphore so one slow repo no longer stalls all memory commits.
- **Multi-statement writes wrapped in transactions**: no more orphaned tickets after a crash mid column-rename/delete or member delete.
- **Migration overhead**: inline migrations now run once per database file instead of on every query, with new indexes on the board's hot paths; ALTER TABLE errors are no longer silently swallowed.
- **AgentRunDrawer** no longer kills the Blazor circuit with "Collection was modified" — event-buffer mutation moved onto the sync context.
- **Localization** falls back to English when a key is missing from the active language, and formats invariantly.
- **Test suite unhung**: steering tests no longer respawn mock subprocesses forever; full suite 472/472 in 17s.

### Security

- **Stored XSS**: all Markdig pipelines now `DisableHtml()`, and tile style attributes only accept validated CSS colors.
- **Path traversal** blocked on dashboard tile delete/move/resize/refresh (the delete sink validates the resolved path as defense in depth), and project/agent slugs are validated before touching the filesystem.
- **Image upload hardened**: real format sniffed from magic bytes (png/jpg/gif/webp only, no SVG), 10 MB cap, nosniff + sandboxing CSP on `/uploads/` responses.
- **Dependency pins**: SQLitePCLRaw 3.0.3 (CVE-2025-6965) and Microsoft.OpenApi 2.10.0 (GHSA-v5pm-xwqc-g5wc).

---

## [v0.9] — 2026-07-02

Ollama local model support, per-action model selection, and a centralized model catalog.

### Highlights

This release brings first-class local-model support: Ollama models are now selectable per-action and per-member through an OpenAI-compatible provider, with a model discovery endpoint and dedicated selectors in the chat drawer and member settings. Claude model support is centralized in a new `ClaudeModelCatalog`, which now also lists Fable 5 and Sonnet 5.

Reliability also improves: background agent runs get a longer default timeout, empty model selections no longer leak through as invalid state, and the `--disallowed-tools Memory` flag is no longer sent where it's a no-op or unsupported (Ollama models).

### Added
- **Ollama local model support** via an OpenAI-compatible provider, with a model discovery endpoint (`SaveLocalModelConfig`) and per-action / per-member model selectors.
- **`Member.DefaultModel`** with runtime model resolution used across chat and actions.
- **`ClaudeModelCatalog`**: centralizes the supported Claude model list; adds `claude-fable-5` and `claude-sonnet-5`.
- **Chat drawer model selector** (New Instruction), theme-consistent with the rest of the UI.
- **Streamed loading bubble**: `content_block_delta` text now streams directly into the chat drawer's loading bubble.
- **SSE error/stderr surfacing** in the chat drawer, with a forced new session on model change.
- **Kanban column pagination**: sorted columns load 20 tickets initially, 10 more per load-more.

### Changed
- Removed the "(default)" model option; unset selections fall back to `claude-sonnet-4-6`.
- Default background run timeout bumped from 30 to 60 minutes.
- Chat drawer stderr events are muted from the visible log; connectors warning suppressed.

### Fixed
- Empty model string now normalizes to `null` in `ActionExecutor` instead of leaking through as an invalid value.
- `--disallowed-tools Memory` dropped as a no-op flag, and skipped entirely for Ollama models.

---

## [v0.8] — 2026-06-16

Escape-key coverage, scroll preservation, real AskUserQuestion schema, and a much tighter agent process lifecycle.

### Highlights

This release finishes the Escape-key story started in v0.7: fullscreen editors now share a native confirm modal with dirty-check, the URL-loaded ticket panel is properly wired into the Escape stack, and handlers are re-registered after cancel so the second press still works.

The AskUserQuestion chat widget moves from prototype to production: it consumes the real CLI schema (`questions[].options[].label`), exposes an `IsAwaitingUserAnswer` flag, has a steering timeout, and a long-standing `SteeringQueue` race that swallowed mid-turn answers is fixed. The widget now renders with proper CSS variables instead of stray hex colors.

Agent process lifecycle gets two important fixes: claude subprocess trees are confined to a Win32 **job object** so a run can never leak children, and a force-kill kicks in after the `result` event if the process refuses to exit — no more hangs holding workspaces hostage. Chained `runAgent` actions (notably the judge) are now correctly dispatched in post-run processing.

The board preserves column scroll position on ticket open/close, the project delete control is relocated from the home card to a proper **danger zone** in ProjectSettings, and agent memory adopts a per-topic index layout (with the legacy `memory.md` still injected during the migration window).

### Added
- **Claude Opus 4.8** and **4.8-1M** model support across ActionEditor, Dashboard, and ProjectSettings.
- **Real AskUserQuestion CLI schema**: `questions[].options[].label` with `question`/`choices` aliases.
- **`IsAwaitingUserAnswer` flag** + steering timeout for AskUserQuestion turns.
- **Column scroll preservation** on ticket open/close via `board.js`.
- **Danger zone** in ProjectSettings: delete relocated from the home card.
- **Adversarial testing step** in the qa-tester skill.
- **Per-topic memory index**: `memory/MEMORY.md` scored index + on-demand topic files; native auto-memory disabled for agents.
- **README Dashboard section** with tile catalog and screenshot.

### Changed
- **EscapeKeyStack** wired into fullscreen editors (push in `OpenFullscreen` with dirty-check, dispose in Cancel/Save) and into the URL-loaded ticket panel.
- **Fullscreen ESC** uses an integrated native Blazor confirm modal; handler re-registered after cancel.

### Fixed
- **SteeringQueue race** that dropped mid-turn answers to AskUserQuestion.
- **AskUserQuestion widget**: submit button restored, CSS variables instead of hex colors.
- **Claude subprocess tree confined to a Win32 job object** so runs never leak children or hang the workspace.
- **Force-kill claude** after its `result` event when the process refuses to exit.
- **Chained `runAgent`** (judge) correctly dispatched in post-run action processing.
- **Legacy `memory.md` still injected** when present, to avoid recall loss mid-migration.
- **`board.js` loaded** so the column scroll-save JS interop resolves.

---

## [v0.7] — 2026-05-26

Agentic chat polish, dashboard reliability, and tag-based versioning.

### Highlights

This release turns the chat drawer into a real conversational surface: you can now steer agents mid-thinking, answer their questions as interactive bubbles, paste images, and resume runs that hit the max-turns ceiling — with messages that never silently drop on the floor.

The dashboard side becomes durable: tile refreshes and trigger runs persist their last-run timestamp and catch up after a restart, paused projects no longer waste cycles, and a friendly frequency picker covers the common "every N minutes / daily at HH:MM" cases.

Under the hood, versioning now flows from git tags via MinVer — which is exactly what made this release possible without touching a single csproj — and the automation engine has been split into a `TriggerHandler` + `RunStateManager` pair for easier reasoning.

Escape-key handling makes progress: the label and member managers now close on Escape with focus restored, and the legacy label/member buttons have been removed from the Board view. Several popups (ticket edition, title/description editors, tile add and edit, run history after navigating into an agent) still need wiring — expect more coverage in the next release.

### Added
- **Real-time steering**: inject text mid-thinking; messages dropped mid-turn are auto-replayed on the next turn.
- **AskUserQuestion bubbles** rendered as interactive prompts in the chat drawer.
- **Continue banner** when an agent hits max-turns, with one-click resume.
- **Image paste support** in the chat drawer.
- **Per-ticket worktrees**: helper scripts and a `{ticketId}` placeholder in `concurrencyGroup`, `mutuallyExclusiveWith`, and PowerShell args.
- **Per-ticket chain serialization** with debounce-on-completion to avoid duplicate runs.
- **Retry button** on the agent run drawer for failed runs.
- **Quota fallback model** triggered on rate-limit and usage-limit events.
- **Persist dashboard tile state**: `LastRefreshedAt` per tile with startup catch-up; same for interval/cron triggers via `LastRunAt`.
- **Pause-aware refresh**: skip dashboard tile refresh for paused projects.
- **Friendly frequency picker** for dashboard tiles, with daily-at scheduling.
- **Heatmap tile** enhanced with per-color intensity and an optional legend.
- **Escape key stack** broadened across popups (label/member managers included), with focus restoration.
- **Bidirectional column sort** via right-click context menu.
- **Agent running indicator** on project cards.
- **Release-update banner** with version compare and a dev simulate endpoint.
- **Markdown fallback** for deep content in chat; shared markdown pipeline now renders comment line breaks.
- `KITTYCLAW_TICKET_ID` env var exposed to agent subprocesses.

### Changed
- **Versioning via MinVer**: assembly version is derived from the latest `vX.Y.Z` git tag — no more manual csproj edits.
- **Endpoints split** into per-domain `Endpoints.*.cs` partial files.
- **AutomationEngine refactor**: extracted `TriggerHandler` and `RunStateManager`.
- **Member DELETE** cascade-clears assignments and protects the owner with HTTP 409.
- **OpenAPI**: typed response schemas, `Produces`/`ProducesProblem` annotations, `TicketSummary` vs `Ticket` distinction.
- **Legacy label/member management** buttons and popups removed from the Board view.
- **BoardFilterState** registered as scoped to isolate filter state per browser tab.

### Fixed
- `MainLayout` set to `InteractiveServer` rendermode to avoid a Body serialization crash.
- `FlattenJson` falls back to raw JSON when no body is extractable.
- `ReorderTicketAsync` now raises `TicketStatusChanged` when a column changes.
- `ticketInColumn` trigger now fires on unassigned tickets.
- `commitAsync` deferred until successful run completion to avoid partial commits on failure.
- Drop `--remote-control` and close stdin so claude runs don't deadlock; skipped entirely for chat sessions to prevent `payload.json` IPC conflict.
- `commitAgentMemory` uses the nested `.agents` git repo when present.
- PowerShell 5.1 fallback when `pwsh` is absent on Windows.
- Auto-continue chat run when steering messages are dropped mid-turn.

---

## [v0.6] — 2026-05-15

Dashboard tile pipeline overhaul, agent run robustness, and UX polish.

### Added
- **Script-first content pipeline** for dashboard tiles: tiles run a script that emits content, with UTF-8 stdout/stderr.
- **Folder-per-tile layout** with convention-based filenames under `.dashboard/`.
- **Global dashboard tile refresh semaphore** (size 1, LRU) to serialize refreshes and avoid concurrent claude sessions.
- Confirmation dialog before deleting an automation.
- `DashboardTileGate` documented in dashboard architecture docs.

### Changed
- `tile-chat` assistant raised to MaxTurns=25 and allowed to read existing files; now generates real `scriptContent` instead of a stub.
- README video replaced with YouTube thumbnail + animated WebP so it works in private browsing and across devices.

### Fixed
- Label remove button now visible on hover and no longer triggers ticket card click (#199).
- Prevent orphaned `Running` agent runs when `ClaudeRunner` pumps throw (#188).
- Dashboard tile refresh forces a fresh claude session each time so tools re-run instead of replaying.
- `TileSidecar.Prompt` and `Model` marked optional in the OpenAPI spec.

---

## [v0.5] — 2026-05-10

Customizable dashboards, AutomationEngine refactor, architecture docs.

### Added
- Customizable per-project **dashboard** view with `.dashboard/` files, REST tile API, and live tile rendering.
- **Chat-based tile creation** via AI with spinner and format instructions.
- **Auto-refresh dashboard** files via scheduled LLM prompts.
- Tile **edit button**, custom titles, and heatmap label polish.
- Cross-project ticket references using `#{slug}:{id}` syntax.
- **Documentalist** agent in the project template; new `Agents/` folder name (was `.agents/`).
- Dedicated `consolidateAgentMemory` action with externalized instructions.
- Compile-time completeness check for automation node types.
- Current model displayed in LOG and chat window headers.
- New `docs/` folder with per-feature architecture pages.
- Sort projects by name with context-menu options.
- New automations now persisted immediately, but disabled by default.
- API actions in QaRunner scenarios.

### Changed
- `AutomationEngine` split into focused components (`ActionExecutor`, `ProjectRuntimeManager`).
- `ClaudeRunner` split into `ProcessLifecycleManager` + `ClaudeStreamPump`.
- New-project template moved into top-level `ProjectTemplate/`.
- API: `author` field clarified as required on mutating endpoints (HTTP 400 if omitted); `agent:` prefix dropped from author convention.

### Fixed
- Mermaid tile SVG fills its tile and scales with resize.
- Outside-click no longer dismisses edit modals.
- Snapshot `_events` list before iteration in `AgentRunDrawer`.
- Web host URL fallback propagation (HTTP-only on :5000 when unconfigured; `--urls` CLI arg honored; HTTPS redirection/HSTS removed).
- QaRunner isolated from real-claude dispatch.

---

## [v0.4] — 2026-05-08

End-to-end QA runner, mock claude CLI, publish tooling.

### Added
- **`KittyClaw.QaRunner`** — Playwright-based end-to-end QA runner (isolated test instance + scenario runner).
- **`KittyClaw.ClaudeMock`** — mock `claude` CLI for token-free dogfooding and hermetic agent dispatch.
- `tools/publish-stable.ps1` — publish Web + QaRunner + ClaudeMock as siblings.
- `KITTYCLAW_DATA_DIR` override for isolated instances; `KITTYCLAW_API_URL` injected into agent skills.
- QA launch profile on port 5231 with an isolated data dir.
- Per-project quota fallback model.

### Fixed
- UTF-8 forced on `claude` subprocess stdin/stdout/stderr; UTF-8 mangling repaired in skill templates.
- QaRunner: CSS rendering restored, onboarding skipped, switched to `Load` (not `NetworkIdle`); `togglePause` endpoint corrected.
- Default host port 5230 for published builds.

### Changed
- Pause button styled orange (`#f59e0b`) on paused projects.
- Linux-only paths fixed in agent skills; `qa-tester` now required to run the app.

---

## [v0.3] — 2026-05-04

Chat with agents, run history, demo & early-access launch.

### Added
- **Chat** with agents: persistent messages, session management, target selection, SSE stream reattachment with optional timestamp filter, stop button for active runs.
- **Run history** drawer with related UI components.
- Per-ticket "updated" indicator that clears only on open ([#95](https://github.com/Ekioo/KittyClaw/pull/95)).
- `createTicket` automation action with localization and UI.
- `RunConcurrencyGate` to manage simultaneous `claude` subprocesses.
- Multiple-assignee support for the assignee-resume automation.
- Retry mechanism for session restoration on resume failure.
- Image paste support in the create-ticket popup.
- Confirmation dialogs for deleting members, columns, labels.
- `GetNextRunTimes` and next-run-time display in the UI.
- Demo video and early-access / demo-site links in the README.

### Changed
- Built-in `Memory` tool disabled to prevent divergent memory sources for agents.
- "Owner" member auto-seeded for new and legacy projects.

### Fixed
- Improved ticket-update detection (last-seen timestamps).
- Better error handling for loading automation configurations and `ClaudeRunner` empty-body cases.

---

## [v0.2] — 2026-04-23

Project rebrand to **KittyClaw**, agentic engine, onboarding.

### Added
- **Renamed `Todo` → `KittyClaw`** across solution, projects, and namespaces.
- **Onboarding** modal and project-creation workflow with workspace setup.
- **`AgentsTemplateService`** + embedded `ProjectTemplate/` written into each new workspace.
- Initial agent roster: code-janitor, committer, evaluator, groomer, producer, programmer, qa-tester (skills + memory).
- Persistent memory system for agents (`memory.md` per agent) with `commitAgentMemory` action.
- **Automation engine** replacing per-project `dispatcher.mjs`:
  - Visual automations editor with custom drag-and-drop.
  - Node library: triggers (`TicketInColumn`, `GitCommitTrigger` with file watcher + `ignoreAuthors`, `Interval`), conditions (`HasParent`, `NoPendingTickets` with `concurrencyGroup`, `TicketCountInColumn`, `allSubTicketsInStatus`, `sameAssignee`), actions (`runAgent`, `commitAgentMemory`, `executePowerShell`).
  - Live agent-run spinner on tickets + SSE drawer with collapsible message blocks, human-readable tool calls, Markdown rendering.
  - Agent run logs persisted to disk across restarts; "last run" + log button on completed runs.
  - Urgent firing queue + `ITrigger.TryHandleExternalSignal`; respects `IsPaused`.
- **Sub-tickets** with parent-child relationships, `parentId` filter, sub-ticket status chips on cards.
- **Pause/Play** toggle per project (persisted, i18n).
- **Centralized project settings** page; expose `automations`, `runs`, `browse`, `skills` endpoints.
- **i18n (FR/EN)** services + user preferences; per-view `LocalizationService` JSON files.
- Per-project `WorkspacePath` for local repo binding; workspace health check.
- Undo with keyboard shortcut.
- `Todo.Core.Tests` xUnit project (67 tests).
- `MIT` License + initial `README.md`.
- `run.bat` / `run.sh` for one-shot launch with hot reload.
- New logos and onboarding visuals.

### Changed
- Default column `OwnerReview` → `Review` for new projects.
- Drag from handle only; drawer autoscroll.
- `.agents/` runtime state ignored from git.

### Fixed
- Database initialisation; `commitAgentMemory` actually git-commits the memory file; `{assignee}` placeholder resolved.
- Sub-ticket statuses load regardless of parent-status filter.
- Persist claude sessions for ticket-less agents.

---

## [v0.1] — 2026-03-27

First public release. Basic kanban with REST API.

### Added
- Blazor Server + .NET kanban app (`Todo.Core`, `Todo.Web`).
- Project registry + per-project SQLite databases.
- Models: `Project`, `Ticket`, `Comment`, `TicketStatus`.
- Services: `ProjectService`, `TicketService`.
- REST API endpoints (`Api/Endpoints.cs`) — see `API.md`.
- Board page with reconnect modal, error/404 pages.
