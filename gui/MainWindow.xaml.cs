using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml.Linq;
using Microsoft.Win32;

namespace JupiterVI
{
    public partial class MainWindow : Window
    {
        private const string ConfigFileName = "jupiter_gui_config.json";
        private const int CurrentConfigVersion = 1;
        private static readonly Regex AbsolutePathLine = new(@"(?i)(?:\b[A-Z]:\\|\\\\)[^\r\n]+", RegexOptions.Compiled);
        private static readonly Regex UserFolderName = new(@"(?i)(\\Users\\)[^\\/\s]+", RegexOptions.Compiled);
        private static readonly Regex BearerCredential = new(@"(?i)(Authorization\s*:\s*Bearer\s+)\S+", RegexOptions.Compiled);
        private string? _victoryExePath;
        private string? _victoryVersion;
        private string? _gameDirPath;
        private string? _resolvedGameExeName;
        private string? _fsrDllPath;
        private string _dataDirectory = GetDefaultDataDirectory();
        private bool _isGameValid;
        private bool _isBusy;
        private bool _isLoaded;
        private bool _configReadOnly;
        private Process? _activeProcess;
        private HardwareInfo? _hw;
        private IReadOnlyList<GpuAdapterInfo> _gpuAdapters = Array.Empty<GpuAdapterInfo>();
        private ulong? _selectedGpuLuid;
        private bool _updatingGpuPicker;
        private bool _setupWizardActive;
        private string _fsrRuntimeStatus = "Not attempted";

        // Core title archives expected by the GTA VI Xbox Series dump;
        // MicrosoftGame.Config & title DLLs are also checked dynamically.
        private static readonly string[] CoreArchives = new[]
        {
            "shaders.rpf",
            "data.rpf",
            "levels.rpf",
            "textures.rpf",
            "common.rpf"
        };

        private static readonly string[] KnownTitleDlls = new[]
        {
            "XboxBvhBuilder.dll",
            "amd_fidelityfx_loader_xbox.dll",
            "libHttpClient.GDK.dll",
            "Bink2Scarlett.dll"
        };

        public MainWindow()
        {
            InitializeComponent();
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            bool hasCurrentConfig = File.Exists(GetConfigPath());
            bool migrateLegacyConfig = !hasCurrentConfig && File.Exists(GetLegacyConfigPath());
            bool firstRun = !hasCurrentConfig && !migrateLegacyConfig;
            Log("Jupiter-VI launcher starting...");
            LoadConfig();
            LoadSystemInfo();
            await FindVictoryExeAsync();
            UpdateStorageInfo();
            UpdateSetupInfo();
            await RefreshCacheSizeAsync();
            _isLoaded = true;
            if (migrateLegacyConfig)
            {
                SaveConfig();
                Log("Previous settings were copied into Jupiter-VI's settings folder. The original Neptune-named configuration remains untouched.");
            }
            Log("Initialization complete.");
            if (firstRun)
                RunSetupWizard(isFirstRun: true);
        }

        private void BtnSetupWizard_Click(object sender, RoutedEventArgs e) => RunSetupWizard(isFirstRun: false);

        private void BtnSelectDataDirectory_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFolderDialog { Title = "Choose the folder for Jupiter-VI data, logs, and caches", Multiselect = false };
            if (Directory.Exists(_dataDirectory)) dialog.InitialDirectory = _dataDirectory;
            if (dialog.ShowDialog(this) != true || string.IsNullOrWhiteSpace(dialog.FolderName)) return;
            try
            {
                string selected = Path.GetFullPath(dialog.FolderName);
                Directory.CreateDirectory(selected);
                _dataDirectory = selected;
                SaveConfig();
                WriteVictoryToml(silent: true);
                UpdateStorageInfo();
                UpdateSetupInfo();
                _ = RefreshCacheSizeAsync();
                Log($"Data, log, and cache location changed to {selected}. Existing data was not moved.");
            }
            catch (Exception ex)
            {
                ShowError("Storage location could not be changed", ex.Message);
            }
        }

        private void UpdateStorageInfo()
        {
            if (txtStorageRoot == null) return;
            txtStorageRoot.Text = _dataDirectory;
            try
            {
                string root = Path.GetPathRoot(_dataDirectory) ?? _dataDirectory;
                var drive = new DriveInfo(root);
                txtStorageFree.Text = drive.IsReady ? $"{drive.AvailableFreeSpace / (1024d * 1024 * 1024):F1} GB free on {drive.Name}" : "Drive unavailable";
            }
            catch (Exception ex) { txtStorageFree.Text = $"Free space unavailable ({ex.Message})"; }
        }

        private void RunSetupWizard(bool isFirstRun)
        {
            string? previousFolder = _gameDirPath;
            ulong? previousGpu = _selectedGpuLuid;
            bool previousSeriesS = rbSeriesS.IsChecked == true;
            bool previousWarm = chkWarm.IsChecked == true;
            _setupWizardActive = true;
            var wizard = new SetupWizardWindow(
                _hw ?? HardwareProbe.Collect(),
                () => _gameDirPath,
                SetGameDirectory,
                () => _isGameValid,
                () => validationPanel.Visibility == Visibility.Visible ? txtValidationStatus.Text : "No directory is selected.",
                _gpuAdapters,
                _selectedGpuLuid,
                SelectGpuFromWizard,
                previousSeriesS,
                SelectProfileFromWizard,
                previousWarm,
                SelectWarmCacheFromWizard)
            {
                Owner = this
            };

            if (wizard.ShowDialog() == true)
            {
                _setupWizardActive = false;
                SaveConfig();
                Log("Setup wizard completed. Folder validation is not a compatibility result.");
                return;
            }

            _setupWizardActive = false;
            if (!isFirstRun)
                SetGameDirectory(previousFolder ?? string.Empty);
            if (previousGpu.HasValue)
            {
                _selectedGpuLuid = previousGpu;
                LoadSystemInfo();
            }
            rbSeriesX.IsChecked = !previousSeriesS;
            rbSeriesS.IsChecked = previousSeriesS;
            chkWarm.IsChecked = previousWarm;
        }

        private void SelectGpuFromWizard(ulong luid)
        {
            _selectedGpuLuid = luid;
            LoadSystemInfo();
            RefreshActionButtons();
        }

        private void SelectProfileFromWizard(bool seriesS)
        {
            rbSeriesX.IsChecked = !seriesS;
            rbSeriesS.IsChecked = seriesS;
        }

        private void SelectWarmCacheFromWizard(bool enabled) => chkWarm.IsChecked = enabled;

        // ── System Information ──────────────────────────────────────────

        private void LoadSystemInfo()
        {
            _updatingGpuPicker = true;
            _gpuAdapters = HardwareProbe.EnumerateAdapters();
            if (!_selectedGpuLuid.HasValue)
            {
                GpuAdapterInfo? recommended = _gpuAdapters.FirstOrDefault(gpu => gpu.IsDedicated && !gpu.IsSoftware)
                    ?? _gpuAdapters.FirstOrDefault(gpu => !gpu.IsSoftware);
                if (recommended != null) _selectedGpuLuid = recommended.Luid;
            }
            if (cmbGpu != null)
            {
                cmbGpu.ItemsSource = _gpuAdapters;
                cmbGpu.DisplayMemberPath = nameof(GpuAdapterInfo.DisplayName);
                cmbGpu.SelectedValuePath = nameof(GpuAdapterInfo.Luid);
                cmbGpu.SelectedValue = _selectedGpuLuid;
            }
            _hw = HardwareProbe.Collect(_selectedGpuLuid);
            _updatingGpuPicker = false;

            double vramMb = _hw.DedicatedVramBytes / (1024.0 * 1024.0);
            double sharedGb = _hw.SharedSystemBytes / (1024.0 * 1024.0 * 1024.0);
            string driver = _hw.DriverVersion == 0
                ? "driver version unavailable"
                : $"driver {_hw.DriverVersionDisplay}";
            txtCPU.Text = $"{_hw.CpuName} · {_hw.CpuVendor} ({_hw.CpuArchitecture}, {_hw.LogicalCores} logical processors)";
            txtGPU.Text = $"{_hw.GpuName} · vendor 0x{_hw.GpuVendorId:X4} · {driver} · {vramMb:F0} MB dedicated / {sharedGb:F1} GB shared · {(_hw.HasDedicatedGpu ? "non-UMA" : "not confirmed dedicated")}";
            txtGPU.ToolTip = _hw.HasDedicatedGpu
                ? $"The launcher selected this non-UMA adapter (LUID {_hw.GpuAdapterLuid:X16}) using D3D12_FEATURE_ARCHITECTURE1. The core receives the same adapter LUID and verifies it before creating the emulator device."
                : "No adapter passed the D3D12 non-UMA architecture check. The launcher remains available for diagnostics, but the emulator core will refuse to run on an integrated, software, or unknown adapter.";
            txtRAM.ToolTip = "Available system RAM is a point-in-time reading. Shared GPU memory is part of system memory, not dedicated VRAM. The project has no verified minimum RAM/VRAM requirement for a game.";

            if (_hw.D3D12Available)
            {
                string smStr = _hw.HighestShaderModel > 0
                    ? $"SM {_hw.HighestShaderModel >> 4}.{_hw.HighestShaderModel & 0xF}"
                    : "SM unknown";
                string waveStr = _hw.WaveLaneMax > 0
                    ? $"Wave {_hw.WaveLaneMin}..{_hw.WaveLaneMax}"
                    : "Wave unknown";
                string meshStr = _hw.MeshShaderTier > 0 ? "Mesh OK" : "No Mesh Shaders";
                txtD3D12Caps.Text = $"D3D12 FL 12_0 · {smStr} · {waveStr} · {meshStr}";
            }
            else
            {
                txtD3D12Caps.Text = string.IsNullOrEmpty(_hw.D3D12Error) ? "Unavailable" : _hw.D3D12Error;
            }

            double totalGb = _hw.TotalRamBytes / (1024.0 * 1024.0 * 1024.0);
            double availGb = _hw.AvailableRamBytes / (1024.0 * 1024.0 * 1024.0);
            txtRAM.Text = $"{availGb:F1} GB free / {totalGb:F1} GB total";
            txtOS.Text = _hw.OsDisplay;

            // These presets tune host-side pools only. Auto also considers a
            // low current free-RAM snapshot; it is not a minimum game requirement.
            cmbRamProfile.SelectedIndex = HardwareCompatibility.SelectMemoryProfile(
                _hw.TotalRamBytes, _hw.AvailableRamBytes);

            var notes = new List<string>();
            if (_hw.IsIntelCpu)
            {
                notes.Add("Intel CPU detected: the core emulates selected Zen-2 instructions (CLZERO, MONITORX/MWAITX, INSERTQ) via its vectored handler.");
            }
            var compatibility = HardwareCompatibility.Assess(_hw);
            txtReadinessSummary.Text = $"Host graphics assessment: {compatibility.Summary}. This is not a game-compatibility result.";
            if (compatibility.Status == HardwareCompatibilityStatus.Experimental)
            {
                hardwareWarningBox.Visibility = Visibility.Collapsed;
            }
            else
            {
                txtHardwareWarning.Text = string.Join(Environment.NewLine, compatibility.Reasons);
                hardwareWarningBox.Visibility = Visibility.Visible;
                notes.Add($"Host graphics assessment: {compatibility.Status}: {string.Join("; ", compatibility.Reasons)}");
            }

            Log($"System: {_hw.CpuName} ({_hw.CpuArchitecture}, {_hw.LogicalCores} logical processors) | {_hw.GpuName} | {txtD3D12Caps.Text} | {availGb:F1}/{totalGb:F1} GB RAM");
            foreach (var n in notes)
                Log($"Note: {n}");
            UpdateHomeSummary();
            UpdateDiagnosticsSummary();
        }

        private void UpdateDiagnosticsSummary()
        {
            if (txtDiagnosticsSummary == null) return;
            var profile = HardwareCompatibility.ResolveConsoleProfile(rbSeriesS.IsChecked == true, _fsrDllPath);
            string graphics = _hw == null ? "Not available" :
                $"{txtD3D12Caps.Text}; dedicated GPU={_hw.HasDedicatedGpu}; LUID={_selectedGpuLuid?.ToString("X16") ?? "not selected"}";
            string directory = string.IsNullOrWhiteSpace(_gameDirPath)
                ? "No folder selected"
                : $"{( _isGameValid ? "Expected files validated" : txtValidationStatus.Text)} · {_gameDirPath}";
            string process = _activeProcess is { HasExited: false }
                ? $"Active (PID {_activeProcess.Id}); title boot not confirmed"
                : "Not active";
            txtDiagnosticsSummary.Text =
                $"CPU: {_hw?.CpuName ?? "Unknown"} · {_hw?.CpuVendor ?? "Unknown"}\n" +
                $"GPU: {_hw?.GpuName ?? "Unknown"} · {graphics}\n" +
                $"Core: {txtEngineStatus.Text} · {txtEnginePath.Text}\n" +
                $"Game directory: {directory}\n" +
                $"Console profile: {profile.Selected} (effective: {profile.LaunchProfile}) · FidelityFX: {_fsrRuntimeStatus}\n" +
                $"Emulator process: {process}\n" +
                $"Last launch result: {txtLastLaunchResult.Text}";
        }

        private void UpdateHomeSummary()
        {
            if (txtHomeProfile == null) return;
            var profile = HardwareCompatibility.ResolveConsoleProfile(rbSeriesS.IsChecked == true, _fsrDllPath);
            txtHomeProfile.Text = $"Effective profile: {profile.LaunchProfile} · GPU: {_hw?.GpuName ?? "not detected"}";
        }

        private void GpuSelection_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_updatingGpuPicker || cmbGpu.SelectedValue is not ulong luid) return;
            _selectedGpuLuid = luid;
            LoadSystemInfo();
            SaveConfig();
            RefreshActionButtons();
            UpdateSetupInfo();
            Log($"Selected GPU LUID {luid:X16}: {_hw?.GpuName}; dedicated={_hw?.HasDedicatedGpu}, D3D12={_hw?.D3D12Available}.");
        }

        // ── Victory Engine Discovery ────────────────────────────────────

        private async Task FindVictoryExeAsync()
        {
            string? processPath = Environment.ProcessPath;
            string guiDir = Path.GetDirectoryName(processPath ?? string.Empty) ?? AppContext.BaseDirectory;
            string assemblyDir = Path.GetDirectoryName(typeof(MainWindow).Assembly.Location) ?? AppContext.BaseDirectory;
            string[] searchPaths = new[]
            {
                Path.Combine(guiDir, "victory.exe"),
                Path.Combine(AppContext.BaseDirectory, "victory.exe"),
                Path.Combine(assemblyDir, "victory.exe"),
                Path.Combine(guiDir, "..", "target", "release", "victory.exe"),
                Path.Combine(guiDir, "..", "victory.exe"),
                Path.Combine(guiDir, "..", "..", "target", "release", "victory.exe"),
                Path.Combine(guiDir, "..", "..", "..", "..", "target", "release", "victory.exe"),
                Path.Combine(guiDir, "..", "Jupiter-VI", "target", "release", "victory.exe"),
            };

            foreach (string candidate in searchPaths)
            {
                string fullPath = Path.GetFullPath(candidate);
                Log($"Core search: {fullPath} — {(File.Exists(fullPath) ? "found" : "missing")}");
                if (File.Exists(fullPath))
                {
                    _victoryExePath = fullPath;
                    var fi = new FileInfo(fullPath);
                    txtEnginePath.Text = fullPath;

                    // Query real version from victory.exe --version
                    _victoryVersion = await QueryVictoryVersionAsync(fullPath);
                    if (!string.IsNullOrEmpty(_victoryVersion))
                    {
                        txtVersion.Text = _victoryVersion;
                        txtRuntime.Text = $"{_victoryVersion} ({fi.LastWriteTime:yyyy-MM-dd})";
                    }
                    else
                    {
                        txtRuntime.Text = $"Built {fi.LastWriteTime:yyyy-MM-dd HH:mm}";
                    }

                    txtEngineStatus.Text = "Ready";
                    txtEngineStatus.Foreground = (SolidColorBrush)FindResource("SuccessBrush");

                    string cacheDir = GetVictoryCacheDir();
                    txtCacheDir.Text = Directory.Exists(cacheDir) ? cacheDir : $"{cacheDir} (new)";
                    Log($"Victory core found: {fullPath} ({fi.Length / 1024.0 / 1024.0:F1} MB)");
                    UpdateDiagnosticsSummary();
                    RefreshActionButtons();
                    return;
                }
            }

            _victoryExePath = null;
            txtEnginePath.Text = "victory.exe not found";
            txtEngineStatus.Text = "Missing";
            txtEngineStatus.Foreground = (SolidColorBrush)FindResource("ErrorBrush");
            txtRuntime.Text = "Unavailable";
            ShowError("Emulator Core Not Found",
                $"Could not locate victory.exe next to {guiDir} or in target\\release\\. Build the core with 'cargo build --release -p victory'.");
            Log($"⚠ victory.exe not found. Process={processPath ?? "unknown"}; base={AppContext.BaseDirectory}; assembly={assemblyDir}.");
            UpdateDiagnosticsSummary();
            RefreshActionButtons();
        }

        private static async Task<string?> QueryVictoryVersionAsync(string exePath)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = "--version",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using var proc = Process.Start(psi);
                if (proc == null) return null;
                string output = await proc.StandardOutput.ReadToEndAsync();
                await proc.WaitForExitAsync();
                string trimmed = output.Trim();
                return string.IsNullOrEmpty(trimmed) ? null : trimmed;
            }
            catch
            {
                return null;
            }
        }

        private static string GetDefaultDataDirectory()
        {
            string? configured = Environment.GetEnvironmentVariable("JUPITERVI_DATA_DIR");
            if (!string.IsNullOrWhiteSpace(configured)) return Path.GetFullPath(configured);
            string portable = Path.Combine(AppContext.BaseDirectory, "user-data");
            try
            {
                Directory.CreateDirectory(portable);
                string probe = Path.Combine(portable, $".{Guid.NewGuid():N}.tmp");
                using (File.Create(probe)) { }
                File.Delete(probe);
                return portable;
            }
            catch
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JupiterVI", "data");
            }
        }

        private string GetVictoryCacheDir() => Path.Combine(_dataDirectory, "cache");

        private string GetVictoryDataDir() => Path.Combine(_dataDirectory, "data");

        private string GetAppDataDir()
        {
            string? configured = Environment.GetEnvironmentVariable("JUPITERVI_CONFIG_DIR");
            string dir = string.IsNullOrWhiteSpace(configured)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JupiterVI")
                : Path.GetFullPath(configured);
            Directory.CreateDirectory(dir);
            return dir;
        }

        private string GetConfigPath() => Path.Combine(GetAppDataDir(), ConfigFileName);

        private static string GetLegacyConfigPath() => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NeptuneVI", "neptune_gui_config.json");

        private string GetVictoryTomlPath() => Path.Combine(GetAppDataDir(), "victory.toml");

        // ── Configuration Persistence ───────────────────────────────────

        private void SaveConfig()
        {
            if (_configReadOnly)
                return;
            try
            {
                var config = new Dictionary<string, string?>
                {
                    ["schema_version"] = CurrentConfigVersion.ToString(),
                    ["game_dir"] = _gameDirPath,
                    ["data_dir"] = _dataDirectory,
                    ["gpu_luid"] = _selectedGpuLuid?.ToString("X16"),
                    ["fsr_dll"] = _fsrDllPath,
                    ["console_mode"] = rbSeriesX.IsChecked == true ? "series_x" : "series_s",
                    ["warm_cache"] = chkWarm.IsChecked == true ? "true" : "false",
                    ["auto_a"] = chkAutoA.IsChecked == true ? "true" : "false",
                    ["ocean"] = chkOcean.IsChecked == true ? "true" : "false",
                    ["overlay"] = chkOverlay.IsChecked == true ? "true" : "false",
                    ["safe_copy"] = chkSafeCopy.IsChecked == true ? "true" : "false",
                    ["dred"] = chkDred.IsChecked == true ? "true" : "false",
                    ["frametime"] = chkFrametime.IsChecked == true ? "true" : "false",
                    ["discord"] = chkDiscord.IsChecked == true ? "true" : "false",
                    ["ram_profile"] = cmbRamProfile.SelectedIndex.ToString(),
                    ["ambient"] = cmbAmbient.SelectedIndex.ToString(),
                    ["pipeline_wait"] = cmbPipelineWait.SelectedIndex.ToString(),
                    ["indirect_mode"] = cmbIndirectMode.SelectedIndex.ToString(),
                };
                string json = JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true });
                WriteConfigAtomically(GetConfigPath(), json);

                // Keep a matching victory.toml in %LOCALAPPDATA%\JupiterVI\victory.toml
                // (outside the repo, satisfying victory-core's asset policy)
                WriteVictoryToml(silent: true);
            }
            catch (Exception ex)
            {
                Log($"Error saving config: {ex.Message}");
            }
        }

        private static void WriteConfigAtomically(string configPath, string json)
        {
            string? directory = Path.GetDirectoryName(configPath);
            if (string.IsNullOrEmpty(directory))
                throw new InvalidOperationException("Configuration path has no parent directory.");
            Directory.CreateDirectory(directory);

            string temporaryPath = Path.Combine(directory, $".{ConfigFileName}.{Guid.NewGuid():N}.tmp");
            try
            {
                byte[] contents = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(json);
                using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(contents);
                    stream.Flush(flushToDisk: true);
                }

                if (File.Exists(configPath))
                {
                    // Keep the last complete settings file available for manual recovery.
                    File.Copy(configPath, configPath + ".bak", overwrite: true);
                    File.Move(temporaryPath, configPath, overwrite: true);
                }
                else
                {
                    File.Move(temporaryPath, configPath);
                }
            }
            finally
            {
                if (File.Exists(temporaryPath))
                    File.Delete(temporaryPath);
            }
        }

        private void WriteVictoryToml(bool silent)
        {
            try
            {
                string tomlPath = GetVictoryTomlPath();
                var sb = new StringBuilder();
                sb.AppendLine("# Auto-generated by Jupiter-VI (outside repository)");
                sb.AppendLine("[paths]");
                if (!string.IsNullOrEmpty(_gameDirPath))
                    sb.AppendLine($"game_dir = '{_gameDirPath.Replace("'", "''")}'");
                sb.AppendLine($"cache_dir = '{GetVictoryCacheDir().Replace("'", "''")}'");
                sb.AppendLine($"data_dir = '{GetVictoryDataDir().Replace("'", "''")}'");
                sb.AppendLine("test_titles = []");
                File.WriteAllText(tomlPath, sb.ToString());
                if (!silent)
                    Log($"Saved victory.toml -> {tomlPath}");
                UpdateSetupInfo();
            }
            catch (Exception ex)
            {
                if (!silent)
                    Log($"Error writing victory.toml: {ex.Message}");
            }
        }

        private void LoadConfig()
        {
            try
            {
                string configPath = GetConfigPath();
                if (!File.Exists(configPath))
                {
                    string legacyPath = GetLegacyConfigPath();
                    if (!File.Exists(legacyPath)) return;
                    configPath = legacyPath;
                    Log("Found previous Neptune-named settings; loading them without deleting the original. The next save writes Jupiter-VI settings separately.");
                }

                string json = File.ReadAllText(configPath);
                var config = JsonSerializer.Deserialize<Dictionary<string, string?>>(json);
                if (config == null) return;

                if (config.TryGetValue("schema_version", out string? versionText))
                {
                    if (!int.TryParse(versionText, out int version) || version < 1 || version > CurrentConfigVersion)
                    {
                        _configReadOnly = true;
                        Log($"Configuration version '{versionText}' is unsupported. Settings were left unchanged.");
                        return;
                    }
                }
                else
                {
                    Log("Loading legacy unversioned GUI settings; the next save will migrate them to version 1.");
                }

                if (config.TryGetValue("console_mode", out string? consoleMode))
                {
                    rbSeriesX.IsChecked = consoleMode != "series_s";
                    rbSeriesS.IsChecked = consoleMode == "series_s";
                }

                if (config.TryGetValue("data_dir", out string? dataDir) && !string.IsNullOrWhiteSpace(dataDir))
                {
                    _dataDirectory = Path.GetFullPath(dataDir);
                    Directory.CreateDirectory(_dataDirectory);
                }
                if (config.TryGetValue("gpu_luid", out string? gpuLuidText) &&
                    ulong.TryParse(gpuLuidText, System.Globalization.NumberStyles.HexNumber, null, out ulong gpuLuid))
                    _selectedGpuLuid = gpuLuid;

                if (config.TryGetValue("fsr_dll", out string? fsrDll) && !string.IsNullOrEmpty(fsrDll))
                {
                    _fsrDllPath = fsrDll;
                    UpdateFsrUi();
                }

                if (config.TryGetValue("warm_cache", out string? warm)) chkWarm.IsChecked = warm == "true";
                if (config.TryGetValue("auto_a", out string? autoA)) chkAutoA.IsChecked = autoA == "true";
                if (config.TryGetValue("ocean", out string? ocean)) chkOcean.IsChecked = ocean == "true";
                if (config.TryGetValue("overlay", out string? overlay)) chkOverlay.IsChecked = overlay == "true";
                if (config.TryGetValue("safe_copy", out string? safeCopy)) chkSafeCopy.IsChecked = safeCopy == "true";
                if (config.TryGetValue("dred", out string? dred)) chkDred.IsChecked = dred == "true";
                if (config.TryGetValue("frametime", out string? ft)) chkFrametime.IsChecked = ft == "true";
                if (config.TryGetValue("discord", out string? discord)) chkDiscord.IsChecked = discord == "true";

                if (config.TryGetValue("ram_profile", out string? rp) && int.TryParse(rp, out int rpi))
                    cmbRamProfile.SelectedIndex = Math.Clamp(rpi, 0, 3);
                if (config.TryGetValue("ambient", out string? amb) && int.TryParse(amb, out int ambi))
                    cmbAmbient.SelectedIndex = Math.Clamp(ambi, 0, 3);
                if (config.TryGetValue("pipeline_wait", out string? pw) && int.TryParse(pw, out int pwi))
                    cmbPipelineWait.SelectedIndex = Math.Clamp(pwi, 0, 2);
                if (config.TryGetValue("indirect_mode", out string? ind) && int.TryParse(ind, out int indi))
                    cmbIndirectMode.SelectedIndex = Math.Clamp(indi, 0, 2);

                if (config.TryGetValue("game_dir", out string? gameDir) && !string.IsNullOrEmpty(gameDir))
                {
                    Log($"Restored saved game folder: {gameDir}");
                    SetGameDirectory(gameDir);
                }
            }
            catch (Exception ex)
            {
                _configReadOnly = true;
                Log($"Could not read GUI settings ({ex.GetType().Name}). Existing file is preserved and autosave is disabled for this session.");
            }
        }

        private void Setting_Changed(object sender, RoutedEventArgs e)
        {
            if (ReferenceEquals(sender, rbSeriesX) || ReferenceEquals(sender, rbSeriesS))
                _fsrRuntimeStatus = "Not attempted for current selection";
            UpdateFsrUi();
            if (_isLoaded && !_setupWizardActive)
                SaveConfig();
        }

        private void UpdateFsrUi()
        {
            if (fsrPanel == null || rbSeriesS == null || txtFsrPath == null) return;
            fsrPanel.Visibility = rbSeriesS.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

            var profile = HardwareCompatibility.ResolveConsoleProfile(rbSeriesS.IsChecked == true, _fsrDllPath);
            txtEffectiveConsoleProfile.Text = profile.LaunchProfile == ConsoleProfile.SeriesS
                ? $"Launch profile argument: Series S (DLL path exists; FidelityFX API status: {_fsrRuntimeStatus})"
                : rbSeriesS.IsChecked == true
                    ? "Launch profile argument: Series X (fallback; PC FidelityFX DLL is missing)"
                    : "Launch profile argument: Series X";

            if (!string.IsNullOrEmpty(_fsrDllPath) && File.Exists(_fsrDllPath))
            {
                txtFsrPath.Text = $"{_fsrDllPath} (exists; API compatibility checked when used)";
                txtFsrPath.Foreground = (SolidColorBrush)FindResource("WarningBrush");
            }
            else
            {
                txtFsrPath.Text = "Not selected — Series S selection will use the Series X fallback";
                txtFsrPath.Foreground = (SolidColorBrush)FindResource("WarningBrush");
            }
            UpdateHomeSummary();
            UpdateDiagnosticsSummary();
        }

        private void UpdateSetupInfo()
        {
            txtSetupBinary.Text = _victoryExePath ?? "Not found (build with cargo build --release -p victory)";
            txtSetupBackend.Text = _hw != null && _hw.D3D12Available
                ? $"Direct3D 12 ({txtD3D12Caps.Text})"
                : "Direct3D 12 (probe failed)";

            if (_victoryExePath != null)
            {
                string agilityDir = Path.Combine(Path.GetDirectoryName(_victoryExePath)!, "D3D12", "D3D12Core.dll");
                txtSetupAgility.Text = File.Exists(agilityDir)
                    ? $"Present ({agilityDir})"
                    : "Not beside victory.exe (optional on Windows 11; uses in-box D3D12)";
            }
            else
            {
                txtSetupAgility.Text = "Unknown (victory.exe missing)";
            }

            txtSetupGuiCfg.Text = GetConfigPath();
            string tomlPath = GetVictoryTomlPath();
            txtSetupVictoryToml.Text = File.Exists(tomlPath) ? tomlPath : $"{tomlPath} (not written yet)";
            txtSetupDirs.Text = $"Cache: {GetVictoryCacheDir()}\nData:  {GetVictoryDataDir()}";
        }

        // ── Game Directory Selection & Validation ───────────────────────

        private void BtnSelectFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var dialog = new OpenFolderDialog
                {
                    Title = "Select GTA VI (or Xbox Series Title) Folder",
                    Multiselect = false
                };

                if (!string.IsNullOrEmpty(_gameDirPath) && Directory.Exists(_gameDirPath))
                    dialog.InitialDirectory = _gameDirPath;

                bool? result = dialog.ShowDialog(this);
                if (result == true && !string.IsNullOrEmpty(dialog.FolderName))
                {
                    SetGameDirectory(dialog.FolderName);
                    SaveConfig();
                }
            }
            catch (Exception ex)
            {
                Log($"❌ Folder picker error: {ex.Message}");
                ShowError("Folder Picker Error", ex.Message);
            }
        }

        private void BtnBrowseFsr_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Select PC FidelityFX Upscaler DLL",
                Filter = "FidelityFX DLL (amd_fidelityfx*.dll)|amd_fidelityfx*.dll|DLL files (*.dll)|*.dll",
                CheckFileExists = true
            };
            if (dialog.ShowDialog(this) == true)
            {
                _fsrDllPath = dialog.FileName;
                _fsrRuntimeStatus = "Not attempted for selected DLL";
                UpdateFsrUi();
                SaveConfig();
                Log($"Selected PC FidelityFX DLL: {_fsrDllPath}");
            }
        }

        private void SetGameDirectory(string path)
        {
            _gameDirPath = path;
            txtGamePath.Text = path;
            txtGamePath.Foreground = (SolidColorBrush)FindResource("TextPrimaryBrush");
            btnOpenGameDir.IsEnabled = Directory.Exists(path);
            ValidateGameDirectory();
        }

        private void ValidateGameDirectory()
        {
            validationPanel.Visibility = Visibility.Visible;
            _isGameValid = false;
            _resolvedGameExeName = null;

            if (string.IsNullOrEmpty(_gameDirPath) || !Directory.Exists(_gameDirPath))
            {
                SetValidationResult(false, "Directory not found", "The selected folder does not exist.");
                return;
            }

            // 1. Parse MicrosoftGame.Config if present (matches apps/victory/src/run.rs)
            string configXmlPath = Path.Combine(_gameDirPath, "MicrosoftGame.Config");
            bool hasManifest = File.Exists(configXmlPath);
            string? titleId = null;
            string? manifestExe = null;

            if (hasManifest)
            {
                try
                {
                    var doc = XDocument.Load(configXmlPath);
                    titleId = doc.Descendants().FirstOrDefault(x => x.Name.LocalName == "TitleId")?.Value?.Trim();
                    manifestExe = doc.Descendants().FirstOrDefault(x => x.Name.LocalName == "Executable")?.Attribute("Name")?.Value?.Trim();
                }
                catch { }
            }

            // 2. Locate title executable (prefer manifest executable or game_scarlett_master.exe)
            string[] exeCandidates = new[]
            {
                manifestExe,
                "game_scarlett_master.exe"
            }.Where(s => !string.IsNullOrEmpty(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()!;

            string? foundExePath = null;
            foreach (string candidate in exeCandidates)
            {
                string full = Path.Combine(_gameDirPath, candidate);
                if (File.Exists(full))
                {
                    foundExePath = full;
                    _resolvedGameExeName = candidate;
                    break;
                }
            }

            // 3. Check archives and title DLLs
            var missingArchives = CoreArchives.Where(f => !File.Exists(Path.Combine(_gameDirPath, f))).ToList();
            var foundArchives = CoreArchives.Where(f => File.Exists(Path.Combine(_gameDirPath, f))).ToList();
            var missingDlls = KnownTitleDlls.Where(f => !File.Exists(Path.Combine(_gameDirPath, f))).ToList();
            var foundDlls = KnownTitleDlls.Where(f => File.Exists(Path.Combine(_gameDirPath, f))).ToList();
            bool hasPackDir = Directory.Exists(Path.Combine(_gameDirPath, "pack"));
            bool hasDataDir = Directory.Exists(Path.Combine(_gameDirPath, "data"));

            var sb = new StringBuilder();
            if (foundExePath != null)
            {
                var exeInfo = new FileInfo(foundExePath);
                sb.AppendLine($"✓ Title Executable: {_resolvedGameExeName} ({exeInfo.Length / 1024.0 / 1024.0:F1} MB)");
            }
            else
            {
                sb.AppendLine("✗ Missing Title Executable: game_scarlett_master.exe (and no valid Executable in MicrosoftGame.Config)");
            }

            if (hasManifest)
                sb.AppendLine($"✓ MicrosoftGame.Config present" + (!string.IsNullOrEmpty(titleId) ? $" (Title ID: {titleId})" : ""));
            else
                sb.AppendLine("⚠ MicrosoftGame.Config missing (the core will fall back to Title ID 0)");

            sb.AppendLine($"✓ Title DLLs: {foundDlls.Count}/{KnownTitleDlls.Length} present" +
                          (missingDlls.Count > 0 ? $" (missing: {string.Join(", ", missingDlls)})" : ""));
            sb.AppendLine($"✓ Core RPF Archives: {foundArchives.Count}/{CoreArchives.Length} present");
            if (hasPackDir) sb.AppendLine("✓ pack/ directory present");
            if (hasDataDir) sb.AppendLine("✓ data/ directory present");
            sb.AppendLine("Folder structure checks inspect file presence only; game compatibility is unverified.");

            if (missingArchives.Count > 0)
            {
                sb.AppendLine("\nMissing required archives:");
                foreach (string m in missingArchives)
                    sb.AppendLine($"  ✗ {m}");
            }

            if (foundExePath == null)
            {
                SetValidationResult(false, "Invalid folder — executable missing", sb.ToString().TrimEnd());
                return;
            }

            if (missingArchives.Count > 2)
            {
                SetValidationResult(false, $"Incomplete game files ({missingArchives.Count}/{CoreArchives.Length} core RPFs missing)",
                    sb.ToString().TrimEnd());
                return;
            }

            if (missingArchives.Count > 0 || !hasManifest || missingDlls.Count > 0)
            {
                SetValidationResult(true, "Executable found — folder checks incomplete; compatibility unverified", sb.ToString().TrimEnd(), isWarning: true);
                Log($"Game executable found with incomplete folder checks: {_gameDirPath}");
                return;
            }

            SetValidationResult(true, "Folder structure checks passed — compatibility unverified", sb.ToString().TrimEnd());
            Log($"Game-folder structure checks passed (exe={_resolvedGameExeName}, TitleID={titleId ?? "N/A"}); compatibility remains unverified.");
        }

        private void SetValidationResult(bool valid, string status, string details, bool isWarning = false)
        {
            _isGameValid = valid;

            if (valid && !isWarning)
            {
                txtValidationIcon.Text = "✅";
                txtValidationStatus.Foreground = (SolidColorBrush)FindResource("SuccessBrush");
                UpdateStatusPill("Ready", "SuccessBrush");
            }
            else if (valid && isWarning)
            {
                txtValidationIcon.Text = "⚠";
                txtValidationStatus.Foreground = (SolidColorBrush)FindResource("WarningBrush");
                UpdateStatusPill("Ready (Warnings)", "WarningBrush");
            }
            else
            {
                txtValidationIcon.Text = "❌";
                txtValidationStatus.Foreground = (SolidColorBrush)FindResource("ErrorBrush");
                UpdateStatusPill("Invalid Folder", "ErrorBrush");
            }

            txtValidationStatus.Text = status;
            txtValidationDetails.Text = details;
            UpdateDiagnosticsSummary();
            RefreshActionButtons();
        }

        private void UpdateStatusPill(string text, string brushKey)
        {
            txtStatusPill.Text = text;
            var brush = (SolidColorBrush)FindResource(brushKey);
            statusIndicator.Fill = brush;
            statusPill.BorderBrush = brush;
        }

        private void RefreshActionButtons()
        {
            bool coreReady = _victoryExePath != null;
            bool gameReady = _isGameValid && _resolvedGameExeName != null;

            bool gpuReady = _hw?.HasDedicatedGpu == true;
            btnLaunch.IsEnabled = _isBusy || (coreReady && gameReady && gpuReady);
            btnVerifyCore.IsEnabled = !_isBusy && coreReady && gameReady && gpuReady;
            btnWarmOnly.IsEnabled = !_isBusy && coreReady && gameReady && gpuReady;
            btnInspectExe.IsEnabled = !_isBusy && coreReady && gameReady;
            btnCheckConfig.IsEnabled = !_isBusy && coreReady;

            if (_isBusy)
                txtLaunchStatus.Text = _activeProcess != null ? $"Emulator process active (PID {_activeProcess.Id})..." : "Preparing emulator process...";
            else if (!coreReady)
                txtLaunchStatus.Text = "victory.exe not found — build the emulator core first";
            else if (!gameReady)
                txtLaunchStatus.Text = "Select a valid game folder to enable launch";
            else if (!gpuReady)
                txtLaunchStatus.Text = "A confirmed dedicated GPU is required for emulator commands";
            else
                txtLaunchStatus.Text = $"Ready ({_resolvedGameExeName})";
        }

        // ── Game Launching & Core Commands ──────────────────────────────

        private async void BtnLaunch_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy)
            {
                if (_activeProcess != null && !_activeProcess.HasExited)
                {
                    Log("Terminating active emulator process...");
                    txtStatusBar.Text = $"Stopping emulator process (PID {_activeProcess.Id})...";
                    UpdateStatusPill("Stopping", "WarningBrush");
                    try { _activeProcess.Kill(entireProcessTree: true); } catch { }
                }
                return;
            }

            if (_victoryExePath == null || _gameDirPath == null || _resolvedGameExeName == null || !_isGameValid)
                return;

            DismissError();
            SaveConfig();
            await RunVictoryLaunchAsync(execute: true);
        }

        private async void BtnVerifyCore_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy || _victoryExePath == null || _gameDirPath == null || _resolvedGameExeName == null || !_isGameValid)
                return;

            DismissError();
            SaveConfig();
            await RunVictoryLaunchAsync(execute: false);
        }

        private async void BtnWarmOnly_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy || _victoryExePath == null || _gameDirPath == null || !_isGameValid)
                return;

            DismissError();
            SaveConfig();
            await RunSimpleVictoryCommandAsync(new[] { "warm" }, "Warming shader cache...", createNoWindow: true);
        }

        private async void BtnCheckConfig_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy || _victoryExePath == null) return;
            await RunSimpleVictoryCommandAsync(new[] { "config" }, "Checking victory.exe config...", createNoWindow: true);
        }

        private async void BtnInspectExe_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy || _victoryExePath == null || _gameDirPath == null || _resolvedGameExeName == null) return;
            string exe = Path.Combine(_gameDirPath, _resolvedGameExeName);
            await RunSimpleVictoryCommandAsync(new[] { "inspect", exe }, $"Inspecting {_resolvedGameExeName}...", createNoWindow: true);
        }

        private async Task RunVictoryLaunchAsync(bool execute)
        {
            SetBusyState(true, execute ? "Starting emulator process" : "Verifying core & bindings");
            string finalStatus = "Stopped";
            string gameExe = Path.Combine(_gameDirPath!, _resolvedGameExeName!);
            var env = BuildEnvironmentVariables();

            // Match the repository launcher scripts: Series S is requested
            // only when an external PC FidelityFX DLL is available. Presence
            // does not prove ABI compatibility; the core checks exports at use.
            var profile = HardwareCompatibility.ResolveConsoleProfile(rbSeriesS.IsChecked == true, _fsrDllPath);
            bool useSeriesS = profile.LaunchProfile == ConsoleProfile.SeriesS;
            _fsrRuntimeStatus = useSeriesS ? "Not yet confirmed by core" : "Not used";
            UpdateFsrUi();
            if (profile.UsesFallback)
            {
                Log("⚠ Series S was selected, but no PC FidelityFX DLL is available. Effective runtime profile: Series X (same fallback used by the repository launcher scripts).");
            }
            string consoleArg = useSeriesS ? "series-s" : "series-x";

            Log("────────────────────────────────────────");
            Log(execute ? "Starting the emulator with --execute..." : "Running core prepare / map / bind verification (no --execute)...");
            Log($"  Core:    {_victoryExePath}");
            Log($"  Title:   {gameExe}");
            Log($"  Console: {consoleArg}");
                if (rbSeriesS.IsChecked == true && useSeriesS)
                    Log("  FidelityFX: external DLL selected; the core must load the five FidelityFX API exports at first use.");

            try
            {
                if (execute && chkWarm.IsChecked == true)
                {
                    Log("Running shader warm pass (victory.exe warm)...");
                    txtStatusBar.Text = "Warming shader cache...";
                    int warmCode = await ExecuteVictoryProcessAsync(new[] { "warm" }, env, createNoWindow: true, tag: "warm");
                    Log($"Shader warm pass finished (exit code {warmCode}).");
                    if (warmCode != 0)
                    {
                        string warmError = $"Shader cache warming failed with exit code {warmCode}. The game was not started. See Diagnostic Log for the warm-pass output.";
                        Log($"❌ {warmError}");
                        ShowError("Shader Cache Warm Failed", warmError);
                        return;
                    }
                }

                var runArgs = new List<string> { "run", gameExe };
                if (execute)
                    runArgs.Add("--execute");
                runArgs.Add("--console");
                runArgs.Add(consoleArg);

                txtStatusBar.Text = execute ? "Running game..." : "Preparing & binding title...";
                int exitCode = await ExecuteVictoryProcessAsync(runArgs, env, createNoWindow: !execute, tag: "victory");

                if (exitCode == 0)
                {
                    finalStatus = execute ? "Stopped — process exited (code 0); title boot not confirmed" : "Verification completed (code 0)";
                    Log(execute
                        ? "Emulator process exited with code 0. This does not confirm the title reached gameplay."
                        : "✅ Core verification passed: executable prepared, DLLs mapped, and imports bound (code 0).");
                }
                else
                {
                    finalStatus = IsCrashExitCode(exitCode)
                        ? $"Crashed — emulator process exited with code {exitCode}"
                        : $"Failed — emulator process exited with code {exitCode}";
                    string hint = CheckForCrashLogHint();
                    string errText = $"victory.exe exited with code {exitCode}.{hint}";
                    Log($"❌ {errText}");
                    ShowError(execute ? "Launch / Initialization Failed" : "Core Verification Failed", errText);
                }
                Log("────────────────────────────────────────");
            }
            catch (Exception ex)
            {
                finalStatus = "Failed to start or run emulator process";
                Log($"❌ Process error: {ex.Message}");
                ShowError("Failed to Run Emulator", ex.Message);
            }
            finally
            {
                SetBusyState(false, finalStatus);
            }
        }

        private async Task RunSimpleVictoryCommandAsync(IReadOnlyList<string> arguments, string statusMsg, bool createNoWindow)
        {
            SetBusyState(true, statusMsg);
            string finalStatus = "Stopped";
            var env = BuildEnvironmentVariables();
            Log($"Running: victory.exe {string.Join(" ", arguments.Select(QuoteForLog))}");
            try
            {
                int code = await ExecuteVictoryProcessAsync(arguments, env, createNoWindow, tag: "victory");
                finalStatus = code == 0 ? "Command completed (code 0)" : $"Failed — core command exited with code {code}";
                Log($"Command finished (exit code {code}).");
                if (code != 0)
                    ShowError("Command Failed", $"victory.exe {arguments} exited with code {code}. See Diagnostic Log.");
            }
            catch (Exception ex)
            {
                finalStatus = "Failed to start or run core command";
                Log($"❌ Error: {ex.Message}");
                ShowError("Execution Error", ex.Message);
            }
            finally
            {
                SetBusyState(false, finalStatus);
            }
        }

        private static string QuoteForLog(string value) => value.Contains(' ') ? $"\"{value}\"" : value;

        private async Task<int> ExecuteVictoryProcessAsync(
            IReadOnlyList<string> arguments,
            Dictionary<string, string> env,
            bool createNoWindow,
            string tag)
        {
            var psi = new ProcessStartInfo
            {
                FileName = _victoryExePath!,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = createNoWindow,
                WorkingDirectory = Path.GetDirectoryName(_victoryExePath)!
            };

            foreach (string argument in arguments)
                psi.ArgumentList.Add(argument);

            foreach (var (key, value) in env)
                psi.Environment[key] = value;

            using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start victory.exe.");
            _activeProcess = proc;
            Dispatcher.Invoke(() =>
            {
                txtStatusBar.Text = $"Emulator process active (PID {proc.Id}); game boot is not confirmed.";
                txtLastLaunchResult.Text = $"Emulator process active (PID {proc.Id}); game boot is not confirmed.";
                UpdateStatusPill("Process Active", "AccentBrush");
                UpdateDiagnosticsSummary();
                RefreshActionButtons();
            });
            Log($"Started PID {proc.Id} [{tag}]");

            proc.OutputDataReceived += (_, ea) =>
            {
                if (ea.Data != null) Dispatcher.Invoke(() =>
                {
                    Log($"[{tag}] {ea.Data}");
                    if (ea.Data.Contains("host, for the title's upscaler", StringComparison.OrdinalIgnoreCase))
                    {
                        _fsrRuntimeStatus = "PC FidelityFX API DLL loaded by the core";
                        UpdateFsrUi();
                    }
                    else if (ea.Data.Contains("the PC FidelityFX DLL", StringComparison.OrdinalIgnoreCase) &&
                             ea.Data.Contains("error", StringComparison.OrdinalIgnoreCase))
                    {
                        _fsrRuntimeStatus = "Core reported a DLL load error";
                        UpdateFsrUi();
                    }
                });
            };
            proc.ErrorDataReceived += (_, ea) =>
            {
                if (ea.Data != null) Dispatcher.Invoke(() => Log($"[{tag}] {ea.Data}"));
            };
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            await proc.WaitForExitAsync();
            int code = proc.ExitCode;
            _activeProcess = null;
            Dispatcher.Invoke(UpdateDiagnosticsSummary);
            return code;
        }

        private string CheckForCrashLogHint()
        {
            try
            {
                string dataDir = GetVictoryDataDir();
                if (!Directory.Exists(dataDir)) return "";
                var crashLog = Directory.GetFiles(dataDir, "crashes.log", SearchOption.AllDirectories)
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault();
                if (crashLog != null)
                {
                    var fi = new FileInfo(crashLog);
                    if ((DateTime.UtcNow - fi.LastWriteTimeUtc).TotalMinutes < 5)
                    {
                        string tail = File.ReadLines(crashLog).TakeLast(8).Aggregate("", (a, b) => a + "\n  " + b);
                        return $"\nRecent crash log ({crashLog}):{tail}";
                    }
                }
            }
            catch { }
            return "";
        }

        private Dictionary<string, string> BuildEnvironmentVariables()
        {
            var env = new Dictionary<string, string>
            {
                // Existing performance switches from the Victory launch script.
                ["VICTORY_CARD_WINDOWS_MB"] = "4096",
                ["VICTORY_BAKE_TEXTURES_MS"] = "10000",
                ["VICTORY_EARLY_TEXTURES_MS"] = "40",
                ["VICTORY_WAVE_OWN_LDS_GROUPS"] = "64,128",
                ["VICTORY_WIDE_MERGE"] = "1",
                ["VICTORY_RELAY_OWN_QUEUE"] = "1",
                ["VICTORY_UNDER_WRITES_WORDS"] = "1",
                ["VICTORY_UNDER_WRITES_RUNS"] = "100000",
                ["VICTORY_UNDER_WRITES_MASKS"] = "1",
                ["VICTORY_RELAY"] = "2",
                ["VICTORY_WIDE_REFRESH"] = "1",
                ["VICTORY_ASK_ONCE"] = "1",
                ["VICTORY_TEXTURE_NO_WAIT"] = "1",
                ["VICTORY_CARD_REHASH_RUNS"] = "1",
                ["VICTORY_JOIN_COPIES"] = "1",
                ["VICTORY_D3D12_BACKGROUND"] = "0",
                ["VICTORY_LATE_WAIT_LISTS"] = "1024",
                ["VICTORY_WINDOW_TAILS"] = "1",
                ["VICTORY_TEXTURE_STAGE_MB"] = "512",
                ["VICTORY_CARD_BUFFERS_MIN_KB"] = "64",
                ["VICTORY_ASK_QUIET"] = "8",
                ["VICTORY_COPY_CHANGED"] = "1",
                ["VICTORY_QUIET_BACK"] = "1",
                ["VICTORY_LIST_POOL_MOST"] = "2048",
                ["VICTORY_LIST_POOL_MB"] = "2048",
                ["VICTORY_WIDE_THREADS"] = "12",
                ["VICTORY_UNDER_WRITES_MASKS_LEAST"] = "1",
                ["VICTORY_CLAMP_AFTER_WRITER"] = "1",
                ["VICTORY_CLAMP_BATCH"] = "1",
                ["VICTORY_THIN"] = "1",
                ["VICTORY_WATCH_4K"] = "1",
                ["VICTORY_INDIRECT_RAW"] = "3",
                ["VICTORY_TEXTURE_HASH_EVERY"] = "32",
                ["VICTORY_LEVELS_ON_DEMAND"] = "1",
                ["VICTORY_WINDOW_KB"] = "1024",
                ["VICTORY_CARD_BUFFERS_MB"] = "1536",
                ["VICTORY_CARD_WINDOW_UPLOAD"] = "1",
                ["VICTORY_DROP_DXIL"] = "1",
                ["VICTORY_DESC_DATA"] = "1",
                ["VICTORY_VRAM_IDLE_MS"] = "15000,2500,1000",
                ["VICTORY_PIPELINE_WAIT_MS"] = "2500",
                ["VICTORY_CACHE_DIR"] = GetVictoryCacheDir(),
                ["VICTORY_DATA_DIR"] = GetVictoryDataDir(),
            };

            if (_selectedGpuLuid.HasValue)
                env["VICTORY_GPU_LUID"] = _selectedGpuLuid.Value.ToString("X16");

            if (!string.IsNullOrEmpty(_gameDirPath))
                env["VICTORY_GAME_DIR"] = _gameDirPath;

            string tomlPath = GetVictoryTomlPath();
            if (File.Exists(tomlPath))
                env["VICTORY_CONFIG"] = tomlPath;

            if (!string.IsNullOrEmpty(_fsrDllPath) && File.Exists(_fsrDllPath) && rbSeriesS.IsChecked == true)
                env["VICTORY_FSR_DLL"] = _fsrDllPath;

            if (chkAutoA.IsChecked == true)
                env["VICTORY_AUTO_A"] = "150";
            if (chkOcean.IsChecked == true)
                env["VICTORY_OCEAN_READBACK"] = "1";

            env["VICTORY_OVERLAY"] = chkOverlay.IsChecked == true ? "1" : "0";
            env["VICTORY_DISCORD"] = chkDiscord.IsChecked == true ? "1" : "0";

            if (chkSafeCopy.IsChecked == true)
                env["VICTORY_FAST_COPY"] = "0";
            if (chkDred.IsChecked == true)
                env["VICTORY_D3D12_DRED"] = "1";
            if (chkFrametime.IsChecked == true)
                env["VICTORY_FRAMETIME_DUMP"] = "1";

            int effectiveRam = cmbRamProfile.SelectedIndex;
            if (effectiveRam == 0 && _hw != null)
            {
                effectiveRam = HardwareCompatibility.SelectMemoryProfile(
                    _hw.TotalRamBytes, _hw.AvailableRamBytes);
            }

            switch (effectiveRam)
            {
                case 1: // 16 GB conservative
                    env["VICTORY_LIST_POOL_MB"] = "256";
                    env["VICTORY_LIST_POOL_MOST"] = "512";
                    env["VICTORY_TEXTURE_STAGE_MB"] = "128";
                    env["VICTORY_CARD_WINDOWS_MB"] = "2048";
                    env["VICTORY_CARD_BUFFERS_MB"] = "768";
                    env["VICTORY_WIDE_THREADS"] = "4";
                    break;
                case 2: // 32 GB
                    env["VICTORY_LIST_POOL_MB"] = "512";
                    env["VICTORY_LIST_POOL_MOST"] = "1024";
                    env["VICTORY_TEXTURE_STAGE_MB"] = "256";
                    env["VICTORY_CARD_WINDOWS_MB"] = "3072";
                    env["VICTORY_WIDE_THREADS"] = "6";
                    break;
            }

            env["VICTORY_AMBIENT"] = cmbAmbient.SelectedIndex switch
            {
                0 => "off",
                2 => "0.4",
                3 => "0.8",
                _ => "0.6"
            };

            env["VICTORY_PIPELINE_WAIT_MS"] = cmbPipelineWait.SelectedIndex switch
            {
                1 => "5000",
                2 => "10000",
                _ => "2500"
            };

            env["VICTORY_INDIRECT_RAW"] = cmbIndirectMode.SelectedIndex switch
            {
                1 => "0",
                2 => "2",
                _ => "3"
            };

            return env;
        }

        private void SetBusyState(bool busy, string statusText)
        {
            _isBusy = busy;
            txtStatusBar.Text = statusText;
            if (txtLastLaunchResult != null && (!busy || statusText.Contains("Starting", StringComparison.OrdinalIgnoreCase)))
                txtLastLaunchResult.Text = statusText;
            UpdateDiagnosticsSummary();
            if (busy)
            {
                btnLaunch.Content = "⏹  Stop Emulator Process";
                string state = statusText.Contains("warm", StringComparison.OrdinalIgnoreCase) ||
                    statusText.Contains("verif", StringComparison.OrdinalIgnoreCase) ? "Preparing" : "Starting";
                UpdateStatusPill(state, state == "Preparing" ? "WarningBrush" : "AccentBrush");
            }
            else
            {
                btnLaunch.Content = "▶  Launch Game";
                bool failed = statusText.StartsWith("Failed", StringComparison.OrdinalIgnoreCase);
                bool crashed = statusText.StartsWith("Crashed", StringComparison.OrdinalIgnoreCase);
                string label = crashed ? "Crashed" : failed ? "Failed" :
                    statusText.StartsWith("Stopped", StringComparison.OrdinalIgnoreCase) ? "Stopped" : (_isGameValid ? "Ready" : "Setup Required");
                UpdateStatusPill(label, crashed || failed ? "ErrorBrush" : (_isGameValid ? "SuccessBrush" : "WarningBrush"));
            }
            RefreshActionButtons();
        }

        private static bool IsCrashExitCode(int exitCode)
        {
            uint code = unchecked((uint)exitCode);
            return code is 0x80000003 or 0xC0000005 or 0xC000001D or 0xC0000094 or 0xC00000FD;
        }

        // ── Helpers & Button Handlers ───────────────────────────────────

        private void ShowError(string title, string message)
        {
            txtErrorTitle.Text = title;
            txtErrorMessage.Text = message;
            errorBanner.Visibility = Visibility.Visible;
        }

        private void DismissError() => errorBanner.Visibility = Visibility.Collapsed;

        private void BtnDismissError_Click(object sender, RoutedEventArgs e) => DismissError();

        private void BtnOpenRepository_Click(object sender, RoutedEventArgs e) => OpenProjectUrl("https://github.com/haxtation/Jupiter-VI");

        private void BtnOpenIssues_Click(object sender, RoutedEventArgs e) => OpenProjectUrl("https://github.com/haxtation/Jupiter-VI/issues");

        private void BtnOpenReleases_Click(object sender, RoutedEventArgs e) => OpenProjectUrl("https://github.com/haxtation/Jupiter-VI/releases/latest");

        private void OpenProjectUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { ShowError("Could Not Open Link", ex.Message); }
        }

        private void BtnOpenReadme_Click(object sender, RoutedEventArgs e)
        {
            string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
            string? readme = new[]
            {
                Path.Combine(baseDirectory, "README.md"),
                Path.GetFullPath(Path.Combine(baseDirectory, "..", "README.md")),
                Path.GetFullPath(Path.Combine(baseDirectory, "..", "..", "..", "..", "README.md"))
            }.FirstOrDefault(File.Exists);
            if (readme is null)
            {
                ShowError("README Not Found", "README.md is not beside the portable launcher or in the source repository root.");
                return;
            }
            try { Process.Start(new ProcessStartInfo(readme) { UseShellExecute = true }); }
            catch (Exception ex) { ShowError("Could Not Open README", ex.Message); }
        }

        private void BtnSyncToml_Click(object sender, RoutedEventArgs e) => WriteVictoryToml(silent: false);

        private void BtnOpenGameDir_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(_gameDirPath) && Directory.Exists(_gameDirPath))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_gameDirPath}\"") { UseShellExecute = true });
        }

        private void BtnOpenCache_Click(object sender, RoutedEventArgs e)
        {
            string cache = GetVictoryCacheDir();
            Directory.CreateDirectory(cache);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{cache}\"") { UseShellExecute = true });
        }

        private async void BtnClearCache_Click(object sender, RoutedEventArgs e)
        {
            string cache = Path.GetFullPath(GetVictoryCacheDir()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string expected = Path.GetFullPath(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "victory", "cache"))
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!string.Equals(cache, expected, StringComparison.OrdinalIgnoreCase))
            {
                ShowError("Cache Cleanup Refused", "The cache path does not match the expected local Victory cache directory.");
                return;
            }

            if (VictoryProcessIsRunning())
            {
                ShowError("Emulator Is Running", "Close all Victory emulator processes before clearing the cache.");
                return;
            }

            MessageBoxResult answer = MessageBox.Show(this,
                "This deletes generated emulator shader and pipeline cache files under %LOCALAPPDATA%\\victory\\cache. The cache can be rebuilt, but the next launch may take longer. Game files and saves are not in this directory. Continue?",
                "Clear Emulator Cache", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes)
                return;

            btnClearCache.IsEnabled = false;
            txtStatusBar.Text = "Clearing generated emulator cache…";
            try
            {
                await Task.Run(() => ClearExpectedCacheContents(cache));
                Log("Generated emulator cache contents were cleared. Cache metadata and game/save directories were not touched.");
                txtStatusBar.Text = "Emulator cache cleared.";
            }
            catch (Exception ex)
            {
                Log($"Cache cleanup failed ({ex.GetType().Name}): {SanitizeDiagnosticContent(ex.Message)}");
                ShowError("Cache Cleanup Failed", "The cache could not be fully cleared. Review the sanitized diagnostic log.");
                txtStatusBar.Text = "Cache cleanup failed.";
            }
            finally
            {
                btnClearCache.IsEnabled = true;
                await RefreshCacheSizeAsync();
            }
        }

        private static bool VictoryProcessIsRunning()
        {
            foreach (Process process in Process.GetProcessesByName("victory"))
            {
                using (process)
                {
                    try
                    {
                        if (!process.HasExited)
                            return true;
                    }
                    catch
                    {
                        // If process state cannot be inspected, refuse cleanup safely.
                        return true;
                    }
                }
            }
            return false;
        }

        private static void ClearExpectedCacheContents(string cacheDirectory)
        {
            if (!Directory.Exists(cacheDirectory))
            {
                Directory.CreateDirectory(cacheDirectory);
                return;
            }

            if ((File.GetAttributes(cacheDirectory) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Cache cleanup refused because the cache directory itself is a reparse point.");

            var pending = new Stack<string>();
            pending.Push(cacheDirectory);
            while (pending.Count > 0)
            {
                string current = pending.Pop();
                foreach (string entry in Directory.EnumerateFileSystemEntries(current))
                {
                    FileAttributes attributes = File.GetAttributes(entry);
                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("Cache cleanup refused because the cache contains a reparse point.");
                    if ((attributes & FileAttributes.Directory) != 0)
                        pending.Push(entry);
                }
            }

            foreach (string entry in Directory.EnumerateFileSystemEntries(cacheDirectory))
            {
                if ((File.GetAttributes(entry) & FileAttributes.Directory) != 0)
                    Directory.Delete(entry, recursive: true);
                else
                    File.Delete(entry);
            }
        }

        private async Task RefreshCacheSizeAsync()
        {
            string cacheDirectory = GetVictoryCacheDir();
            txtCacheSize.Text = "Measuring…";
            try
            {
                long bytes = await Task.Run(() => GetDirectorySize(cacheDirectory));
                txtCacheSize.Text = Directory.Exists(cacheDirectory)
                    ? FormatByteSize(bytes)
                    : "0 bytes (not created)";
            }
            catch (Exception ex)
            {
                txtCacheSize.Text = "Unavailable";
                Log($"Could not measure cache directory ({ex.GetType().Name}).");
            }
        }

        private static long GetDirectorySize(string directory)
        {
            if (!Directory.Exists(directory))
                return 0;
            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                return 0;

            long total = 0;
            var pending = new Stack<string>();
            pending.Push(directory);
            while (pending.Count > 0)
            {
                foreach (string entry in Directory.EnumerateFileSystemEntries(pending.Pop()))
                {
                    FileAttributes attributes = File.GetAttributes(entry);
                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                        continue;
                    if ((attributes & FileAttributes.Directory) != 0)
                        pending.Push(entry);
                    else
                        total = checked(total + new FileInfo(entry).Length);
                }
            }
            return total;
        }

        private static string FormatByteSize(long bytes)
        {
            string[] units = { "bytes", "KB", "MB", "GB", "TB" };
            double size = bytes;
            int unit = 0;
            while (size >= 1024 && unit < units.Length - 1)
            {
                size /= 1024;
                unit++;
            }
            return unit == 0 ? $"{bytes} bytes" : $"{size:F1} {units[unit]}";
        }

        private void Log(string message)
        {
            string line = $"[{DateTime.Now:HH:mm:ss}] {message}\n";
            if (txtRecentActivity != null)
                txtRecentActivity.Text = message.Length > 220 ? message[..217] + "…" : message;
            txtLog.AppendText(line);
            if (txtLog.Text.Length > 80000)
                txtLog.Text = txtLog.Text[^50000..];
            txtLog.ScrollToEnd();
        }

        private void BtnCopyLog_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetText(txtLog.Text);
                txtStatusBar.Text = "Diagnostic log copied to clipboard.";
            }
            catch (Exception ex)
            {
                txtStatusBar.Text = "Could not copy the diagnostic log.";
                Log($"Clipboard error: {ex.Message}");
            }
        }

        private void BtnClearLog_Click(object sender, RoutedEventArgs e)
        {
            txtLog.Clear();
            txtStatusBar.Text = "Diagnostic log cleared.";
        }

        private void BtnExportDiagnostics_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                List<(string Name, string Content)> files = BuildDiagnosticFiles();
                if (!ReviewDiagnosticFiles(files))
                    return;

                string logsDirectory = Path.Combine(_dataDirectory, "logs");
                Directory.CreateDirectory(logsDirectory);
                var dialog = new SaveFileDialog
                {
                    Title = "Save sanitized diagnostics",
                    Filter = "ZIP archive (*.zip)|*.zip",
                    FileName = $"jupiter-vi-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.zip",
                    InitialDirectory = logsDirectory,
                    DefaultExt = ".zip",
                    AddExtension = true,
                    OverwritePrompt = true
                };
                if (dialog.ShowDialog(this) != true)
                    return;

                // SaveFileDialog already handled the user's overwrite decision.
                // Opening in Create mode truncates that selected file safely.
                using (var output = new FileStream(dialog.FileName, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                using (var archive = new ZipArchive(output, ZipArchiveMode.Create))
                {
                    foreach (var file in files)
                    {
                        ZipArchiveEntry entry = archive.CreateEntry(file.Name, CompressionLevel.Optimal);
                        using Stream entryStream = entry.Open();
                        using var writer = new StreamWriter(entryStream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                        writer.Write(file.Content);
                    }
                }

                txtStatusBar.Text = "Sanitized diagnostics ZIP saved locally. Nothing was uploaded.";
                Log("Sanitized diagnostics archive exported locally.");
            }
            catch (Exception ex)
            {
                txtStatusBar.Text = "Could not export diagnostics.";
                Log($"Diagnostics export failed: {ex.GetType().Name}: {SanitizeDiagnosticContent(ex.Message)}");
                ShowError("Diagnostics Export Failed", "The archive could not be created. Check the diagnostic log for a sanitized error summary.");
            }
        }

        private List<(string Name, string Content)> BuildDiagnosticFiles()
        {
            var summary = new StringBuilder();
            summary.AppendLine("Jupiter-VI diagnostics");
            summary.AppendLine($"Generated (UTC): {DateTime.UtcNow:O}");
            summary.AppendLine($"Launcher version: {GetType().Assembly.GetName().Version?.ToString() ?? "unknown"}");
            summary.AppendLine($"Victory version: {_victoryVersion ?? "unknown"}");
            summary.AppendLine($"Operating system: {_hw?.OsDisplay ?? Environment.OSVersion.ToString()}");
            summary.AppendLine($"CPU: {_hw?.CpuName ?? "unknown"} ({_hw?.LogicalCores ?? Environment.ProcessorCount} logical processors)");
            summary.AppendLine($"CPU vendor: {_hw?.CpuVendor ?? "unknown"}");
            summary.AppendLine($"CPU architecture: {_hw?.CpuArchitecture ?? "unknown"}");
            summary.AppendLine($"GPU: {_hw?.GpuName ?? "unknown"}");
            summary.AppendLine($"GPU vendor ID: 0x{_hw?.GpuVendorId ?? 0:X4}");
            summary.AppendLine($"Dedicated GPU confirmed by D3D12 architecture query: {_hw?.HasDedicatedGpu == true}");
            summary.AppendLine($"Selected GPU adapter LUID: {(_hw?.HasDedicatedGpu == true ? _hw.GpuAdapterLuid.ToString("X16") : "unknown")}");
            summary.AppendLine($"DXGI driver version: {(_hw?.DriverVersion > 0 ? _hw.DriverVersionDisplay : "unavailable")}");
            summary.AppendLine($"D3D12: {(_hw?.D3D12Available == true ? "available" : "unavailable/unknown")}");
            summary.AppendLine($"Shader model: {(_hw?.HighestShaderModel > 0 ? $"{_hw.HighestShaderModel >> 4}.{_hw.HighestShaderModel & 0xF}" : "unknown")}");
            summary.AppendLine($"Wave lanes: {(_hw?.WaveLaneMin > 0 ? $"{_hw.WaveLaneMin}..{_hw.WaveLaneMax}" : "unknown")}");
            summary.AppendLine($"Mesh shader tier: {_hw?.MeshShaderTier ?? 0}");
            if (_hw != null)
            {
                var report = HardwareCompatibility.Assess(_hw);
                summary.AppendLine($"Host graphics assessment: {report.Status} — {report.Summary}");
                foreach (var reason in report.Reasons)
                    summary.AppendLine($"  - {reason}");
            }
            summary.AppendLine($"Dedicated GPU memory (bytes): {_hw?.DedicatedVramBytes ?? 0}");
            summary.AppendLine($"Shared system memory (bytes): {_hw?.SharedSystemBytes ?? 0}");
            summary.AppendLine($"System RAM (bytes): {_hw?.TotalRamBytes ?? 0}");
            summary.AppendLine();
            summary.AppendLine("Title and settings (paths omitted):");
            summary.AppendLine($"Game folder selected: {!string.IsNullOrWhiteSpace(_gameDirPath)}");
            summary.AppendLine($"Folder structure checks: {(_isGameValid ? "passed; compatibility not verified" : "not passed or not run")}");
            summary.AppendLine($"Resolved executable name: {_resolvedGameExeName ?? "unknown"}");
            var profile = HardwareCompatibility.ResolveConsoleProfile(rbSeriesS.IsChecked == true, _fsrDllPath);
            summary.AppendLine($"Selected console profile: {profile.Selected}");
            summary.AppendLine($"Console profile passed to core: {profile.LaunchProfile}{(profile.UsesFallback ? " (fallback: PC FidelityFX DLL unavailable)" : "")}");
            summary.AppendLine($"FidelityFX API runtime status: {_fsrRuntimeStatus}");
            summary.AppendLine($"PC FidelityFX DLL path exists (API compatibility is checked by the core on first use): {(!string.IsNullOrWhiteSpace(_fsrDllPath) && File.Exists(_fsrDllPath) ? "yes" : "no")}");
            summary.AppendLine($"Warm shader cache: {IsChecked(chkWarm)}");
            summary.AppendLine($"Auto-tap A: {IsChecked(chkAutoA)}");
            summary.AppendLine($"Ambient light: {chkOcean.IsChecked == true}");
            summary.AppendLine($"Overlay: {IsChecked(chkOverlay)}");
            summary.AppendLine($"Safe copy: {IsChecked(chkSafeCopy)}");
            summary.AppendLine($"DRED: {IsChecked(chkDred)}");
            summary.AppendLine($"Emulator process state: {(_activeProcess is { HasExited: false } ? $"active (PID {_activeProcess.Id}); title boot not confirmed" : "not active")}");
            summary.AppendLine();
            summary.AppendLine("Compatibility notice: this source revision has not been verified to launch or render GTA VI.");
            summary.AppendLine("Account and store entitlement operations fail closed when no authorized provider is available.");

            var files = new List<(string Name, string Content)>
            {
                ("diagnostics.txt", SanitizeDiagnosticContent(summary.ToString())),
                ("launcher-log.txt", SanitizeDiagnosticContent(txtLog.Text))
            };

            string? crashLog = FindLatestCrashLog();
            if (crashLog is not null)
            {
                string tail = string.Join(Environment.NewLine, File.ReadLines(crashLog).TakeLast(400));
                files.Add(("crash-log-tail.txt", SanitizeDiagnosticContent(tail)));
            }
            else
            {
                files.Add(("crash-log-status.txt", "No Victory crashes.log file was found under the local Victory data directory."));
            }

            return files;
        }

        private static string IsChecked(System.Windows.Controls.Primitives.ToggleButton? control) =>
            control?.IsChecked == true ? "enabled" : "disabled";

        private string? FindLatestCrashLog()
        {
            try
            {
                string dataDirectory = GetVictoryDataDir();
                if (!Directory.Exists(dataDirectory))
                    return null;
                return Directory.EnumerateFiles(dataDirectory, "crashes.log", SearchOption.AllDirectories)
                    .Select(path => new FileInfo(path))
                    .OrderByDescending(file => file.LastWriteTimeUtc)
                    .Select(file => file.FullName)
                    .FirstOrDefault();
            }
            catch
            {
                return null;
            }
        }

        private string SanitizeDiagnosticContent(string content)
        {
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var privatePaths = new[]
            {
                _gameDirPath,
                _fsrDllPath,
                _victoryExePath,
                GetAppDataDir(),
                GetVictoryDataDir(),
                GetVictoryCacheDir(),
                userProfile
            };
            foreach (string? path in privatePaths.Where(path => !string.IsNullOrWhiteSpace(path)))
                content = content.Replace(path!, "[redacted path]", StringComparison.OrdinalIgnoreCase);

            content = UserFolderName.Replace(content, "$1[user]");
            content = BearerCredential.Replace(content, "$1[redacted]");
            content = Regex.Replace(content, @"(?i)\b(password|secret|token|credential|auth|access[_-]?token|api[_-]?key)\s*[:=]\s*[^\s,;]+", "$1=[redacted]");
            content = AbsolutePathLine.Replace(content, "[absolute path redacted]");
            return content;
        }

        private bool ReviewDiagnosticFiles(List<(string Name, string Content)> files)
        {
            var preview = new StringBuilder();
            foreach (var file in files)
            {
                preview.AppendLine($"===== {file.Name} =====");
                preview.AppendLine(file.Content);
            }

            var dialog = new Window
            {
                Title = "Review sanitized diagnostics",
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Width = 900,
                Height = 680,
                MinWidth = 620,
                MinHeight = 420,
                Background = (Brush)FindResource("BgDarkBrush"),
                Foreground = (Brush)FindResource("TextPrimaryBrush"),
                ResizeMode = ResizeMode.CanResize
            };

            var layout = new DockPanel { Margin = new Thickness(16) };
            var notice = new TextBlock
            {
                Text = "Review every file below before saving. Machine-specific paths and credentials are redacted. The archive stays on this PC and is never uploaded.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            };
            DockPanel.SetDock(notice, Dock.Top);
            layout.Children.Add(notice);

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 0, 0)
            };
            var save = new Button { Content = "Save ZIP…", MinWidth = 110, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
            var cancel = new Button { Content = "Cancel", MinWidth = 90, IsCancel = true };
            save.Click += (_, _) => dialog.DialogResult = true;
            cancel.Click += (_, _) => dialog.DialogResult = false;
            buttons.Children.Add(save);
            buttons.Children.Add(cancel);
            DockPanel.SetDock(buttons, Dock.Bottom);
            layout.Children.Add(buttons);

            layout.Children.Add(new TextBox
            {
                Text = preview.ToString(),
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.NoWrap,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = (Brush)FindResource("BgDarkBrush"),
                Foreground = (Brush)FindResource("TextPrimaryBrush")
            });

            dialog.Content = layout;
            return dialog.ShowDialog() == true;
        }
    }
}
