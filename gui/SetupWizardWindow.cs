using System;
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
        private int _step = 1;

        public SetupWizardWindow(
            HardwareInfo hardware,
            Func<string?> currentFolder,
            Action<string> setGameFolder,
            Func<bool> folderChecksPassed,
            Func<string> folderStatus)
        {
            _hardware = hardware;
            _currentFolder = currentFolder;
            _setGameFolder = setGameFolder;
            _folderChecksPassed = folderChecksPassed;
            _folderStatus = folderStatus;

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
                if (_step < 4)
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
                2 => "Select your game installation",
                3 => "Check your PC capabilities",
                _ => "Review setup"
            };
            _stepBody.Text = _step switch
            {
                1 => "This emulator is experimental. GTA VI compatibility has not been verified for this source revision. A successful folder check or emulator process start does not mean the game runs. Use only game installations and development materials you are legally authorized to use.",
                2 => "Choose a locally available game folder. Jupiter-VI checks for expected files and manifest fields only; it does not modify, download, authenticate, or establish ownership of the installation.",
                3 => HardwareSummary(),
                _ => FinalSummary()
            };
            _selectFolderButton.Visibility = _step == 2 ? Visibility.Visible : Visibility.Collapsed;
            _folderSelection.Visibility = _step == 2 ? Visibility.Visible : Visibility.Collapsed;
            _folderSelection.Text = string.IsNullOrWhiteSpace(_currentFolder())
                ? "No folder selected."
                : $"Selected folder: {_currentFolder()}";
            _backButton.Visibility = _step > 1 ? Visibility.Visible : Visibility.Collapsed;
            _backButton.IsEnabled = true;
            _nextButton.Content = _step == 4 ? "Finish setup" : "Next";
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
            var summary = $"CPU: {_hardware.CpuName} ({_hardware.LogicalCores} logical processors)\n" +
                $"GPU: {_hardware.GpuName}\nD3D12: {d3d} · Shader Model: {shader} · Wave lanes: {wave} · Mesh shaders: {mesh}\n" +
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
            return $"{folder}\n\n{_folderStatus()}\n\nNo game files or settings will be downloaded. Finish saves the selected local folder and current launcher options.";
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
