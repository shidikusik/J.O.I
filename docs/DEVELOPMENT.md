# J.O.I development notes

## Target stack

- .NET 10, C# (latest), WPF with hand-rolled MVVM (no MVVM framework —
  `ObservableObject` + `RelayCommand`/`AsyncRelayCommand` in
  `src/JOI.App/ViewModels`, ~120 lines, fully under our control).
- SQLite via `Microsoft.Data.Sqlite` 8.0.5 + SQLitePCLRaw 2.1.6.
- NVIDIA NIM — plain `HttpClient`, OpenAI-compatible SSE, zero AI SDKs.
- Voice — `System.Speech` (Windows built-ins) + `NAudio` for mic levels only.
- Logging — minimal rotating file logger (no Serilog/NLog).

## Architecture

```
┌──────────── JOI.App (WPF) ────────────┐
│ MainWindow · views · view models ·    │
│ tray · hotkeys · markdown · avatar    │
└───────┬───────────────────┬───────────┘
        │                   │
┌───────▼──────┐   ┌────────▼─────────┐
│ JOI.Voice    │   │JOI.Infrastructure│  DI, file log, DPAPI,
│ STT/TTS/mic  │   │  ChatEngine      │  secret store
└───────┬──────┘   └───┬─────────┬────┘
        │              │         │
┌───────▼──────────────▼──┐ ┌────▼─────────────┐
│ JOI.Core (contracts,    │ │ JOI.AI (NIM      │
│ models, personality)    │ │ client, SSE)     │
└───────▲─────────────────┘ └────┬─────────────┘
        │                        │
┌───────┴─────────┐      ┌───────▼────────────┐
│ JOI.Data        │      │ JOI.Memory         │
│ SQLite + migr.  │      │ extract/retrieve/  │
│ + auto-backup   │      │ summarize          │
└─────────────────┘      └────────────────────┘
         JOI.Avatar — headless animation math (no WPF dependency)
```

Design rules that matter:

- **All streaming uses the two-phase iterator pattern** (`try/finally` around
  `yield`, never `try/catch` — C# forbids yields in try-with-catch).
- **ChatEngine persists messages itself**; view models only consume deltas.
- **Post-turn work** (summary refresh + memory extraction) runs after a
  completed reply; partial text after **Stop** is kept and persisted.
- **Migrations** bump `PRAGMA user_version` inside a transaction and
  `VACUUM INTO` a timestamped backup first (keep 10).

## Testing

- `tests/JOI.TestKit` — tiny reflection runner: `[Test]` on `*Tests` classes,
  `Assert.*` helpers, exit code = failures. No xUnit/NUnit dependency.
- Unit tests are fully offline: `FakeNimHandler` scripts SSE responses,
  SQLite uses temp files.
- Integration tests hit the real API **only** when `JOI_NIM_API_KEY` is set;
  otherwise they print `SKIP` and exit 0. They are never counted as passing
  when they did not run.

Run:

```bash
dotnet run --project tests/JOI.UnitTests
JOI_NIM_API_KEY=nvapi-… dotnet run --project tests/JOI.IntegrationTests
```

## Sandboxed / offline builds

`Directory.Build.props` supports `-p:JoiTfm=net9.0` so the solution can be
compiled with an older SDK when .NET 10 is unavailable; every non-Windows
project conditions its `net10.0` TFM on `$(JoiTfm)`.

Package restore in restricted environments uses the local feed:

```bash
python3 tools/offline/make-feed.py       # builds tools/offline/feed/*.nupkg
dotnet restore <proj> -p:JoiTfm=net9.0 --configfile tools/offline/NuGet.offline.config
dotnet build   <proj> -p:JoiTfm=net9.0 --no-restore
```

`JOI.App` and `JOI.Voice` target `net10.0-windows` and **cross-compile on
Linux** thanks to `EnableWindowsTargeting=true` in `Directory.Build.props`
(the WindowsDesktop SDK ships inside the .NET SDK; only the
`Microsoft.WindowsDesktop.App.Ref` / `*.Runtime.win-x64` packs must be
present — offline builds source them from the local feed). Full XAML
compilation (`PresentationBuildTasks`) runs as part of the normal build.

Offline packages required for a Windows publish (all produced/collated by
`tools/offline/make-feed.py` plus `tools/craft` helpers in `.toolchain/`):

- `Microsoft.WindowsDesktop.App.Ref` — harvested from a committed SDK layout
  (installed into `<sdk>/packs/` or served as a nupkg from the feed).
- `Microsoft.{NETCore,WindowsDesktop,AspNetCore}.App.Runtime.win-x64` —
  crafted from a harvested Windows `shared/` framework folder: PE-classified
  managed/native files, `data/RuntimeList.xml` with `Type=Resources` +
  `Culture` entries for satellites (required by `ResolveRuntimePackAssets`).
- `Microsoft.NETCore.App.Host.win-x64` (apphost) and `System.Speech` /
  managed `Microsoft.Extensions.*` assemblies.

Restore always uses `--configfile tools/offline/NuGet.offline.config`;
publish runs with `--no-restore`.

## Packaging

- **Self-contained EXE**: `dotnet publish src/JOI.App -c Release -r win-x64
  --self-contained true` (the csproj already enables this for Release).
- **Installer (Windows-native)**: `installer/joi.iss` (Inno Setup 6) —
  per-user install into `%LocalAppData%\Programs\J.O.I`, Start-menu
  shortcut, optional desktop shortcut, uninstaller that **keeps user data**.
- **Installer (cross-platform, shipped)**: `tools/make-setup.sh` zips the
  app publish folder into `installer/Setup/payload.zip` and publishes
  `installer/Setup/` — a single-file, self-contained `JoiSetup.exe`
  (`PublishSingleFile` + embedded payload) → `dist/J.O.I-Setup.exe`.
  `JoiSetup` extracts to `%LocalAppData%\Programs\J.O.I`, writes Start
  menu/desktop shortcuts and the HKCU `Uninstall` registry key, offers to
  launch the app, and supports `--uninstall` (keeps `%LocalAppData%\J.O.I`
  data). Restore for the setup project pins `-p:RuntimeIdentifier=win-x64`
  and sets `EnableSingleFileAnalyzer=false` (its ILLink package is not
  available offline; the bundler itself ships in the SDK).

## Security checklist

- [x] API key: DPAPI (`CryptProtectData`, CurrentUser) — never plain on disk
- [x] No secrets in logs (logger never receives the key; crash logs reviewed)
- [x] No telemetry, no analytics, no background network calls
- [x] Destructive actions (erase memories, delete chat) confirm + back up first
