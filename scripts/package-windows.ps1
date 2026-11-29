[CmdletBinding()]
param(
    [string] $OutputRoot = "artifacts",
    [string] $VCRuntimePath = ""
)

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
Push-Location $repoRoot
try {
    $rustExe = Join-Path $env:USERPROFILE ".cargo\bin\cargo.exe"
    if (-not (Test-Path $rustExe)) { $rustExe = "cargo" }
    $outputPath = if ([IO.Path]::IsPathRooted($OutputRoot)) { $OutputRoot } else { Join-Path $repoRoot $OutputRoot }
    $outputPath = [IO.Path]::GetFullPath($outputPath)
    $stage = Join-Path $outputPath "Jupiter-VI-Windows-x64"
    $zipPath = Join-Path $outputPath "Jupiter-VI-Windows-x64.zip"

    if ([string]::IsNullOrWhiteSpace($outputPath) -or $outputPath -eq [IO.Path]::GetPathRoot($outputPath)) {
        throw "Refusing to package into a filesystem root."
    }
    New-Item -ItemType Directory -Path $outputPath -Force | Out-Null
    if (Test-Path $stage) {
        $resolvedStage = (Resolve-Path $stage).Path
        if (-not $resolvedStage.StartsWith($outputPath + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Refusing to replace a staging directory outside the selected output directory."
        }
        Remove-Item -LiteralPath $resolvedStage -Recurse -Force
    }
    if (Test-Path $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
    New-Item -ItemType Directory -Path $stage -Force | Out-Null

    & $rustExe build --release --locked --target x86_64-pc-windows-msvc -p victory
    if ($LASTEXITCODE -ne 0) { throw "Rust emulator build failed with exit code $LASTEXITCODE." }

    dotnet publish .\gui\JupiterVI.csproj -c Release -r win-x64 --self-contained true -p:UseAppHost=true -o $stage
    if ($LASTEXITCODE -ne 0) { throw "WPF publish failed with exit code $LASTEXITCODE." }
    Get-ChildItem -LiteralPath $stage -Filter "*.pdb" -File -Recurse | Remove-Item -Force

    $corePath = Join-Path $repoRoot "target\x86_64-pc-windows-msvc\release\victory.exe"
    $launcherPath = Join-Path $stage "JupiterVI.exe"
    foreach ($required in @($corePath, $launcherPath, (Join-Path $repoRoot "LICENSE"), (Join-Path $repoRoot "README.md"))) {
        if (-not (Test-Path $required -PathType Leaf)) { throw "Required package input is missing: $required" }
    }

    function Get-PeMachine([string] $Path) {
        $stream = [IO.File]::OpenRead($Path)
        try {
            $reader = [IO.BinaryReader]::new($stream)
            try {
                $stream.Position = 0x3c
                $peOffset = $reader.ReadInt32()
                if ($peOffset -lt 0 -or $peOffset -gt ($stream.Length - 6)) { throw "Invalid PE header: $Path" }
                $stream.Position = $peOffset
                if ($reader.ReadUInt32() -ne 0x00004550) { throw "Invalid PE signature: $Path" }
                return $reader.ReadUInt16()
            }
            finally { $reader.Dispose() }
        }
        finally { $stream.Dispose() }
    }

    foreach ($binary in @($corePath, $launcherPath)) {
        if ((Get-PeMachine $binary) -ne 0x8664) { throw "Expected an x64 PE executable: $binary" }
    }

    if ([string]::IsNullOrWhiteSpace($VCRuntimePath)) {
        $vswhere = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio\Installer\vswhere.exe"
        if (-not (Test-Path $vswhere -PathType Leaf)) { throw "vswhere.exe was not found; install Visual Studio Build Tools with the MSVC x64 toolchain or pass -VCRuntimePath with the approved x64 vcruntime140.dll." }
        $vsInstall = (& $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath | Select-Object -First 1)
        if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($vsInstall)) { throw "A Visual Studio installation with the MSVC x64 toolchain was not found." }
        $redistRoot = Join-Path $vsInstall "VC\Redist\MSVC"
        $crtVersions = Get-ChildItem -LiteralPath $redistRoot -Directory -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -match '^\d+\.\d+\.\d+$' } |
            Sort-Object { [version]$_.Name } -Descending
        foreach ($crtVersion in $crtVersions) {
            $runtimeCandidates = @(Get-ChildItem -LiteralPath $crtVersion.FullName -Filter "vcruntime140.dll" -File -Recurse -ErrorAction SilentlyContinue |
                Where-Object { $_.FullName -match '[\\/]x64[\\/]' })
            $preferredRuntime = $runtimeCandidates | Where-Object { $_.FullName -match '[\\/]x64[\\/]Microsoft\.VC143\.CRT[\\/]vcruntime140\.dll$' } | Select-Object -First 1
            $runtime = if ($preferredRuntime) { $preferredRuntime } else { $runtimeCandidates | Select-Object -First 1 }
            if ($runtime) {
                $VCRuntimePath = $runtime.FullName
                break
            }
        }
        if ([string]::IsNullOrWhiteSpace($VCRuntimePath)) {
            throw "An x64 vcruntime140.dll was not found in the MSVC redistributables under $redistRoot; pass -VCRuntimePath with an approved x64 redistributable DLL."
        }
    }
    $VCRuntimePath = (Resolve-Path -LiteralPath $VCRuntimePath -ErrorAction Stop).Path
    if (-not (Test-Path $VCRuntimePath -PathType Leaf)) { throw "Required app-local VC runtime is missing: $VCRuntimePath" }

    Copy-Item -LiteralPath $corePath -Destination (Join-Path $stage "victory.exe")
    if ((Get-PeMachine $VCRuntimePath) -ne 0x8664) { throw "The supplied app-local VC runtime is not x64: $VCRuntimePath" }
    Copy-Item -LiteralPath $VCRuntimePath -Destination (Join-Path $stage "vcruntime140.dll")
    $agilityPath = Join-Path $repoRoot "target\x86_64-pc-windows-msvc\release\D3D12"
    if (Test-Path $agilityPath -PathType Container) {
        Copy-Item -LiteralPath $agilityPath -Destination $stage -Recurse
    }
    $hasAgilityRuntime = Test-Path (Join-Path $agilityPath "D3D12Core.dll") -PathType Leaf
    $readmeTxt = @(
        "Jupiter-VI for Windows x64 - portable experimental build",
        "",
        "START: Extract the entire ZIP, then run JupiterVI.exe from this folder.",
        "Keep victory.exe, vcruntime140.dll, and all runtime files beside it.",
        "Do not move or run JupiterVI.exe by itself.",
        "",
        "On first use, choose a game folder you are legally authorized to use.",
        "Folder checks only inspect expected files; they do not prove compatibility.",
        "GTA VI compatibility is experimental and has NOT been verified to launch successfully.",
        "A Direct3D 12 GPU with the required host shader features is needed. If no D3D12 Agility runtime is included, an OS/driver combination with the required features is needed (typically current Windows 11).",
        "No game files, firmware, keys, or account/store services are included.",
        "",
        "This unsigned experimental application may trigger a Windows SmartScreen warning.",
        "Get packages only from https://github.com/haxtation/Jupiter-VI/releases/latest",
        "",
        "To report an error, use https://github.com/haxtation/Jupiter-VI/issues.",
        "In the launcher, export diagnostics and review the preview before sharing it.",
        "Settings and caches are stored in your local AppData folders.",
        "See README.md, LICENSE, and docs for full instructions and notices."
    ) -join [Environment]::NewLine
    Set-Content -LiteralPath (Join-Path $stage "README.txt") -Value $readmeTxt -Encoding utf8

    Copy-Item -LiteralPath (Join-Path $repoRoot "LICENSE") -Destination $stage
    Copy-Item -LiteralPath (Join-Path $repoRoot "README.md") -Destination $stage
    Copy-Item -LiteralPath (Join-Path $repoRoot "CONTRIBUTING.md") -Destination $stage
    Copy-Item -LiteralPath (Join-Path $repoRoot "SECURITY.md") -Destination $stage
    $packageDocs = Join-Path $stage "docs"
    New-Item -ItemType Directory -Path $packageDocs -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $repoRoot "docs\BUILDING.md") -Destination $packageDocs
    Copy-Item -LiteralPath (Join-Path $repoRoot "docs\COMPATIBILITY.md") -Destination $packageDocs
    Copy-Item -LiteralPath (Join-Path $repoRoot "docs\DIAGNOSTICS.md") -Destination $packageDocs
    Copy-Item -LiteralPath (Join-Path $repoRoot "docs\CONFIGURATION.md") -Destination $packageDocs
    Copy-Item -LiteralPath (Join-Path $repoRoot "docs\SETUP.md") -Destination $packageDocs
    Copy-Item -LiteralPath (Join-Path $repoRoot "docs\TROUBLESHOOTING.md") -Destination $packageDocs
    Copy-Item -LiteralPath (Join-Path $repoRoot "docs\RELEASE.md") -Destination $packageDocs
    Copy-Item -LiteralPath (Join-Path $repoRoot "docs\NEPTUNE-README.txt") -Destination $packageDocs
    Copy-Item -LiteralPath (Join-Path $repoRoot "docs\UPSTREAM-README.md") -Destination $packageDocs
    Copy-Item -LiteralPath (Join-Path $repoRoot "docs\asset-policy.md") -Destination $packageDocs
    $commit = (& git rev-parse --short HEAD).Trim()
    $gitStatus = (& git status --porcelain | Out-String).Trim()
    $workingTreeState = if ([string]::IsNullOrWhiteSpace($gitStatus)) { "clean" } else { "dirty; includes uncommitted source changes" }
    $dotnetSdkVersion = (& dotnet --version).Trim()
    $manifest = @(
        "Jupiter-VI Windows x64 portable package",
        "Project version: 0.1.0",
        "Source revision: $commit",
        "Working tree: $workingTreeState",
        "Architecture: x86_64-pc-windows-msvc / win-x64 (verified from PE headers)",
        "Runtime: .NET SDK $dotnetSdkVersion; self-contained .NET 8 WPF publish; app-local vcruntime140.dll",
        "VC runtime SHA-256: $((Get-FileHash -LiteralPath $VCRuntimePath -Algorithm SHA256).Hash.ToLowerInvariant())",
        "D3D12 Agility runtime: $(if ($hasAgilityRuntime) { 'app-local D3D12 folder included' } else { 'not present in build output; host OS/driver must provide the required shader features' })",
        "Required OS components: Windows x64; D3D12 support alone does not guarantee Shader Model 6.6 or other required features",
        "No game files, firmware, keys, or user data are included.",
        "A successful package build does not establish GTA VI compatibility."
    ) -join [Environment]::NewLine
    Set-Content -LiteralPath (Join-Path $stage "PACKAGE-INFO.txt") -Value $manifest -Encoding utf8

    Compress-Archive -Path (Join-Path $stage "*") -DestinationPath $zipPath -CompressionLevel Optimal
    $extractCheck = Join-Path $outputPath (".package-check-" + [Guid]::NewGuid().ToString("N"))
    try {
        New-Item -ItemType Directory -Path $extractCheck | Out-Null
        Expand-Archive -LiteralPath $zipPath -DestinationPath $extractCheck
        foreach ($name in @("JupiterVI.exe", "victory.exe", "vcruntime140.dll", "README.txt", "LICENSE")) {
            if (-not (Test-Path (Join-Path $extractCheck $name) -PathType Leaf)) {
                throw "Clean-extraction package check failed; required root file is missing: $name"
            }
        }
        if (Get-ChildItem -LiteralPath $extractCheck -Filter "*.pdb" -File -Recurse) {
            throw "Clean-extraction package check found an unexpected debug-symbol file."
        }
        if ((Get-PeMachine (Join-Path $extractCheck "JupiterVI.exe")) -ne 0x8664 -or
            (Get-PeMachine (Join-Path $extractCheck "victory.exe")) -ne 0x8664) {
            throw "Clean-extraction package check found a non-x64 executable."
        }
        Write-Host "Clean extraction check passed: required x64 launcher/core/runtime files are present."
    }
    finally {
        if (Test-Path $extractCheck) { Remove-Item -LiteralPath $extractCheck -Recurse -Force }
    }
    $hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath "$zipPath.sha256" -Value "$hash  $(Split-Path $zipPath -Leaf)" -Encoding ascii
    Write-Host "Package: $zipPath"
    Write-Host "SHA-256: $hash"
}
finally {
    Pop-Location
}
