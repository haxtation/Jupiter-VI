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
build is written under `gui\bin\Release\net8.0-windows\`. The current
project does not yet provide a self-contained Jupiter-VI installer or a
verified public release bundle.

## Verify changes

Use the existing Rust tests for the components changed. GUI compilation
checks XAML and C# build correctness, but does not test launch behavior.
Never report a game launch based only on a successful build, directory
validation, PE mapping, or import binding.
