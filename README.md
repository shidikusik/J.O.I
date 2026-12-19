# J.O.I — personal AI companion for Windows

A native Windows desktop companion: C# / .NET 10 / WPF (MVVM), SQLite local
storage, NVIDIA NIM as the brain, automatic four-level long-term memory,
voice input/output, and an animated monochrome avatar.

**No Electron. No browser shell. No telemetry. Your data never leaves your PC —
except the chat text you send to your own NVIDIA NIM API key.**

## What it does

- **Chat engine** — streaming replies (OpenAI-compatible SSE against
  `https://integrate.api.nvidia.com/v1`), history, search, rename, delete,
  markdown rendering, stop generation mid-stream.
- **4-level memory** — working context, long-term facts, episodic summaries,
  relationship context. Extracted automatically after each reply, deduplicated,
  contradictions resolved (the newer statement wins), retrieval scored by
  keyword × importance × recency with token/char budgets.
- **Fixed personality** — JOI ships with a developer-designed character; there
  is no character editor, by design.
- **Voice** — microphone dictation (Windows Speech Recognition) and spoken
  replies (Windows TTS voices).
- **Avatar** — six states (Idle / Listening / Thinking / Speaking / Processing /
  Disconnected) drawn as monochrome vector geometry, animated at 30 FPS.
- **Desktop integration** — tray icon, global hotkeys
  (`Ctrl+Alt+J` show/hide · `Ctrl+Alt+M` microphone), always-on-top,
  compact + expanded window modes.
- **Security** — API key stored with Windows DPAPI (per-user), never logged,
  never written in plain text; SQLite migrations create file backups first.

## The monochrome rule

Strictly grayscale palette — `#080808 #111111 #171717 #292929 #888888 #DADADA
#F2F2F2`. No gradients, no neon, no RGB accents anywhere in the UI.

## Getting your NVIDIA NIM API key

1. Create a free account at <https://build.nvidia.com>.
2. **API Keys → Generate Key** (keys start with `nvapi-`).
3. Launch J.O.I → paste the key in the first-run wizard → *Verify key*.

If you skip this, every feature that needs the model shows a clear setup
message instead of failing silently.

## Build from source (Windows)

Requires the .NET 10 SDK.

```powershell
dotnet restore JOI.sln
dotnet build JOI.sln -c Release
dotnet test tests/JOI.UnitTests          # offline unit tests
$env:JOI_NIM_API_KEY = "nvapi-..."       # optional: real API integration tests
dotnet run --project tests/JOI.IntegrationTests
```

Self-contained single-folder publish:

```powershell
dotnet publish src/JOI.App -c Release -r win-x64 --self-contained true
```

Installer (Inno Setup 6, on Windows):

```powershell
iscc installer\joi.iss
```

## Build on Linux (cross-compile) and produce setup.exe

The WPF projects cross-compile from Linux as well — `Directory.Build.props`
sets `EnableWindowsTargeting=true`, so with a .NET 10 SDK and the Windows
targeting/runtime packs available locally:

```bash
dotnet restore src/JOI.App/JOI.App.csproj --configfile tools/offline/NuGet.offline.config
dotnet publish src/JOI.App/JOI.App.csproj -c Release -r win-x64 --self-contained true --no-restore
tools/make-setup.sh        # -> dist/J.O.I-Setup.exe
```

`dist/J.O.I-Setup.exe` is a single-file, self-contained installer (~100 MB,
no .NET required on the target machine): it confirms the install, extracts
the app into `%LocalAppData%\Programs\J.O.I`, creates Start-menu and
desktop shortcuts and an Add/Remove-Programs entry (HKCU, per-user). Running
it with `--uninstall` (also wired as the uninstaller) removes the program
files but **keeps chat data** in `%LocalAppData%\J.O.I`.

> Offline-packaging details (local NuGet feed, harvested WindowsDesktop
> targeting/runtime packs) live in
> [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md#sandboxed--offline-builds).

## Tests

| Suite | Needs | Run |
|---|---|---|
| `tests/JOI.UnitTests` | nothing (offline, fake HTTP + temp SQLite) | `dotnet run --project tests/JOI.UnitTests` |
| `tests/JOI.IntegrationTests` | `JOI_NIM_API_KEY` env var | `dotnet run --project tests/JOI.IntegrationTests` |

Without the key the integration suite prints `SKIP` and exits 0 — it never
pretends to have run.

## Repository layout

```
JOI.sln
src/JOI.App            WPF shell: windows, view models, tray, hotkeys, markdown, avatar view
src/JOI.Core           contracts, models, personality, prompt builder, utilities
src/JOI.AI             NVIDIA NIM client, SSE parsing, request builder, model catalog
src/JOI.Memory         extraction pipeline, retriever, summarizer
src/JOI.Data           SQLite stores + migrations with automatic backups
src/JOI.Avatar         animation state machine (headless, unit-tested)
src/JOI.Infrastructure DI wiring, file logging, DPAPI key protection, chat engine
src/JOI.Voice          Windows speech-to-text / text-to-speech / mic level meter
tests/                 TestKit runner + unit + integration suites
assets/                 iconography (monochrome)
installer/              Inno Setup script
docs/                   user guide + development notes
tools/offline/          offline NuGet feed generator (used by sandboxed CI)
```

## Documentation

- [docs/USER_GUIDE.md](docs/USER_GUIDE.md) — setup, daily use, troubleshooting
- [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) — architecture, testing, packaging

## Privacy

No telemetry, no accounts, no hidden network calls. Network traffic is limited
to the NVIDIA NIM endpoint you configure. Logs live in
`%LOCALAPPDATA%\JOI\logs` and never contain your API key.
