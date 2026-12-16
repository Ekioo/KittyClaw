# Managed public instance access

## Purpose and current delivery

Each opted-in installation gets a stable address such as
`https://my-office.kittyclaw.dev`, or the automatic
`https://kc-<installation-id>.kittyclaw.dev` when no name is chosen. The desktop connector and local
activation flow are implemented. The separate provisioning Worker
lives in the KittyClaw-Front repository under `remote-access-worker/`.

The Worker is deployed at https://remote-api.kittyclaw.dev with its dedicated D1
registry and request-limit bindings. The scoped runtime token is installed in Worker
secrets and is usable from Cloudflare servers. Real provisioning, public TLS,
authenticator login, interactive Blazor and uploads have been exercised against an
isolated installation. Full acceptance results are recorded below.

## Owner activation

Advanced in global settings links to the single [access mode selector](./access-modes.md) at `/access-setup`.
The old `/remote-setup` bookmark redirects there. Its
mutations require antiforgery validation. Remote callers cannot activate, pause or
read installation credentials through this page. The owner first enables
[account two-factor authentication](./account-association.md) on `my.kittyclaw.dev`
and associates the installation, then accepts Cloudflare transit. This same factor
also protects [local network access](./network-access.md). No Cloudflare account or API key is requested from the
end user.

Owners may choose an available name during first activation. Names use 3–32 ASCII
letters, digits or hyphens and are normalized to lowercase. Service names, existing
DNS records and the automatic `kc-` namespace cannot be claimed. The Worker checks
availability after validating the installation request; a D1 unique hostname constraint also
handles concurrent claims. The owner can choose another name after a refusal using the same installation ID and credential.

The protected identity persists the chosen name before registration. An ambiguous
response keeps that name fixed for retries. Once assigned, an address cannot be
renamed. Retirement releases its name after Cloudflare cleanup completes; the old
identity remains revoked. Existing automatic addresses and
protected identities without a chosen-name field remain compatible.

`RemoteAccessStore` persists a random installation ID and credential, protected with
the existing network Data Protection provider, before making an allocation request.
A failed or lost registration response can be retried with the same identity. The
broker origin and dedicated port are bound to this identity; an accidental service
change cannot forward the saved credential elsewhere. Registration validates the
returned instance ID, exact chosen or automatic HTTPS hostname and port.

The first successful activation reserves the address and binds the dedicated
loopback origin at runtime. `RemoteOriginListener` uses Kestrel endpoint reloading;
unchanged local and LAN endpoints stay bound, including their in-flight requests.
The exact registered hostname is added to the host allowlist through an options
change token; no wildcard public host is allowed. Before starting cloudflared, a
random per-process probe confirms that this application's protected middleware is
serving the origin port. An occupied or unavailable port leaves the connector off
and preserves an existing LAN mode. No origin port is opened before registration.
Later stop/resume operations retain the URL and require no restart. Stopping first closes the HTTP origin gate,
then cancels the connector and revokes browser sessions. Session revocation preserves
the authenticator but also signs out existing LAN sessions. Restarting a paused
installation keeps the dedicated origin bound and closed so resume is immediate.
Without an associated account with enabled 2FA, the connector is cancelled and
cannot start or resume. Disabling LAN access does not disable the account factor;
the separately opted-in tunnel can remain available through account authentication.

The setup page displays the public URL and its QR code, state, error explanation,
and a refresh link. This page also shows a locally generated QR code after
registration. The QR payload contains only the public HTTPS URL;
no installation credential or session is embedded. Paused access keeps
the same QR code and displays the paused state. No external QR service is called.
The setup page never renders the installation credential or tunnel token.

## Components and configuration

- `RemoteAccessStore`: encrypted `remote-access.json` ownership and opt-in state.
- `RemoteAccessBroker`: bounded HTTPS requests, per-installation bearer identity,
  no redirects, fixed response validation and safe user-facing error codes.
- `RemoteAccessConnector`: hosted supervisor, activation, pause, origin readiness,
  reconnect backoff and permanent-error intervention.
- `CloudflaredRuntime`: pinned binary download/integrity checks, hidden child
  process, readiness polling, stream draining and shutdown.
- `RemoteAccessSetupMiddleware`: local antiforgery-protected setup forms.
- `RemoteTunnelMiddleware`: dedicated origin boundary and browser API exceptions.
- `RemoteOriginListener`: runtime loopback endpoint configuration, readiness probe
  and exact-host allowlist refresh. [Kestrel endpoint reloading](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/kestrel/endpoints?view=aspnetcore-10.0#reload-endpoints-from-configuration)
  preserves endpoints whose configuration has not changed.
- Named `KittyClawLocal` HTTP client: existing server-side UI API calls use the
  trusted local listener rather than the browser's public origin. Caller cookies
  and installation credentials are never forwarded on these self-calls.

The broker defaults to `https://remote-api.kittyclaw.dev` and can be overridden
locally with `RemoteAccess:BrokerUrl` (a clean HTTPS origin). `RemoteTunnel:Port`
selects the initial dedicated port, default 5234. It must differ from the primary
and LAN listeners. Once registered, the saved port and assigned hostname define
startup configuration. The legacy `RemoteTunnel:Enabled`/`Hostname` settings remain
available for manually configured origin tests.

As elsewhere in KittyClaw, `KITTYCLAW_DATA_DIR` isolates the registry and key files.
Preserve `remote-access.json` and `network-keys/` together. Corrupt protected state
fails startup rather than discarding installation ownership. Copying a data directory
copies the identity; independent clones need a future ownership recovery flow.

## Connector lifecycle and integrity

Managed assets are pinned to cloudflared **2026.10.3** with their upstream SHA-256
digests compiled into `CloudflaredRuntime`. Windows x64, Linux x64/arm64 and macOS
x64/arm64 are supported. Other platforms report an explicit unsupported state.
The connector is fetched from the versioned Cloudflare GitHub release, bounded to
128 MiB and verified before execution. Cached assets are verified again before
being installed. macOS extraction accepts only the regular `cloudflared` entry.
Unix executables have owner read/execute permissions.

`TUNNEL_TOKEN` carries the in-memory connector credential into the child
environment. It is never included in command arguments, plaintext token files,
application logs or UI. Upstream stdout/stderr are drained without logging.
Auto-update is disabled so an upstream restart cannot bypass the pinned version.

The metrics endpoint binds an ephemeral loopback port. `/ready` must return 200
before the UI says connected. This confirms connector readiness, not a successful
remote browser login. Readiness loss clears the online state. Unexpected exit or
transient broker/network failure reconnects with bounded exponential backoff and
jitter. Retired identities, ownership failures and unsupported platforms await
owner intervention. Shutdown and pause cancel the attempt and kill the child tree.
The shared process runner also places the connector in a Windows kill-on-close
job, so an abrupt host exit cannot leave it running. Reconnection reuses an
installed executable when its bytes match the verified asset, avoiding attempts
to replace an identical executable still locked by an older process.

## Origin and browser protection

Headless clients can separately request [agent API access](./agent-api-access.md).
Owner-approved bearer grants authorize an explicit set of API routes and selected
projects; they do not issue browser sessions or grant MCP access. The restrictions
below continue to apply to browser requests and callers without an agent grant.

The origin listener is loopback-only, with an exact assigned public Host. Its port
marks requests as remote before the existing network authentication middleware, so
localhost transport cannot grant local privileges. It represents an explicitly
configured HTTPS edge; forwarding headers do not establish trust. The Cloudflare
ingress must preserve that Host and target this port, never the trusted agent port.

Every allowed request passes centrally verified account session protection.
The account flow and its ownership/PKCE/revocation boundary are
documented in [account association](./account-association.md). API, MCP and
OpenAPI paths remain denied except these browser requirements:

- `GET /api/engine/health` for reconnect checks;
- `GET /api/projects/<slug>/tickets/<id>/attachments/<attachment-id>` for authenticated file downloads;
- `GET /api/projects/<slug>/runs/<run-id>/stream` for authenticated SSE;
- `POST /api/images` with the exact public Origin for browser uploads.

Image requests with absent or cross-site Origin are denied even with a cookie.
The existing gate also validates Origin on Blazor handshakes and other requests.
Login pages use same-origin referrer policy so browser POSTs carry a usable Origin.
Remote setup GETs show an account-authenticated read-only summary; configuration
POSTs remain local-only. Pausing denies new origin requests
and revokes active remote transports even if a connector continues forwarding.

Cloudflare terminates public TLS and processes application traffic. This is not
end-to-end encryption past Cloudflare; the consent text describes Cloudflare transit.

An edge route in the account Worker handles unavailable public instances even when
the desktop is stopped. Registered instance browser navigations that receive a
tunnel/origin connection failure redirect to the portal with an unavailable notice
and manual retry link. The gateway preserves authentication errors, API responses,
streaming and WebSocket behavior. Its implementation and deployment are documented
in the front repository's `account-worker/README.md`.

## Provisioning service and release gates

The front repository's Worker README owns the broker API, D1 schema, quotas and resource lifecycle. Global Cloudflare credentials remain
in Worker secrets; each desktop receives only its own tunnel credential. Registration is open to every installation within the configured fleet quota. Durable state and exact resource lookups handle partial failures.
Permanent retirement differs from desktop pause and releases the name after cleanup.
On a confirmed broker retirement response, the desktop closes access, removes the
saved public URL and requires explicit activation with a fresh tunnel identity.

The service uses D1, rate limits and validated live DNS/HTTPS. Open enrollment without invitations was deployed on 2026-10-24 after explicit owner approval
(Worker version `eeb7c298-e61f-4076-9a8d-4a1ba3a40924`). Authentication and existing quotas remain unchanged.
Before general release, inspect fleet quotas, isolate rotation-only old-token
rejection, and run Android hardware, reconnect and SSE journeys. Finish recovery for lost or cloned installation identities and
establish fleet suspension, monitoring, backup and retention procedures.

## Verification and authoritative references

`RemoteAccessConnectorTests`, `RemoteTunnelTests` and `NetworkAccessTests` cover
ownership persistence, validation, supervision, readiness, pause/resume, origin
isolation, browser API exceptions, CSRF and session invalidation.
`RemoteAccessJourneyTests` runs Edge/Chromium against real Kestrel on an ephemeral
isolated port, with a fake broker and all hosted services removed. It enrolls the
authenticator through the UI, activates, pauses and resumes the same URL, and checks
desktop/mobile layouts. Enable it with `KITTYCLAW_REMOTE_DEBUG_E2E=1`; optionally set
`KITTYCLAW_TEST_BROWSER_CHANNEL`. Screenshots stay under ignored `.artifacts/`.

- [Pinned official release and asset digests](https://api.github.com/repos/cloudflare/cloudflared/releases/tags/2026.10.3).
- [cloudflared arguments and environment variables](https://developers.cloudflare.com/cloudflare-one/networks/connectors/cloudflare-tunnel/configure-tunnels/run-parameters/).
- [Pinned readiness implementation](https://raw.githubusercontent.com/cloudflare/cloudflared/2026.10.3/metrics/readiness.go).
- [cloudflared source and license](https://github.com/cloudflare/cloudflared).
- [Tunnels for Platforms](https://developers.cloudflare.com/tunnel/features/tunnels-for-platforms/).
- [DNS record quotas](https://developers.cloudflare.com/dns/manage-dns-records/).
- [Universal SSL coverage](https://developers.cloudflare.com/ssl/edge-certificates/universal-ssl/limitations/).
- [WebSockets and edge reconnect behavior](https://developers.cloudflare.com/network/websockets/).

The service's included capacities do not imply unlimited free hosting. Confirm the
current Cloudflare account quotas and operating budget before increasing fleet size.

## Opt-in real Cloudflare acceptance

`RemoteAccessLiveJourneyTests` is skipped unless `KITTYCLAW_REMOTE_LIVE_E2E=1`. It starts only its own child app on localhost:25832, with origin 25834,
LAN HTTPS 25833, a fresh ignored `.artifacts/remote-live/` data directory, mock CLI
providers and no user projects. It restarts that isolated app after registration,
then checks a unique chosen subdomain, default browser TLS validation, authenticator login, an interactive
Blazor round trip, authenticated image upload, cross-origin denial, pause/session
revocation, same-URL resume and permanent test-tunnel retirement. Cleanup stops the
child tree and attempts retirement even after failure. Private installation state
is retained for operator recovery if cleanup cannot complete.

This test is intentionally separate from the regular suite: running it creates real
Cloudflare resources and requires explicit operator authorization and credentials.
A timeout or a passing fake-backed test must never be described as live acceptance.

## Live acceptance result

On 2026-10-24, the opt-in real Cloudflare journey passed using a unique chosen
subdomain and an isolated app with mock provider CLIs. It verified trusted public
TLS, authenticator login, a Blazor WebSocket round trip, authenticated upload,
cross-origin denial, session invalidation on pause, same-address resume, renewed
login and permanent retirement. The Worker accepted the secret-update/disconnect/
delete sequence. Rotation-only rejection of an old connector token was not isolated.

The browser was desktop Edge with a mobile viewport; this does not claim physical
Android acceptance. All test identities were retired and cloud resources checked
separately. Evidence and protected test identities remain in ignored .artifacts/.
No real user project or main-instance data was used.

## Capacity and reservation alerts

Pending, active and revoking installations count against the service quota;
pausing access does not free a reservation. Retired installations do not count.

Accounts include one active associated installation. Local confirmation enforces
that limit atomically, including simultaneous confirmations. Tunnel registration
and connection independently verify the associated installation credential against
the account database, including active association and configured account MFA.
The first-party desktop restricts credential transmission to its trusted service.
A partial unique index
also limits each account to one non-retired tunnel reservation. Unclaimed legacy
reservations are bound on the first authenticated registration/connect. Disconnecting
an account prevents new connector tokens; the reconciler retires its tunnel resources.
Replacing a revoked association retires the old tunnel before reserving a new one.
Existing binaries need an application update to send server-verifiable ownership.

Every newly reserved URL with ten or fewer slots remaining creates a durable ntfy
notification. With the current limit of 50, reservations 40 through 50 each notify
the privately configured notification topic. Notifications contain used/maximum/remaining
counts, with urgent priority for the final slot. Successful deliveries are deduplicated
by installation ID; failures remain pending and can retry on later registration
requests. No periodic capacity monitoring is configured. See the front repository's
Worker README for delivery leases, failure recovery and D1 migration details.

At capacity, the broker returns `503 capacity_exhausted`. Updated desktop clients
show `RemoteCapacityExhausted`, explaining that new activations are temporarily
unavailable and local access remains available. Existing registrations still resume
and connect. The localized message requires the updated application binary.
