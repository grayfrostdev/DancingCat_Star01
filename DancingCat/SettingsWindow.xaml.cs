using System.Threading.Tasks;
using System.Windows;

namespace DancingCat
{
    public partial class SettingsWindow : Window
    {
        private bool _isInitializing = false;

        public SettingsWindow()
        {
            _isInitializing = true;
            InitializeComponent();

            if (System.Windows.Application.Current.MainWindow is MainWindow mainWindow)
            {
                SensitivitySlider.Value = mainWindow.SpeedSensitivity;
                SizeSlider.Value = mainWindow.CatSize;
                ShowStatusCheckBox.IsChecked = mainWindow.ShowStatusText;
                
                if (mainWindow.SelectedCatType == 1) Cat1Radio.IsChecked = true;
                else if (mainWindow.SelectedCatType == 2) Cat2Radio.IsChecked = true;
                else if (mainWindow.SelectedCatType == 3) Cat3Radio.IsChecked = true;
                else if (mainWindow.SelectedCatType == 4) Cat4Radio.IsChecked = true;
                else if (mainWindow.SelectedCatType == 5) Cat5Radio.IsChecked = true;
                else if (mainWindow.SelectedCatType == 6) Cat6Radio.IsChecked = true;
                
                ReverseRotationCheckBox.IsChecked = mainWindow.ReverseRotation;
                RunOnStartupCheckBox.IsChecked = mainWindow.RunOnStartup;
                EnableObsOverlayCheckBox.IsChecked = mainWindow.EnableObsOverlay;
                HideDesktopCatCheckBox.IsChecked = mainWindow.HideDesktopCat;
                updateObsUrlUi(mainWindow);
            }
            
            _isInitializing = false;
        }

        private void ApplySettings()
        {
            if (_isInitializing) return;

            if (System.Windows.Application.Current.MainWindow is MainWindow mainWindow)
            {
                int catType = 1;
                if (Cat2Radio.IsChecked == true) catType = 2;
                else if (Cat3Radio.IsChecked == true) catType = 3;
                else if (Cat4Radio.IsChecked == true) catType = 4;
                else if (Cat5Radio.IsChecked == true) catType = 5;
                else if (Cat6Radio.IsChecked == true) catType = 6;

                mainWindow.SetSettings(
                    SensitivitySlider.Value,
                    SizeSlider.Value,
                    ShowStatusCheckBox.IsChecked ?? true,
                    catType,
                    ReverseRotationCheckBox.IsChecked ?? false,
                    RunOnStartupCheckBox.IsChecked ?? false,
                    EnableObsOverlayCheckBox.IsChecked ?? false,
                    HideDesktopCatCheckBox.IsChecked ?? false);

                updateObsUrlUi(mainWindow);
            }
        }

        // OBS 오버레이 URL 입력칸과 복사 버튼 상태 갱신
        private void updateObsUrlUi(MainWindow mainWindow)
        {
            bool running = mainWindow.IsObsOverlayRunning;
            ObsUrlTextBox.Text = running ? mainWindow.ObsOverlayUrl : "오버레이 꺼짐";
            ObsUrlTextBox.IsEnabled = running;
            CopyObsUrlButton.IsEnabled = running;
        }

        // OBS 브라우저 소스 URL 클립보드 복사
        private async void CopyObsUrlButton_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(ObsUrlTextBox.Text)) return;

            System.Windows.Clipboard.SetText(ObsUrlTextBox.Text);
            CopyObsUrlButton.Content = "복사됨!";
            await Task.Delay(1500);
            CopyObsUrlButton.Content = "복사";
        }

        private void OnSliderValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            ApplySettings();
        }

        private void OnCheckChanged(object sender, RoutedEventArgs e)
        {
            ApplySettings();
        }

        private void ChangePositionButton_Click(object sender, RoutedEventArgs e)
        {
            if (System.Windows.Application.Current.MainWindow is MainWindow mainWindow)
            {
                mainWindow.EnterMoveMode();
            }
            this.Close(); // 위치 변경 모드에 진입하면 설정 창은 닫습니다.
        }

        // 크기 슬라이더 드래그 시작 → 외곽선 표시
        private void SizeSlider_DragStarted(object sender, System.Windows.Controls.Primitives.DragStartedEventArgs e)
        {
            if (System.Windows.Application.Current.MainWindow is MainWindow mainWindow)
                mainWindow.ShowSizeBorder(true);
        }

        // 크기 슬라이더 드래그 종료 → 외곽선 숨김
        private void SizeSlider_DragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e)
        {
            if (System.Windows.Application.Current.MainWindow is MainWindow mainWindow)
                mainWindow.ShowSizeBorder(false);
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }
    }
}
