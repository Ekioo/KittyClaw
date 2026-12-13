# Project secrets vault

## Purpose

Per-project, write-only secret storage. Owners register named secrets (environment-variable
names) through the API/UI; KittyClaw injects the values only into agent and automation
subprocesses that belong to the same project, and redacts them from run streams and logs.
Saved values are never returned by the API or UI.
Names must match the entire environment-variable identifier, including at the end
of the string; trailing line breaks are rejected. Values containing NUL are
rejected before storage because subprocess environments cannot preserve them.
Run redaction covers literal values and both default .NET and relaxed JSON
escaping, including escaped forward slashes. Encoded variants are processed
before shorter literal values. For provider JSON objects and arrays, KittyClaw
also checks decoded string tokens before publishing or persisting events.
Equivalent JSON escapes, including lowercase Unicode escapes, receive the same
redaction as literal text.

## Key components

| Component | Location | Role |
|---|---|---|
| `ProjectSecretVault` | `KittyClaw.Core/Services/ProjectSecretVault.cs` | Vault files, envelope format, per-project locking, atomic writes |
| `IProjectSecretProtector` + implementations | `KittyClaw.Core/Services/ProjectSecretProtection.cs` | Platform-native encryption of the vault payload |
| `ProjectSecretProtectors.CreateForCurrentPlatform()` | same file | Selects the native protector at startup |
| `MacOsKeychainKeyStore` / `LinuxSecretServiceKeyStore` | same file | Master-key storage in the native secret store |
| `SecretRedactor` | `KittyClaw.Core/Services/ProjectSecretVault.cs` | Strips secret values from streamed output |
| `Endpoints.ProjectSecrets` | `KittyClaw.Web/Api/Endpoints.ProjectSecrets.cs` | Write-only REST surface (`GET` list metadata, `PUT`, `DELETE`) |

Injection call sites: `AgentRunner` (agent subprocesses), `ColumnActionExecutor` and
`NetworkActionHandler` (automation/PowerShell subprocesses). The KittyClaw server process
environment is never mutated.

## Storage and on-disk format

Vault files live outside every workspace at `<data-dir>/secrets/<slug>.vault`
(see [Storage](./storage.md) for `<data-dir>`).

Current files use envelope version 3: `KCSV` magic (4 bytes), format version (1 byte),
protector id (1 byte), metadata length (4-byte little-endian integer), JSON metadata
(secret names and update times), then the protector's encrypted payload. Values remain
encrypted. Names and update times are deliberately visible to anyone who can read the
vault file, so the settings page can display names after a key is lost. The metadata is
checked against the encrypted document after a successful decrypt; until then it is
unverified. Do not put sensitive data in a secret name.

| Protector id | Platform | Mechanism |
|---|---|---|
| 1 | Windows | DPAPI, `CurrentUser` scope — the whole payload is a DPAPI blob |
| 2 | macOS | AES-256-GCM; master key in the login Keychain |
| 3 | Linux | AES-256-GCM; master key in the freedesktop Secret Service |

Vaults written by the #278 release are headerless raw DPAPI blobs; version 2 envelopes
also encrypted the names. Both remain readable with their original key and are upgraded
to version 3 on the next successful read or write. If such a vault has already lost its
key, its names cannot be recovered from that vault file. There is no downgrade path.
Vault values are bound to the machine and account that wrote them and are not portable
across machines or platforms; a protector mismatch fails closed.

## Platform dependencies

- **Windows** — DPAPI, no external dependency.
- **macOS** — the system `/usr/bin/security` CLI and the login Keychain. The master key is a
  generic password (service `KittyClaw project secrets`, account `kittyclaw`), written via
  `security -i` on stdin so it never appears in a process argument list.
- **Linux** — `secret-tool` from libsecret (package `libsecret-tools` on Debian/Ubuntu,
  `libsecret` on Fedora/Arch), a D-Bus session bus, and an unlocked keyring daemon
  (gnome-keyring, KWallet). Attributes: `service=kittyclaw.project-secrets`,
  `account=kittyclaw`. On headless hosts, unlock or start the keyring before using secrets.

## Fail-closed behavior

Native CLI calls drain stdout and stderr concurrently and enforce one 30-second
deadline over stdin writes, output reads and process exit. Each output stream is
limited to 64 Ki characters. Timeout, excessive output and pipe failures fail
closed; running processes are terminated, including descendants where supported.
Native stdout/stderr diagnostics are never appended to user-facing key-store
errors: a failed command may echo master-key material. Errors retain the store
name, exit code and unlock/install guidance.

There is no plaintext fallback under any circumstance. When the native mechanism is missing,
locked, or mismatched, operations throw `ProjectSecretProtectionUnavailableException` (or
`PlatformNotSupportedException` on unsupported platforms). Decrypt failures receive a safe,
actionable message instead of the native cryptographic error. REST endpoints return `503`
with `knownSecrets` from version 3 metadata and never echo secret values. The settings page
shows those names read-only and warns when older vaults have no recoverable metadata.
Agent runs fail before launching the provider when the vault cannot be opened, with a
specific vault error in the run stream. Failed reads and writes leave the vault untouched;
there is no automatic deletion or plaintext fallback. Back up and move an unreadable vault
aside before re-entering secrets with a new key.
