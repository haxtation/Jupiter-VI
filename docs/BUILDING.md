# Building the Windows frontend and emulator

## Requirements

- Windows x64
- Visual Studio Build Tools with MSVC and the Windows SDK
- Rust toolchain selected by `rust-toolchain.toml`
- .NET 8 SDK with Windows Desktop targeting support

The project already includes a GPL-3.0 license and original project credits
in `LICENSE`, `README.md`, and `docs/NEPTUNE-README.txt`. Preserve those when
redistributing modified builds. Do not package game files, console firmware,
keys, or other proprietary assets.

## Build

From the project root:

```powershell
cargo build --release -p victory
dotnet build .\gui\NeptuneVI.csproj -c Release
```

The Rust executable is written to `target\release\victory.exe`. The WPF
build is written under `gui\bin\Release\net8.0-windows\`.

## Build a portable Windows package

Run this from the repository root on Windows:

```powershell
.\scripts\package-windows.ps1
```

The script builds Victory and publishes the framework-dependent WPF launcher
into `artifacts\jupiter-vi-win-x64\launcher\`, places `victory.exe` beside
the launcher, and creates a ZIP plus SHA-256 sidecar under `artifacts\`.
The target PC needs the .NET 8 Windows Desktop Runtime and Microsoft Visual C++
2015-2022 Redistributable. This portable package process is build-verified; it
has not been verified on a clean PC and does not establish game compatibility.
The GitHub CI workflow also uploads this package as a workflow artifact for
pull requests and pushes to `main`; it does not publish a tagged GitHub Release.

See [Release process](RELEASE.md) for validation and publishing steps.
The GUI also reports cache size and supports guarded cleanup of the generated
Victory cache; it does not provide cache-integrity verification.

## Verify changes

Use the existing Rust tests for the components changed. GUI compilation
checks XAML and C# build correctness, but does not test launch behavior.
Never report a game launch based only on a successful build, directory
validation, PE mapping, or import binding.
