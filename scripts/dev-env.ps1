[CmdletBinding()]
param(
    [string] $DataRoot = ""
)

# Import this file into the current PowerShell session before building. All
# project-owned caches, temp files, and outputs are redirected to the drive
# containing the checkout. Set -DataRoot to another directory on that drive
# when needed; this script never falls back to the system drive.
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$workspaceDrive = [IO.Path]::GetPathRoot($repoRoot)
if ([string]::IsNullOrWhiteSpace($DataRoot)) {
    $DataRoot = Join-Path $workspaceDrive "JupiterVIData"
}
$DataRoot = [IO.Path]::GetFullPath($DataRoot)
if (-not $DataRoot.StartsWith($workspaceDrive, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Jupiter-VI development data must stay on checkout drive $workspaceDrive. Requested: $DataRoot"
}
if ([IO.Path]::GetPathRoot($DataRoot) -eq "C:\") {
    throw "Refusing to place Jupiter-VI development data on C:. Choose a data directory on $workspaceDrive."
}

$paths = @{
    JUPITERVI_DATA_ROOT = $DataRoot
    JUPITERVI_DATA_DIR = Join-Path $DataRoot "data"
    JUPITERVI_CONFIG_DIR = Join-Path $DataRoot "config"
    JUPITERVI_LOG_DIR = Join-Path $DataRoot "logs"
    CARGO_HOME = Join-Path $DataRoot "cargo"
    RUSTUP_HOME = Join-Path $DataRoot "rustup"
    CARGO_TARGET_DIR = Join-Path $DataRoot "cargo-target"
    NUGET_PACKAGES = Join-Path $DataRoot "nuget\packages"
    NUGET_HTTP_CACHE_PATH = Join-Path $DataRoot "nuget\http-cache"
    NUGET_PLUGINS_CACHE_PATH = Join-Path $DataRoot "nuget\plugins-cache"
    DOTNET_CLI_HOME = Join-Path $DataRoot "dotnet-home"
    DOTNET_CLI_TELEMETRY_OPTOUT = "1"
    DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"
    TEMP = Join-Path $DataRoot "temp"
    TMP = Join-Path $DataRoot "temp"
}

foreach ($entry in $paths.GetEnumerator()) {
    [Environment]::SetEnvironmentVariable($entry.Key, $entry.Value, "Process")
    New-Item -ItemType Directory -Path $entry.Value -Force | Out-Null
}
$rustBin = Join-Path $env:CARGO_HOME "bin"
if (-not (Test-Path (Join-Path $rustBin "rustup.exe"))) {
    $hostRustup = Join-Path $env:USERPROFILE ".cargo\bin\rustup.exe"
    if (Test-Path $hostRustup) {
        New-Item -ItemType Directory -Path $rustBin -Force | Out-Null
        Copy-Item -LiteralPath $hostRustup -Destination (Join-Path $rustBin "rustup.exe")
    }
}
if (Test-Path $rustBin) { $env:Path = "$rustBin;$env:Path" }

$checkoutRoot = [IO.Path]::GetPathRoot($repoRoot)
$dataRootDrive = [IO.Path]::GetPathRoot($DataRoot)
if ($checkoutRoot -ne $dataRootDrive) {
    throw "Storage setup failed: checkout is on $checkoutRoot but development data is on $dataRootDrive."
}

Write-Host "Jupiter-VI development storage configured for $DataRoot"
Write-Host "Cargo target: $env:CARGO_TARGET_DIR"
Write-Host "NuGet cache: $env:NUGET_PACKAGES"
Write-Host "Temporary files: $env:TEMP"
Write-Host "App data: $env:JUPITERVI_DATA_DIR"
Write-Host "App config: $env:JUPITERVI_CONFIG_DIR"
Write-Host "App logs: $env:JUPITERVI_LOG_DIR"
