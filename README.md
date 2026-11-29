<p align="center"><img src="docs/assets/jupiter-vi-banner.png" alt="Jupiter-VI logo above a neon coastal city, with the planet Jupiter filling the sky" width="100%"></p>

<h1 align="center">Jupiter-VI</h1>

<p align="center">An experimental, open-source Windows frontend and emulator research project.</p>

<p align="center">
  <a href="https://github.com/haxtation/Jupiter-VI/releases/latest"><strong>⬇ Download for Windows</strong></a>
  &nbsp;·&nbsp;
  <a href="docs/BUILDING.md">Build from source</a>
</p>

<p align="center">
  <a href="https://github.com/haxtation/Jupiter-VI/actions/workflows/ci.yml"><img alt="CI" src="https://github.com/haxtation/Jupiter-VI/actions/workflows/ci.yml/badge.svg?branch=main"></a>
  <a href="https://github.com/haxtation/Jupiter-VI/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/haxtation/Jupiter-VI?display_name=tag"></a>
  <a href="LICENSE"><img alt="License: GPL-3.0-or-later" src="https://img.shields.io/badge/license-GPL--3.0--or--later-blue.svg"></a>
</p>

> **Experimental compatibility:** GTA VI has **not** been verified to launch successfully. A valid folder, detected hardware, a passing build, or an emulator process starting does not establish successful gameplay.

Jupiter-VI is based on Neptune and VIctory. The Windows frontend helps users inspect graphics capabilities, configure the emulator, and collect diagnostics. The project does not include game files, firmware, keys, an Xbox account or store service, or a verified game-boot path.

## See the application

These are genuine captures of the released **v0.1.1** Windows application. This machine uses Intel UHD integrated graphics, which the frontend reports as unsupported for emulator execution. The launch and warm-up actions are disabled; no game launch was attempted.

<p align="center"><strong>Home — the unsupported GPU state and experimental compatibility notice</strong><br><img src="docs/assets/screenshots/home.png" alt="Jupiter-VI v0.1.1 Home page on Intel UHD. The app says a dedicated non-UMA GPU is required, GTA VI launch is unverified, and emulator actions are disabled." width="100%"></p>

<p align="center"><strong>Hardware — detected host and D3D12 capabilities</strong><br><img src="docs/assets/screenshots/hardware.png" alt="Jupiter-VI Hardware page showing Intel UHD integrated graphics, D3D12 feature level 12_0, shader model 6.6, Wave16, and no mesh shaders; the page explains these limits." width="100%"></p>

<p align="center"><strong>Tutorial — setup and compatibility guidance</strong><br><img src="docs/assets/screenshots/tutorial.png" alt="Jupiter-VI tutorial page explaining hardware checks, game-folder validation, profiles, shader warming, launch results, and diagnostics." width="100%"></p>

<p align="center"><strong>About — project links and notices</strong><br><img src="docs/assets/screenshots/about.png" alt="Jupiter-VI About page with links to the repository, issues, Windows release, README, license, and affiliation notice." width="100%"></p>

## What the current release provides

- A Windows WPF frontend with Home, Game Setup, Hardware, Diagnostics, Tutorial, Settings, and About pages.
- Host capability reporting and a DXGI adapter picker. The selected adapter LUID is passed to the core; a stale selection is not silently replaced.
- Emulator data and caches default to a writable portable folder beside the launcher. Settings can move these data folders to another drive; the small GUI configuration remains in the Windows user profile.
- Diagnostic export with a preview so users can review the report before sharing it.
- A Rust Victory-derived core using Direct3D 12. A working D3D12 device alone is not enough: shader and pipeline requirements are checked separately.

The interface does not currently provide a real host FPS limiter, general resolution scaling, user profiles, or a verified installer. Account-dependent and game/add-on license queries fail closed; the project does not bypass account services, DRM, licensing, or console security.

## Download and run

1. Download the `Jupiter-VI-Windows-x64.zip` portable package from the [latest GitHub Release](https://github.com/haxtation/Jupiter-VI/releases/latest).
2. Extract the **entire** ZIP to a writable folder. Start `JupiterVI.exe` at the extracted folder's root and keep `victory.exe` and the other package files beside it. The package is self-contained for .NET; Windows graphics and emulator hardware requirements still apply.
3. Windows SmartScreen may warn because this experimental application is unsigned. Check that the ZIP came from the Jupiter-VI Releases page before deciding to run it.
4. In Game Setup, select the folder containing a game copy you are legally authorized to use. Folder checks only look for expected files; they do not verify ownership or compatibility.

No game files, firmware, keys, or other proprietary game data are distributed here.

## Hardware and compatibility

The emulator core currently requires a **dedicated, non-UMA Direct3D 12 adapter** and the graphics capabilities used by its active rendering paths. The launcher can open on integrated graphics for inspection, but it refuses emulator commands when no dedicated adapter is confirmed. Integrated graphics, software adapters, and unknown adapters are not supported for execution.

Compatibility is title- and path-specific. For example, the released app on Intel UHD reports Wave16 and no mesh shaders. Wave16 cannot run current required Wave32 shader paths, and missing mesh shaders can prevent rendering pipelines. Choosing a lower console profile does not add either capability. See [hardware compatibility](docs/COMPATIBILITY.md) for the source-backed requirements and current limits.

**GTA VI compatibility is experimental and has not been verified to launch successfully.** The prior Neptune package notes describe another build and a reported test configuration; they are retained for attribution and historical context in [docs/NEPTUNE-README.txt](docs/NEPTUNE-README.txt), not as verification of this version.

## Build from source

For the complete, reproducible Windows build and portable-package commands, see [Build instructions](docs/BUILDING.md). In brief, a Windows x64 build needs Visual Studio Build Tools with MSVC and the Windows SDK, Rust 1.98.1 (pinned in `rust-toolchain.toml`), and the .NET 8 SDK with Windows Desktop support:

```powershell
. .\scripts\dev-env.ps1
cargo build --release -p victory
dotnet build .\gui\JupiterVI.csproj -c Release
```

The repository's development helper redirects Cargo output to `E:\JupiterVIData\cargo-target`; WPF output and intermediates remain in this checkout. Use the exact command in [docs/BUILDING.md](docs/BUILDING.md), which invokes [`scripts/package-windows.ps1`](scripts/package-windows.ps1), to create the portable ZIP. A successful build is not evidence of game compatibility.

## Report a problem

Open a [GitHub Issue](https://github.com/haxtation/Jupiter-VI/issues) with the steps to reproduce, the exact error, and relevant host capability details. Use the launcher's **Export diagnostics** action when useful. Review the preview and remove private information before attaching the report. See [diagnostics instructions](docs/DIAGNOSTICS.md).

## Documentation

- [First-run setup](docs/SETUP.md)
- [Compatibility status and hardware requirements](docs/COMPATIBILITY.md)
- [Troubleshooting](docs/TROUBLESHOOTING.md)
- [Diagnostics export](docs/DIAGNOSTICS.md)
- [Launcher configuration](docs/CONFIGURATION.md)
- [Build and portable packaging](docs/BUILDING.md)
- [Release process](docs/RELEASE.md)
- [Contributing](CONTRIBUTING.md)
- [Security reporting](SECURITY.md)
- [Asset policy](docs/asset-policy.md)
- [Source code](https://github.com/haxtation/Jupiter-VI)

## Credits and license

Jupiter-VI retains the GPL-3.0-or-later license and upstream attributions. It is based on Marvisak/VIctory and includes work from Neptune (Traffic and imgone), fxceless, myokex, soldsawn, Belobug, ShakiraRED-dt, ZSlayerHQ, JoshuuDev, skornuta, Trexies, zm0kie, and other contributors. See [docs/NEPTUNE-README.txt](docs/NEPTUNE-README.txt) and [docs/UPSTREAM-README.md](docs/UPSTREAM-README.md) for inherited attribution details. Dependencies and third-party components retain their own licenses; see [LICENSE](LICENSE).

Jupiter-VI is not affiliated with or endorsed by Rockstar Games, Take-Two Interactive, or Microsoft. Do not redistribute proprietary game files, firmware, keys, or user data with this project.
