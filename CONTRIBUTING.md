# Contributing

Thanks for helping improve Jupiter-VI. The project is experimental, and a
successful build, folder check, PE map, or import bind is not evidence that a
commercial game launches or renders.

## Before opening an issue or pull request

- Read [Building](docs/BUILDING.md), [Compatibility](docs/COMPATIBILITY.md),
  and the [asset policy](docs/asset-policy.md).
- Keep changes small and explain which observed behavior they address.
- Do not include game files, firmware, keys, copyrighted assets, user saves,
  personal configuration, credentials, or unredacted local diagnostic paths.
- Use the launcher's diagnostics preview when logs are relevant. Review the
  archive yourself before sharing it.
- Do not claim compatibility without a reproducible test on documented
  hardware and a legally obtained title installation.

## Development checks

On Windows x64 with the pinned Rust toolchain, Visual Studio C++ Build Tools,
the Windows SDK, and .NET 8:

```powershell
cargo fmt --all -- --check
cargo clippy --workspace --all-targets --locked -- -D warnings
cargo clippy --workspace --all-targets --all-features --locked -- -D warnings
cargo test --workspace --locked
dotnet build .\gui\NeptuneVI.csproj -c Release
cargo xtask policy
```

Some GPU-backed tests require capabilities that are unavailable on every host.
Report the exact failing test, GPU/driver, OS, and whether the failure is
hardware-specific. Do not skip or weaken a test to make unsupported hardware
appear compatible.

## Style

- Run `cargo fmt`; keep Clippy warning-free.
- Keep C# nullable analysis enabled and preserve WPF naming patterns in the
  existing frontend.
- Add comments for correctness or safety constraints, not restatements of the
  code.
- Update documentation when controls, settings, compatibility, or build steps
  change.
- Keep generated output under ignored build/artifact folders.

## Pull requests

Describe the behavior change, evidence, checks run, limitations, and any
settings or files users need to preserve. Make sure the PR does not include
generated binaries, local paths, credentials, or proprietary data.
