using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace JupiterVI
{
    public sealed class SetupWizardWindow : Window
    {
        private readonly HardwareInfo _hardware;
        private readonly Action<string> _setGameFolder;
        private readonly Func<bool> _folderChecksPassed;
        private readonly Func<string> _folderStatus;
        private readonly Func<string?> _currentFolder;
        private readonly TextBlock _stepHeading;
        private readonly TextBlock _stepBody;
        private readonly TextBlock _folderSelection;
        private readonly Button _backButton;
        private readonly Button _nextButton;
        private readonly Button _selectFolderButton;
        private readonly ComboBox _gpuPicker;
        private readonly StackPanel _profilePicker;
        private readonly RadioButton _seriesS;
        private readonly CheckBox _warmCache;
        private readonly Action<ulong> _setGpu;
        private readonly Action<bool> _setSeriesS;
        private readonly Action<bool> _setWarmCache;
        private int _step = 1;

        public SetupWizardWindow(
            HardwareInfo hardware,
            Func<string?> currentFolder,
            Action<string> setGameFolder,
            Func<bool> folderChecksPassed,
            Func<string> folderStatus,
            IReadOnlyList<GpuAdapterInfo> adapters,
            ulong? selectedGpuLuid,
            Action<ulong> setGpu,
            bool seriesS,
            Action<bool> setSeriesS,
            bool warmCache,
            Action<bool> setWarmCache)
        {
            _hardware = hardware;
            _currentFolder = currentFolder;
            _setGameFolder = setGameFolder;
            _folderChecksPassed = folderChecksPassed;
            _folderStatus = folderStatus;
            _setGpu = setGpu;
            _setSeriesS = setSeriesS;
            _setWarmCache = setWarmCache;

            Title = "Jupiter-VI setup wizard";
            Width = 720;
            Height = 500;
            MinWidth = 620;
            MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ResizeMode = ResizeMode.CanResize;
            Background = new SolidColorBrush(Color.FromRgb(16, 20, 27));
            Foreground = new SolidColorBrush(Color.FromRgb(235, 240, 248));

            var root = new DockPanel { Margin = new Thickness(24) };
            var footer = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 16, 0, 0)
            };
            _backButton = MakeButton("Back");
            _backButton.Margin = new Thickness(0, 0, 8, 0);
            _backButton.Click += (_, _) => { _step--; RenderStep(); };
            var cancelButton = MakeButton("Cancel");
            cancelButton.IsCancel = true;
            cancelButton.Margin = new Thickness(0, 0, 8, 0);
            cancelButton.Click += (_, _) => DialogResult = false;
            _nextButton = MakeButton("Next");
            _nextButton.IsDefault = true;
            _nextButton.Click += (_, _) =>
            {
                if (_step < 8)
                {
                    _step++;
                    RenderStep();
                }
                else
                {
                    DialogResult = true;
                }
            };
            footer.Children.Add(_backButton);
            footer.Children.Add(cancelButton);
            footer.Children.Add(_nextButton);
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);

            var body = new StackPanel();
            _stepHeading = new TextBlock
            {
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 4, 0, 14),
                TextWrapping = TextWrapping.Wrap
            };
            body.Children.Add(_stepHeading);
            _stepBody = new TextBlock
            {
                FontSize = 14,
                LineHeight = 22,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(190, 202, 218))
            };
            body.Children.Add(_stepBody);
            _gpuPicker = new ComboBox { MinWidth = 360, Margin = new Thickness(0, 14, 0, 8), ItemsSource = adapters,
                DisplayMemberPath = nameof(GpuAdapterInfo.DisplayName), SelectedValuePath = nameof(GpuAdapterInfo.Luid) };
            _gpuPicker.SelectedValue = selectedGpuLuid;
            _gpuPicker.SelectionChanged += (_, _) => { if (_gpuPicker.SelectedValue is ulong luid) _setGpu(luid); };
            body.Children.Add(_gpuPicker);
            _profilePicker = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 8) };
            var seriesX = new RadioButton { Content = "Series X (4K)", Margin = new Thickness(0, 0, 18, 0), IsChecked = !seriesS };
            _seriesS = new RadioButton { Content = "Series S (720p → 1080p)", IsChecked = seriesS };
            seriesX.Checked += (_, _) => _setSeriesS(false);
            _seriesS.Checked += (_, _) => _setSeriesS(true);
            _profilePicker.Children.Add(seriesX);
            _profilePicker.Children.Add(_seriesS);
            body.Children.Add(_profilePicker);
            _warmCache = new CheckBox { Content = "Warm shaders before launch (can take several minutes)", IsChecked = warmCache, Margin = new Thickness(0, 14, 0, 8) };
            _warmCache.Checked += (_, _) => _setWarmCache(true);
            _warmCache.Unchecked += (_, _) => _setWarmCache(false);
            body.Children.Add(_warmCache);
            _selectFolderButton = MakeButton("Select game folder…");
            _selectFolderButton.HorizontalAlignment = HorizontalAlignment.Left;
            _selectFolderButton.Margin = new Thickness(0, 18, 0, 10);
            _selectFolderButton.Click += SelectGameFolder_Click;
            _folderSelection = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(65, 205, 142))
            };
            body.Children.Add(_selectFolderButton);
            body.Children.Add(_folderSelection);
            root.Children.Add(body);
            Content = root;

            RenderStep();
        }

        private void RenderStep()
        {
            _stepHeading.Text = _step switch
            {
                1 => "Welcome to Jupiter-VI",
                2 => "Check your PC capabilities",
                3 => "Select a dedicated GPU",
                4 => "Select your game installation",
                5 => "Review folder validation",
                6 => "Choose a console profile",
                7 => "Optional dependencies",
                _ => "Shader preparation and readiness"
            };
            _stepBody.Text = _step switch
            {
                1 => "Jupiter-VI is an experimental Windows emulator frontend. GTA VI compatibility has not been verified to launch successfully. This guided setup configures local options; it cannot prove that a title will boot.",
                2 => HardwareSummary(),
                3 => "Choose the high-performance dedicated GPU the core should use. The exact DXGI adapter LUID is saved and passed to the core. Integrated and software adapters are visible for diagnosis but cannot run the emulator.",
                4 => "Choose a locally available game folder you are legally authorized to use. Jupiter-VI checks expected files only; it does not modify, download, authenticate, or establish ownership of the installation.",
                5 => _folderChecksPassed() ? $"Expected files were detected. This is not proof that the game runs.\n\n{_folderStatus()}" : $"No complete folder check has passed. This does not prevent finishing setup.\n\n{_folderStatus()}",
                6 => "Console profile changes title-reported settings. Series S uses the selected profile only when a compatible external PC FidelityFX API DLL exists. A lower profile does not add missing GPU features.",
                7 => "The FidelityFX DLL is optional and is not distributed with Jupiter-VI. Select only a DLL obtained from a trusted PC software source. You can skip this step; Series X fallback applies when the dependency is missing.",
                _ => FinalSummary()
            };
            _gpuPicker.Visibility = _step == 3 ? Visibility.Visible : Visibility.Collapsed;
            _profilePicker.Visibility = _step == 6 ? Visibility.Visible : Visibility.Collapsed;
            _warmCache.Visibility = _step == 8 ? Visibility.Visible : Visibility.Collapsed;
            _selectFolderButton.Visibility = _step == 4 ? Visibility.Visible : Visibility.Collapsed;
            _folderSelection.Visibility = _step == 4 ? Visibility.Visible : Visibility.Collapsed;
            _folderSelection.Text = string.IsNullOrWhiteSpace(_currentFolder())
                ? "No folder selected."
                : $"Selected folder: {_currentFolder()}";
            _backButton.Visibility = _step > 1 ? Visibility.Visible : Visibility.Collapsed;
            _backButton.IsEnabled = true;
            _nextButton.Content = _step == 8 ? "Finish setup" : "Next";
        }

        private string HardwareSummary()
        {
            string d3d = _hardware.D3D12Available ? "available" : "unavailable";
            string shader = _hardware.HighestShaderModel > 0
                ? $"{_hardware.HighestShaderModel >> 4}.{_hardware.HighestShaderModel & 0xF}"
                : "unknown";
            string wave = _hardware.WaveLaneMax > 0
                ? $"{_hardware.WaveLaneMin}..{_hardware.WaveLaneMax}"
                : "unknown";
            string mesh = _hardware.MeshShaderTier > 0 ? "present" : "not detected";
            var summary = $"CPU: {_hardware.CpuName} · {_hardware.CpuVendor} ({_hardware.LogicalCores} logical processors)\n" +
                $"GPU: {_hardware.GpuName} · vendor 0x{_hardware.GpuVendorId:X4} · {(_hardware.HasDedicatedGpu ? "dedicated" : "integrated/shared or unconfirmed")} · {_hardware.DedicatedVramBytes / (1024.0 * 1024 * 1024):F1} GB dedicated VRAM\n" +
                $"D3D12: {d3d} · Shader Model: {shader} · Wave lanes: {wave} · Mesh shaders: {mesh}\n" +
                $"System RAM: {_hardware.TotalRamBytes / (1024.0 * 1024 * 1024):F1} GB\n\n";

            if (_hardware.WaveLaneMax > 0 && _hardware.WaveLaneMax < 32 || _hardware.MeshShaderTier == 0)
                summary += "This host lacks GPU capabilities required by important current emulator paths. A lower console profile does not add those features. Full title rendering is not expected to work on this host.";
            else
                summary += "Hardware detection is not a compatibility guarantee. Title-specific requirements and emulator implementation limits can still prevent execution.";
            return summary;
        }

        private string FinalSummary()
        {
            string folder = _folderChecksPassed()
                ? "Expected folder files were found; title compatibility remains unverified."
                : "No complete folder check has passed. You can still finish setup and select a folder later.";
            return $"{folder}\n\n{_folderStatus()}\n\nGPU: {_hardware.GpuName}\nProfile: {(_seriesS.IsChecked == true ? "Series S (may fall back to Series X)" : "Series X")}\nShader warming: {(_warmCache.IsChecked == true ? "enabled" : "disabled")}\n\nFinish saves the selected local folder and launcher options.";
        }

        private void SelectGameFolder_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFolderDialog
            {
                Title = "Select a legally obtained Xbox title installation",
                Multiselect = false
            };
            string? current = _currentFolder();
            if (!string.IsNullOrWhiteSpace(current) && System.IO.Directory.Exists(current))
                dialog.InitialDirectory = current;
            if (dialog.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
            {
                _setGameFolder(dialog.FolderName);
                RenderStep();
            }
        }

        private static Button MakeButton(string text) => new()
        {
            Content = text,
            Padding = new Thickness(14, 8, 14, 8),
            MinWidth = 84,
            Background = new SolidColorBrush(Color.FromRgb(36, 47, 62)),
            Foreground = new SolidColorBrush(Color.FromRgb(235, 240, 248)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(68, 83, 103))
        };
    }
}
