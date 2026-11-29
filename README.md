<p align="center"><img src="docs/assets/jupiter-vi-banner.png" alt="Jupiter-VI logo above a neon coastal city, with the planet Jupiter filling the sky" width="100%"></p>

# Jupiter-VI

Jupiter-VI is an open-source experimental Xbox emulator project with a
Windows frontend exploring hardware-aware configuration and GTA VI
compatibility.
It is based on Neptune and VIctory.

[**⬇ Download for Windows**](https://github.com/haxtation/Jupiter-VI/releases/latest) ·
[Build from source](docs/BUILDING.md)

> **Experimental compatibility:** GTA VI compatibility has not been verified
> to launch successfully. A build, folder check, or emulator process start is
> not evidence of a successful game launch.

The launcher can open on systems with integrated graphics for diagnostics,
but emulator commands require a D3D12 adapter that reports non-UMA (dedicated
graphics memory architecture). Required shader and pipeline capabilities are
checked separately. See [hardware compatibility](docs/COMPATIBILITY.md).

The current HLE does not provide an authorized Xbox account or store service.
Account-dependent operations and game/add-on license queries fail closed.
Titles that require those services stop there. No account, entitlement, DRM, or
console-security bypass is provided.

No game files, firmware, keys, or other proprietary game data are included.
Use only software and materials you are authorized to use. This project is not
affiliated with Rockstar Games, Take-Two Interactive, or Microsoft.

## Current status

- Windows WPF frontend and the Rust Victory-derived emulator core build from
  this repository.
- The frontend has dedicated Home, Game Setup, Hardware, Diagnostics,
  Tutorial, Settings, and About pages. Its DXGI GPU picker remembers the
  selected adapter LUID and passes that same adapter to the core; a stale
  selection is not silently replaced.
- Emulator data and caches default to a writable portable folder beside the
  launcher. Settings lets users choose another drive, while the small app
  configuration remains in the user's Windows profile. The development helper
  redirects build caches and temporary files to E: on this checkout.
- The current graphics backend uses Direct3D 12. D3D12 availability alone
  does not mean a host supports the shader operations or pipelines a title
  needs.
- The current Intel UHD adapter reports Wave16 and no mesh shaders. Shader
  execution checks that require Wave32 are skipped with an explicit hardware
  limitation; the passing workspace tests do not verify GTA VI launch. See
  [compatibility](docs/COMPATIBILITY.md) for the source-backed capability
  requirements and limits.
- The interface does not currently provide a real host FPS limiter, general
  resolution scaling, user profiles, or a verified installer.
- The launcher can export a locally saved diagnostics ZIP after showing a
  sanitized preview. It never uploads the archive.
- A Windows x64 portable package can be built with
  [the packaging script](scripts/package-windows.ps1). The package is
  self-contained for .NET; emulator GPU and Windows graphics requirements
  still apply.
- Previous Neptune package notes describe a different build and one reported
  test configuration. They are retained for attribution and historical
  context in [docs/NEPTUNE-README.txt](docs/NEPTUNE-README.txt); those reports
  are not verification of this source revision.

## Download and run on Windows

Download the `Jupiter-VI-Windows-x64.zip` portable package from
[GitHub Releases](https://github.com/haxtation/Jupiter-VI/releases/latest).
Extract the entire ZIP to a folder you can write to. The launcher is
`JupiterVI.exe` at the ZIP root; run it there and keep the adjacent
`victory.exe` and runtime files in place. No separate .NET installation is
required by this self-contained package. The host OS and driver must provide
the Direct3D 12 shader features required by the selected graphics paths; a
working D3D12 device alone is not sufficient.

The executable is not code-signed. Windows SmartScreen may show a warning for
an unsigned experimental application. Verify that the ZIP came from the
Jupiter-VI GitHub Releases page before choosing to run it.

On first use, choose the folder containing a game installation you are legally
authorized to use. The launcher's folder checks only look for expected files;
they do not verify ownership or game compatibility. This project does not
provide a game, firmware, keys, account, or store service.

To report a problem, use the repository's
[GitHub Issues](https://github.com/haxtation/Jupiter-VI/issues) and include
the relevant steps and error text. The launcher can export a diagnostics ZIP;
review its sanitized preview for private information before attaching it. See
[diagnostics instructions](docs/DIAGNOSTICS.md).

## Build on Windows

Requirements: Windows x64, Visual Studio Build Tools with MSVC and the Windows
SDK, Rust 1.98.1 (pinned in `rust-toolchain.toml`), and the .NET 8 SDK with
Windows Desktop support.

```powershell
. .\scripts\dev-env.ps1
cargo build --release -p victory
dotnet build .\gui\JupiterVI.csproj -c Release
```

The helper puts Cargo output in `E:\JupiterVIData\cargo-target`; WPF output
and intermediates stay in this E: checkout. To create the portable ZIP, run
the exact command in [Build instructions](docs/BUILDING.md). Builds and
packaging do not verify title launch behavior.

## Documentation

- [Build instructions](docs/BUILDING.md)
- [First-run setup](docs/SETUP.md)
- [Compatibility status](docs/COMPATIBILITY.md)
- [Troubleshooting](docs/TROUBLESHOOTING.md)
- [Diagnostics export](docs/DIAGNOSTICS.md)
- [Launcher configuration](docs/CONFIGURATION.md)
- [Release process](docs/RELEASE.md)
- [Contributing](CONTRIBUTING.md)
- [Security reporting](SECURITY.md)
- [Asset policy](docs/asset-policy.md)

## Credits and license

This work retains the GPL-3.0-or-later license and the original project
attributions. It is based on Marvisak/VIctory and includes work from Neptune
(Traffic and imgone), fxceless, myokex, soldsawn, Belobug, ShakiraRED-dt,
ZSlayerHQ, JoshuuDev, skornuta, Trexies, zm0kie, and other contributors. See
[docs/NEPTUNE-README.txt](docs/NEPTUNE-README.txt) and
[docs/UPSTREAM-README.md](docs/UPSTREAM-README.md) for the inherited attribution
details. Dependencies and third-party components retain their own licenses.

See [LICENSE](LICENSE). Do not redistribute proprietary game files, firmware,
keys, or user data with this project.
