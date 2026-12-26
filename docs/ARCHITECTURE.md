# How ZerkiWatch works

`ZerkiWatch.bat` is a polyglot: the first lines are batch code that asks for administrator rights and starts `powershell` with a command that reads the file itself and runs everything after the `#PSSTART` marker. This keeps the project to **one readable file** and avoids any installer or compiled binary.

## Main parts (all in `ZerkiWatch.bat`)
| Part | What it does |
|---|---|
| i18n block | Loads texts from the embedded `lang` data (plus optional external `lang\*.txt`), picks the language, provides `T 'key'` and `Tf 'key' @(args)`. |
| `MN` (C# via `Add-Type`) | Win32 helpers: CPU / memory counters, window dragging, taskbar rectangle, full-screen detection, screen-off, working-set trimming. |
| `NetEtw` (C#) | Starts a Windows ETW trace (`Microsoft-Windows-Kernel-Network` through `logman`) and aggregates bytes per process for the per-app / per-service bandwidth. |
| Firewall logic | Computes "everything except private ranges" as IP intervals and creates two Windows Firewall block rules (in / out), group `ZerkiWatch-LocalOnly`. Removing the group = Internet mode. |
| UI | WinForms + GDI+ custom-drawn window, floating bar, taskbar docking, tray icon and menu, history window. |
| Remote | `HttpListener` on `https://+:8765/` (local CA + server certificate in `Cert:\LocalMachine\My`, bound with `netsh http add sslcert`; no HTTP fallback), a firewall rule limited to `LocalSubnet`, a password check (header `X-Pin` only) with 5-failure / 60 s lock-out, and the web page (`$PageHtml`) built per language by `Build-Page`. |
| History | `history.csv`, `totals.csv`, `apps.csv` in `%APPDATA%\ZerkiWatch`. |

## Languages
`lang/*.txt` are the source of truth. `tools/embed-lang.ps1` copies them (non-ASCII → `\uXXXX`) between `# LANGDATA BEGIN` / `# LANGDATA END` so the app stays a single ASCII file. At run time external `lang` folders can add or override languages. The web page contains `{{p.key}}` tokens (replaced with HTML-escaped text) and a `LG` JavaScript object with all `p.*` texts.

## Conventions
- ASCII only, CRLF, Windows PowerShell 5.1 compatible (no ternary, no `?.`, no 2-D indexing tricks that PowerShell 7 tolerates but 5.1 does not).
- Update the UI from the UI thread; background work uses runspaces / timers.
- Log with `Write-Log` in English.

---

# ZerkiWatch 8 (C# / WinUI 3), folder `app/`

The native version is a normal .NET solution; the PowerShell version above is not touched by it.

| Project | What it holds |
|---|---|
| `app/ZerkiWatch.Core` | Everything that is not drawing, so that it can be tested without a screen: firewall engine (Windows Firewall COM interface), monitoring (speed, CPU, memory, graphics card, disks), per-program usage (ETW), history files, alerts, iPhone remote (HTTPS server, password, certificates, web page), configuration file, languages, color themes, startup options. |
| `app/ZerkiWatch.App` | The WinUI 3 program: main window and its tabs, floating bar, desktop widget, alert notice, tray icon and menu, welcome window. Unpackaged and self-contained (the .NET runtime and the Windows App SDK are published with it), started with administrator rights like the `.bat`. |
| `app/ZerkiWatch.Tests` | xUnit tests of the core (calculations, files, languages, themes, the remote server...). |
| `tools/smoke-*.ps1` | Tests on a real Windows machine (the GitHub runner): the program is started, used like a person would (mouse, keyboard, the accessibility interface of Windows, a real browser for the iPhone page) and photographed. |
| `tools/installer/ZerkiWatchApp.iss` | The installer (Inno Setup). |

How it is built and checked: `.github/workflows/build-app.yml` runs on a Windows runner for every change: tests, publish, the smoke tests above, the installer (installed, updated while running, started, uninstalled), then the zip, the installer and a SHA-256 file are kept as an artifact with a build-provenance attestation. On a Windows PC with the .NET SDK 10: `dotnet test app\ZerkiWatch.Tests\ZerkiWatch.Tests.csproj` and `dotnet publish app\ZerkiWatch.App\ZerkiWatch.App.csproj -c Release -r win-x64 -o publish`.

## Conventions of the C# version
- **Texts**: the program reads `lang/*.txt` (shared with the `.bat`) and, on top of them, `app/ZerkiWatch.Core/Strings/<code>.txt` (plain UTF-8, `key=value`). A test checks that every text exists in the six languages with the same `{0}` values.
- **Colors**: `app/ZerkiWatch.Core/Theme/AppTheme.cs` is the only place where colors are chosen (dark, light and four tinted dark themes). `App.xaml` holds the dark theme (a test keeps both equal); the chosen theme is given to those brushes when the program starts, so a change of theme restarts the program. Never write a color in a screen: use a name of `App.xaml` (`Palette.Brush("ZwCard")`).
- **Settings and data**: `%APPDATA%\ZerkiWatch\config.txt` and the history files are the ones of the `.bat` (same keys).
- **Errors**: a problem inside a timer or a queued call is written in `app.log` (never left to crash the program); `--demo` shows invented numbers and never touches the firewall.
- **Command line** (for tests and screenshots): `--demo`, `--tab`, `--lang`, `--theme`, `--bar`, `--widget`, `--tray`, `--quit-on-close`... see `app/ZerkiWatch.Core/StartupOptions.cs`.
