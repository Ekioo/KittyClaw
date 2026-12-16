# OpenAI Codex CLI

## Purpose

KittyClaw can dispatch an agent through the OpenAI Codex CLI when it is installed on
the host. Codex models use a `codex:` qualifier in stored configuration, for example
`codex:gpt-6.2-sol`. The qualifier distinguishes them from similarly named local
Ollama models and is removed before the model name is passed to Codex.

The built-in selector deliberately follows the compact set supported by current Codex
installations, with GPT-6.3 Astra and GPT-6.2 Astra and Sol first, followed by GPT-6, GPT-6.1, and GPT-5.6
Luna. [Codex removed GPT-5.6 Sol and Terra](https://learn.chatgpt.com/docs/models)
from the picker for most users. Use GPT-6.2 Sol and GPT-6.1 Terra for new selections.
KittyClaw leaves saved identifiers unchanged.
Codex does not expose a stable non-interactive model-list command, so this catalog
is versioned in KittyClaw; a custom `codex:*` identifier can still be persisted through the API.

## Key components

- `CodexCli` detects the executable from `KITTYCLAW_CODEX_BIN`, the application
  directory, its `tools` directory, or `PATH`, and exposes the selectable models.
  Windows also checks `%LOCALAPPDATA%/OpenAI/Codex/bin` and its version directories,
  then the current user's registered `OpenAI.Codex` Windows app package. This finds the
  desktop app's CLI even when its `WindowsApps` installation is absent from KittyClaw's `PATH`.
  Only existing executables that pass `--version` are accepted; incomplete updates are skipped.
- `ModelRouting` resolves a `codex:*` selection to a single `AgentDispatchTarget`.
- `AgentCliBackend` owns Codex command construction and session semantics.
- `CodexStreamAdapter` converts `codex exec --json` JSONL events into KittyClaw run
  events and records the Codex thread identifier for later resume operations.
- `GET /api/codex-models` supplies model selectors only when Codex is detected.

## Execution

New turns run through `codex exec --json` with the prompt on standard input. Existing
threads use `codex exec resume <thread-id> -`. KittyClaw passes the workspace as the
process working directory and preserves the same lifecycle, streaming, fallback, and
concurrency handling used by the other CLI backends.

To use a non-standard installation, set `KITTYCLAW_CODEX_BIN` to the executable path
before starting KittyClaw. To detect accidental upgrades of that executable, set
`KITTYCLAW_CODEX_EXPECTED_VERSION` to the version reported by `codex --version`.

## Project instructions

`AGENTS.md` is the provider-neutral workspace guide used by KittyClaw projects.
`CLAUDE.md` contains only `@AGENTS.md`, preserving Claude Code compatibility without
maintaining a second competing set of instructions.
