[CmdletBinding()]
param(
    [string] $OutputRoot = "",
    [string] $VCRuntimePath = ""
)

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$projectFile = Join-Path $repoRoot "gui\JupiterVI.csproj"
$versionMatch = [regex]::Match((Get-Content -LiteralPath $projectFile -Raw), '<Version>([^<]+)</Version>')
if (-not $versionMatch.Success) { throw "Could not read the launcher version from $projectFile." }
$projectVersion = $versionMatch.Groups[1].Value
Push-Location $repoRoot
try {
    if ([string]::IsNullOrWhiteSpace($OutputRoot)) {
        $OutputRoot = if ($env:JUPITERVI_DATA_ROOT) { Join-Path $env:JUPITERVI_DATA_ROOT "releases" } else { "artifacts" }
    }
    $rustExe = if ($env:CARGO_HOME) { Join-Path $env:CARGO_HOME "bin\cargo.exe" } else { "cargo" }
    if (-not (Test-Path $rustExe -PathType Leaf)) {
        $cargoCommand = Get-Command cargo.exe -ErrorAction SilentlyContinue
        if ($cargoCommand) { $rustExe = $cargoCommand.Source } else { throw "cargo.exe was not found. Import scripts/dev-env.ps1 or install the pinned Rust toolchain." }
    }
    $outputPath = if ([IO.Path]::IsPathRooted($OutputRoot)) { $OutputRoot } else { Join-Path $repoRoot $OutputRoot }
    $outputPath = [IO.Path]::GetFullPath($outputPath)
    $stage = Join-Path $outputPath "Jupiter-VI-Windows-x64"
    $zipPath = Join-Path $outputPath "Jupiter-VI-Windows-x64.zip"

    if ([string]::IsNullOrWhiteSpace($outputPath) -or $outputPath -eq [IO.Path]::GetPathRoot($outputPath)) {
        throw "Refusing to package into a filesystem root."
    }
    if ($env:JUPITERVI_DATA_ROOT) {
        $devRoot = [IO.Path]::GetFullPath($env:JUPITERVI_DATA_ROOT).TrimEnd('\') + '\'
        if (-not $outputPath.StartsWith($devRoot, [StringComparison]::OrdinalIgnoreCase)) {
            throw "With development storage configured, package outputs must be below $devRoot. Requested: $outputPath"
        }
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

    dotnet publish .\gui\JupiterVI.csproj -c Release -r win-x64 --self-contained true -p:UseAppHost=true -p:SatelliteResourceLanguages=en-US -o $stage
    if ($LASTEXITCODE -ne 0) { throw "WPF publish failed with exit code $LASTEXITCODE." }
    Get-ChildItem -LiteralPath $stage -Filter "*.pdb" -File -Recurse | Remove-Item -Force

    $targetRoot = if ($env:CARGO_TARGET_DIR) { $env:CARGO_TARGET_DIR } else { Join-Path $repoRoot "target" }
    $corePath = Join-Path $targetRoot "x86_64-pc-windows-msvc\release\victory.exe"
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
    $agilityPath = Join-Path $targetRoot "x86_64-pc-windows-msvc\release\D3D12"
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
        "In Settings you can choose where configuration, logs, and emulator caches are stored.",
        "See JUPITER-VI-LICENSE.txt and THIRD-PARTY-NOTICES.txt for license and attribution information."
    ) -join [Environment]::NewLine
    Set-Content -LiteralPath (Join-Path $stage "README.txt") -Value $readmeTxt -Encoding utf8

    Copy-Item -LiteralPath (Join-Path $repoRoot "LICENSE") -Destination (Join-Path $stage "JUPITER-VI-LICENSE.txt")
    $notices = @(
        "Jupiter-VI third-party notices",
        "",
        "Jupiter-VI is distributed under GPL-3.0-or-later; see JUPITER-VI-LICENSE.txt.",
        "The emulator core is VIctory, an independent open-source project based on Marvisak/VIctory, myokex/victory-amd, fxceless/victory-fork, and work from soldsawn, Belobug, reddxd-byte/ShakiraRED-dt, ZSlayerHQ, JoshuuDev, zm0kie, skornuta, Trexies, and other contributors.",
        "The Jupiter-VI frontend retains upstream Neptune attribution (Traffic and imgone). These references identify project lineage; no Neptune launcher or Neptune-named runtime assembly is included.",
        "",
        "VIctory: https://github.com/Marvisak/VIctory",
        "victory-amd: https://github.com/myokex/victory-amd",
        "victory-fork: https://github.com/fxceless/victory-fork",
        "Neptune: https://github.com/Traffic-Dev/Neptune",
        "The bundled .NET 8 runtime is distributed under Microsoft's MIT-licensed .NET terms. vcruntime140.dll is distributed as an app-local Microsoft Visual C++ runtime component under the applicable Microsoft redist terms.",
        "https://dotnet.microsoft.com/en-us/dotnet-terms",
        "https://learn.microsoft.com/en-us/visualstudio/releases/2022/redistribution",
        "Additional detailed upstream attributions and third-party license information are maintained in the source repository at https://github.com/haxtation/Jupiter-VI .",
        "",
        "This package does not include game content, firmware, keys, or proprietary assets."
    ) -join [Environment]::NewLine
    Set-Content -LiteralPath (Join-Path $stage "THIRD-PARTY-NOTICES.txt") -Value $notices -Encoding utf8
    $fileList = @(Get-ChildItem -LiteralPath $stage -File -Recurse | Sort-Object FullName)
    $commit = (& git rev-parse --short HEAD).Trim()
    $gitStatus = (& git status --porcelain | Out-String).Trim()
    $workingTreeState = if ([string]::IsNullOrWhiteSpace($gitStatus)) { "clean" } else { "dirty; includes source changes" }
    $packageManifest = @(
        "Jupiter-VI Windows x64 portable package",
        "Project version: $projectVersion",
        "Source revision: $commit",
        "Working tree: $workingTreeState",
        "Architecture: x86_64-pc-windows-msvc / win-x64 (verified from PE headers)",
        "Runtime: self-contained .NET 8 WPF publish; app-local vcruntime140.dll",
        "VC runtime SHA-256: $((Get-FileHash -LiteralPath $VCRuntimePath -Algorithm SHA256).Hash.ToLowerInvariant())",
        "D3D12 Agility runtime: $(if ($hasAgilityRuntime) { 'app-local D3D12 folder included' } else { 'not present; host OS/driver must provide required shader features' })",
        "GTA VI compatibility is experimental and has not been verified to launch successfully.",
        "",
        "Distributed files (path, size, purpose):",
        "PACKAGE-MANIFEST.txt`tgenerated package inventory (this file; size varies with inventory)"
    ) + @(
        foreach ($item in $fileList) {
            $relative = [IO.Path]::GetRelativePath($stage, $item.FullName).Replace('\', '/')
            $purpose = if ($item.Name -eq 'JupiterVI.exe') { 'user-facing Windows launcher' }
                elseif ($item.Name -eq 'victory.exe') { 'required emulator core' }
                elseif ($item.Name -eq 'README.txt') { 'portable launch instructions and compatibility caveats' }
                elseif ($item.Name -eq 'JUPITER-VI-LICENSE.txt') { 'Jupiter-VI GPL project license' }
                elseif ($item.Name -eq 'LICENSE.txt') { '.NET runtime license notice (when included by its publish)' }
                elseif ($item.Name -eq 'THIRD-PARTY-NOTICES.txt') { 'upstream and runtime attributions / license links' }
                elseif ($item.Name -eq 'PACKAGE-MANIFEST.txt') { 'generated inventory (self)' }
                elseif ($item.Name -eq 'JupiterVI.dll') { 'managed Jupiter-VI launcher assembly loaded by JupiterVI.exe' }
                elseif ($item.Name -like 'JupiterVI.deps.json') { 'launcher dependency graph required by the .NET host' }
                elseif ($item.Name -like 'JupiterVI.runtimeconfig.json') { 'launcher runtime configuration required by the .NET host' }
                elseif ($item.Extension -eq '.dll') { 'required managed or native runtime dependency' }
                elseif ($item.Extension -eq '.json') { 'required .NET runtime dependency metadata' }
                elseif ($item.Extension -eq '.dat') { 'required .NET runtime metadata' }
                else { 'required .NET runtime or launcher support file' }
            "$relative`t$($item.Length) bytes`t$purpose"
        }
    ) + @("", "JupiterVI.exe is the only user-facing launcher. No game files or user data are included.")
    Set-Content -LiteralPath (Join-Path $stage "PACKAGE-MANIFEST.txt") -Value ($packageManifest -join [Environment]::NewLine) -Encoding utf8

    $obsolete = @(Get-ChildItem -LiteralPath $stage -File -Recurse | Where-Object { $_.Name -match '(?i)^NeptuneVI|NeptuneVI' })
    if ($obsolete.Count -gt 0) { throw "Obsolete Neptune product files found in stage: $($obsolete.FullName -join ', ')" }
    if (Get-ChildItem -LiteralPath $stage -Filter "*.pdb" -File -Recurse) { throw "Debug symbols unexpectedly remain in package stage." }
    $legacyReferences = [System.Collections.Generic.List[string]]::new()
    foreach ($item in (Get-ChildItem -LiteralPath $stage -File -Recurse)) {
        $bytes = [IO.File]::ReadAllBytes($item.FullName)
        $utf8 = [Text.Encoding]::UTF8.GetString($bytes)
        $utf16 = [Text.Encoding]::Unicode.GetString($bytes)
        $content = $utf8 + $utf16
        if ($content -match '(?i)NeptuneVI\.(exe|dll|deps\.json|runtimeconfig\.json)') {
            throw "Legacy Neptune launcher/runtime file reference found in $($item.FullName)."
        }
        if ($content -match '(?i)Neptune') {
            $legacyReferences.Add([IO.Path]::GetRelativePath($stage, $item.FullName))
        }
    }
    if ($legacyReferences.Count -gt 0) {
        Write-Host "Retained Neptune name references (attribution or legacy settings migration only): $($legacyReferences -join ', ')"
    }

    Compress-Archive -Path (Join-Path $stage "*") -DestinationPath $zipPath -CompressionLevel Optimal
    $extractRoot = if (-not [string]::IsNullOrWhiteSpace($env:TEMP)) { $env:TEMP } else { [IO.Path]::GetTempPath() }
    $extractCheck = Join-Path $extractRoot (".package-check-" + [Guid]::NewGuid().ToString("N"))
    try {
        New-Item -ItemType Directory -Path $extractCheck | Out-Null
        Expand-Archive -LiteralPath $zipPath -DestinationPath $extractCheck
        foreach ($name in @("JupiterVI.exe", "victory.exe", "vcruntime140.dll", "README.txt", "JUPITER-VI-LICENSE.txt", "THIRD-PARTY-NOTICES.txt", "PACKAGE-MANIFEST.txt")) {
            if (-not (Test-Path (Join-Path $extractCheck $name) -PathType Leaf)) {
                throw "Clean-extraction package check failed; required root file is missing: $name"
            }
        }
        if (Get-ChildItem -LiteralPath $extractCheck -Filter "*.pdb" -File -Recurse) {
            throw "Clean-extraction package check found an unexpected debug-symbol file."
        }
        if (Get-ChildItem -LiteralPath $extractCheck -File -Recurse | Where-Object { $_.Name -match '(?i)^NeptuneVI' }) {
            throw "Clean-extraction check found an obsolete Neptune product file."
        }
        $launchers = @(Get-ChildItem -LiteralPath $extractCheck -Filter "JupiterVI.exe" -File -Recurse)
        if ($launchers.Count -ne 1) { throw "Package must contain exactly one JupiterVI.exe launcher; found $($launchers.Count)." }
        if ((Get-PeMachine (Join-Path $extractCheck "JupiterVI.exe")) -ne 0x8664 -or
            (Get-PeMachine (Join-Path $extractCheck "victory.exe")) -ne 0x8664) {
            throw "Clean-extraction package check found a non-x64 executable."
        }
        $app = Start-Process -FilePath (Join-Path $extractCheck "JupiterVI.exe") -WorkingDirectory $extractCheck -PassThru
        try {
            Start-Sleep -Seconds 5
            $app.Refresh()
            if ($app.HasExited) { throw "Launcher exited during extracted-package smoke test with code $($app.ExitCode)." }
            if ($app.MainWindowHandle -eq 0) { throw "Launcher process survived, but did not expose its main WPF window." }
            Write-Host "Extracted-package GUI smoke test passed: JupiterVI.exe stayed open and created a window."
        }
        finally {
            if (-not $app.HasExited) { Stop-Process -Id $app.Id -Force -ErrorAction SilentlyContinue }
            Wait-Process -Id $app.Id -Timeout 10 -ErrorAction SilentlyContinue
        }
        Write-Host "Clean extraction check passed: one Jupiter launcher, x64 core/runtime present, no Neptune product files or PDBs."
    }
    finally {
        for ($attempt = 0; $attempt -lt 5 -and (Test-Path $extractCheck); $attempt++) {
            Remove-Item -LiteralPath $extractCheck -Recurse -Force -ErrorAction SilentlyContinue
            if (Test-Path $extractCheck) { Start-Sleep -Milliseconds 500 }
        }
        if (Test-Path $extractCheck) { throw "Could not remove extracted package smoke-test directory: $extractCheck" }
    }
    $hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath "$zipPath.sha256" -Value "$hash  $(Split-Path $zipPath -Leaf)" -Encoding ascii
    Write-Host "Package: $zipPath"
    Write-Host "SHA-256: $hash"
}
finally {
    Pop-Location
}
