# REST API

## List and log pagination

The following reads always return bounded pages. Numbered lists return
`{ items, pagination }`, where `pagination` contains `page`, `pageSize`,
`totalCount`, `totalPages`, `hasMore` and nullable `nextPage`. This replaces the
previous bare-array responses. Filters apply before counting and paging.

| Route below `/api/projects/{slug}` | Default size | Ordering |
|---|---:|---|
| `/tickets` | 20 | Board order, creation date, then ID |
| `/tickets/{id}/activity` | 5 | Newest page, chronological within each page |
| `/runs` | 20 | Newest start first, then run ID |
| `/column-executions` | 20 | Newest claim first, then execution ID |
| `/approvals/requests` | 10 | Newest observation first, then request ID |
| `/approvals/decisions` | 10 | Newest creation first, then decision ID |
| `/approvals/receipts` | 10 | Newest sequence first |

Use `page` (starting at 1) and `pageSize` (1-100). Invalid sizes, pages below 1
and offsets exceeding a 32-bit integer return 400. Pages beyond the end return
empty `items` with accurate totals. There is no unlimited option. For example,
`GET /api/projects/demo/tickets?status=Todo&page=2&pageSize=20`.
Numbered pages reflect current data; insertions and transitions can shift them.

`GET .../runs/{runId}` keeps its run-detail shape and returns 5 `events` by
default. Pass `eventsPage` (starting at 1) and `pageSize` (1-100).
`eventsPagination` provides the same metadata as numbered lists. Page 1 contains
the newest events, in chronological order. Pagination covers only the retained
buffer (up to 500 events), and does not restore events already discarded. The
SSE stream keeps its existing behavior.

`GET .../chat/messages?target=...` returns 5 messages by default, using cursor
pagination: `{ items, pageSize, hasMore, nextBeforeId }`. Pass
`beforeId=nextBeforeId` to load older messages, and optionally `pageSize` (1-100).
The first page contains the newest messages, in chronological order. Positive
message-ID cursors remain stable when new messages arrive. Empty histories return
empty `items` and `nextBeforeId: null`; nonpositive cursors return 400.

Internal UI/service reads retain their existing behavior. MCP tools use the
same defaults, bounds and response envelopes as their REST equivalents.

## Ticket history pagination

`GET /api/projects/{slug}/tickets/{id}` always paginates `comments` and `activities`.
It returns 5 entries per collection by default. Query parameters `commentsPage`
and `activitiesPage` start at 1 and select pages independently. `pageSize` applies
to both collections and must be between 1 and 50; there is no unlimited option.
Invalid sizes, pages below 1 or offsets exceeding a 32-bit integer return 400.
For example: `GET /api/projects/demo/tickets/42?commentsPage=2&activitiesPage=1&pageSize=5`.

Page 1 contains the newest entries. Higher pages contain older entries; entries
within a page remain chronological, with IDs breaking timestamp ties. All ticket
activities, including JEV entries, are available through pagination.
`commentsPagination` and `activitiesPagination` each expose `page`, `pageSize`,
`totalCount`, `totalPages`, `hasMore` and nullable `nextPage`. Pages beyond the end
return an empty collection. `hasMoreComments` mirrors `commentsPagination.hasMore`.
Page offsets reflect the current history; new entries can shift later pages.

Other ticket fields keep their existing shape. Internal UI/service reads retain
their existing loading behavior. Write responses are unchanged.

[Ticket attachments](./ticket-attachments.md) use multipart
`POST /api/projects/{slug}/tickets/{id}/attachments` (`file` and `author`).
The response is HTTP 201 with attachment metadata and a download URL.
Matching GET routes list and download files up to 100 MiB.
Use `?inline=true` to append an image attachment to a ticket description.
The response includes its Markdown and preview URL. See
[images in descriptions](./ticket-attachments.md#images-in-descriptions).

Parent association (`PUT /api/projects/{slug}/tickets/{id}/parent`) accepts
`{"parentId":123,"focus":true}` to highlight the associated card in that parent's
sub-kanban. Detachment (`DELETE /api/projects/{slug}/tickets/{id}/parent?focus=true`)
uses the optional **query parameter** and highlights the detached card in the main
kanban. Both default to false and preserve their 204 success response. Rejected
operations do not request focus; detail panels remain closed.

Scheduling (`PATCH /api/projects/{slug}/tickets/{id}/schedule`) accepts optional
`focus: true` in its request body alongside `fireAt`, `author` and `targetStatus`.
After success it highlights the card in **Scheduled**, not the eventual promotion
column, without opening the detail panel. Omitted or false leaves navigation
unchanged. Invalid scheduling and missing tickets never request focus. The response
remains the scheduled ticket.

Transfers (`POST /api/projects/{slug}/tickets/{id}/transfer`) accept optional
`focus: true`, for example `{"targetProject":"destination","actor":"owner","focus":true}`.
After a successful transfer, connected views of the source or target project focus
the transferred card in the target project's kanban. Other project views are
unaffected. Focus uses the destination pipeline and column without opening the
detail panel. The transfer response is unchanged. Omitted or false leaves navigation
unchanged; rejected transfers never request focus.

Ticket moves also accept optional `focus: true`: `PATCH .../tickets/{id}/status`,
the root `PATCH .../tickets/{id}` (including moves by `pipelineId`/`columnId`), and
`PATCH .../tickets/{id}/reorder`. For example, the status endpoint accepts
`{"status":"Todo","author":"owner","focus":true}`. Focus is requested only after
a successful operation and targets the resulting pipeline and column. Omitted or
false leaves navigation unchanged; existing response formats are preserved.

Ticket creation (`POST /api/projects/{slug}/tickets`) accepts optional `focus: true`
in the JSON body. After successful creation it requests the same kanban card focus
as the dedicated focus endpoint below. Omitted or false preserves the existing
behavior. The response remains HTTP 201 with the created ticket and its Location
header. For example: `{"title":"Analyze release notes","createdBy":"owner","status":"Backlog","focus":true}`.

`POST /api/projects/{slug}/tickets/{id}/focus` focuses the ticket card in connected
views of that project without opening its detail panel or changing ticket data.
Returns `{ ticketId, pipelineId, columnId, url }`, or 404 for a missing project/ticket.
The URL selects the ticket's pipeline and parent kanban, reveals paginated cards,
clears text filters, scrolls to and highlights the card. With no matching connected
view, callers can still open the returned URL. The MCP equivalent is `focus_ticket`.

## Purpose
Exposes the project, ticket, comment, member, label, column, and workflow data over HTTP so that AI agents (and the Blazor UI) can read and mutate the board programmatically.

## Key components
- `KittyClaw.Web/Api/Endpoints.cs` — `MapApiEndpoints` entry point; route definitions are split across per-domain `partial class Endpoints` files in the same folder:
  - `Endpoints.Projects.cs`, `Endpoints.Tickets.cs`, `Endpoints.Columns.cs`, `Endpoints.Labels.cs`, `Endpoints.Members.cs`, `Endpoints.Runs.cs`, `Endpoints.Chat.cs`, `Endpoints.Dashboard.cs`, `Endpoints.Skills.cs`, `Endpoints.Images.cs`, `Endpoints.Browse.cs`.
- `KittyClaw.Web/Api/Contracts.cs` — request/response DTOs.
- `KittyClaw.Web/Api/OpenApiMarkdownGenerator.cs` — renders the live OpenAPI spec as human-readable Markdown; appends embedded reference guides (dashboard tiles) so agents can discover the full API surface from a single `GET /api/docs`.

## Entry points
- `GET /api/docs` — Markdown documentation, generated at runtime from the OpenAPI spec. Includes: schema tables for all request/response types (e.g. `TileSidecar` with allowed `template` values), a **Dashboard tiles guide** (template catalogue, sidecar format, creation walkthrough).
- `GET /openapi/v1.json` — machine-readable OpenAPI JSON.
- `/api/projects/{slug}/...` — projects, tickets, comments, columns, members, labels, mentions, and column workflows.
- `GET /api/projects/{slug}/chat/model?target={target}` — returns the model bound to an existing chat conversation. For legacy conversations with history but no stored binding, it returns the model from the last completed run; otherwise it returns `null`.
- `POST /api/projects/{slug}/tickets/{id}/transfer` — atomically transfers a ticket tree to another project while preserving identifiers and history; see [Lossless ticket transfer](./ticket-transfer.md).
- `POST /api/projects/{slug}/tickets` — creates tickets regardless of the number of blocked tickets. An explicitly configured blocking capacity on the destination column can refuse an arrival with HTTP 400.
- `GET /api/projects/{slug}/tickets/{id}/brief` — returns the canonical, provenance-preserving [evidence decision brief](./evidence-decision-briefs.md); returns `404` when the ticket does not exist or has no captured evidence.
- `POST /api/projects/{slug}/tickets/{id}/dependencies` — adds a directed "blocked-by" edge (body `{ "blockedById": <ticketId> }`) inside a serializable transaction so concurrent writes cannot produce a partial or cyclic graph. Returns `201` with the created edge, or `422` with a machine-readable `reason` (`self_reference`, `missing_ticket`, `incompatible_state`, `duplicate_edge`, `cycle`) when validation rejects it; malformed bodies return `400`. Cross-project references are rejected as `missing_ticket`.
- `DELETE /api/projects/{slug}/tickets/{id}/dependencies/{depId}` — atomically removes an edge. `204` on success; otherwise a structured `404` body with `reason: "dependency_not_found"`.
- `GET /api/projects/{slug}/tickets/{id}` exposes both dependency directions as `blockedBy` and `blocks` (each entry: dependency id, ticket id, title, status); the [kanban UI](./kanban-ui.md) renders them in the ticket panel.
- `GET /api/projects/{slug}/git` — Git status of the project's configured workspace (`GitRepositoryStatus`: workspace configured/exists, git availability, `.git` metadata detection, resolved repository root and current branch). `404` if the project does not exist.
- `POST /api/projects/{slug}/git/init` — runs `git init` strictly inside the configured workspace (no client-supplied path); see [per-ticket worktree workflow](./worktree-workflow.md#initializing-a-missing-repository). Returns `200` on creation, `409` if Git metadata already exists (directory or file `.git`), `400` for a missing/unconfigured workspace or unavailable git.
- `POST /api/projects/{slug}/chat/start` accepts an optional `images` array (`ChatImageDto[]`). Each DTO carries `dataUrl` (base64 data URL), `mime`, `name`, and `sizeBytes`. Server-side: MIME allow-list (JPEG, PNG, GIF, WebP), 5 MB per-image cap, 5 images per turn cap, base64 decoded and persisted as temporary files before being forwarded as `ImagePaths` to `AgentRunContext`. Invalid images return HTTP 400 `image_rejected`.
  Image bytes must have a signature matching the declared MIME type; the encoded
  length is capped before base64 allocation, independently of `sizeBytes`.
  Files are stored outside the repository under the system temporary directory
  (`KittyClaw/chat-images/<runId>/`), and rejected batches remove partial files.

- Pipeline-kit request streams are bounded to 8 MiB before parsing the archive,
  including when Content-Length is absent. Oversized confirmation uploads return
  413; empty or oversized analysis bodies return 400.
- Raw dashboard outputs use a sandboxed content security policy, including SVG
  files opened directly as documents. Generated SVG scripts cannot execute in
  the application origin.

- `GET /api/projects/{slug}/runs` accepts `includeCompleted`, `ticketId`, `page` and `pageSize` (default 20, 1-100). It returns active runs by default and retained terminal runs when requested. `limit` remains a legacy page-size alias (1-100); omit `pageSize` when using it.

## Conventions
- Comment creation returns HTTP `201` with the created `Comment` and a `Location` header; invalid content returns `400`, and a missing ticket returns `404`. Clients must treat `201` as success and reconcile an uncertain write before retrying it.
- `author` is **required** on every mutating endpoint; omitting it returns HTTP 400. Use `"owner"` for the human user, plain agent name (e.g. `"programmer"`) for AI agents.
- Ticket statuses must match an existing column name in the project — fetch columns before moving tickets.
- Cross-project ticket reference syntax in comments: `#id` (same project) and `#{slug}:{id}` (other project).
- Ticket endpoints declare typed response schemas via `.Produces<T>()` and `.ProducesProblem()`. The OpenAPI spec at `/openapi/v1.json` includes full response types and error codes (400, 404) for all ticket CRUD operations. `GET /api/docs` renders these schemas with accurate example values (e.g. `"author": "owner"` is shown in every mutating request body).
- `GET /api/projects/{slug}/tickets` returns ticket summaries in `{ items, pagination }`, while individual ticket endpoints return the `Ticket` type with paginated history.
- Cross-project transfers preflight identifiers and project-specific mappings. A conflict returns a validation error without mutating either database.

## Member deletion
- `DELETE /api/projects/{slug}/members/{memberId}` — removes a member and unassigns them from all tickets.
  - `204 No Content` — deleted successfully.
  - `404 Not Found` — member does not exist.
  - `409 Conflict` — member has slug `"owner"` and is protected; deletion is not allowed. Body: `{ "error": "cannot delete owner" }`.

## External dependencies
- [Storage](./storage.md) — reads/writes the per-project SQLite DBs.

Column creation/update requests accept `maxTickets` (0 = unlimited) and `capacityBlocking` (false = warning only). Both default to disabled/non-blocking.


## Independent column schedules

- `GET /api/projects/{slug}/scheduled-tasks?columnId=...` lists schedules (filter optional) and their next/last execution state.
- `GET /api/projects/{slug}/columns/{columnId}/scheduled-tasks` reads one column’s schedules.
- `PUT /api/projects/{slug}/columns/{columnId}/scheduled-tasks` replaces the complete task list with `{ "tasks": [...] }`.
- `DELETE /api/projects/{slug}/columns/{columnId}/scheduled-tasks` clears that column's schedules.

Read before replacing: retain existing IDs and all tasks you want to keep. Omitted tasks are removed;
new tasks without IDs receive server-generated IDs. Set `enabled: false` to pause a task.
Task fields are `name`, `cron` (five fields), `timeZoneId`, `enabled`, `ticketScope` (`None` or `FirstTicket`),
and ordered `actions`. Execution state is server-owned. Invalid cron, time zone, action scope, or cross-column
ID reuse returns 400 without replacing definitions; missing projects/columns return 404.
Python and direct program actions use the [shared action configuration](column-workflows.md#python-and-direct-program-actions).
The matching [MCP tools](mcp.md#independent-column-schedules) call the same application handlers.
