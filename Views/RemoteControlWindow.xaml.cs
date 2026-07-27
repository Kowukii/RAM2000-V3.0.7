using RAM100_PRISM_2.Services;
using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using QRCoder;

namespace RAM100_PRISM_2.Views
{
    public partial class RemoteControlWindow : Window
    {
        private readonly IRemoteControlService _remoteService;
        private readonly DispatcherTimer _refreshTimer;
        private bool _isRunning;

        public RemoteControlWindow(IRemoteControlService remoteService)
        {
            InitializeComponent();
            _remoteService = remoteService;
            _isRunning = _remoteService.IsRunning;

            _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _refreshTimer.Tick += (s, e) => RefreshStatus();
            _refreshTimer.Start();

            RefreshStatus();
        }

                private string _qrUrl;

        private void RefreshStatus()
        {
            _isRunning = _remoteService.IsRunning;
            var url = _remoteService.LocalUrl;
            var error = _remoteService.LastError;

            if (_isRunning)
            {
                StatusDot.Fill = new SolidColorBrush(Color.FromRgb(0x34, 0xc7, 0x59));
                StatusText.Text = string.IsNullOrEmpty(url) ? "Service running" : url;
                StatusText.FontSize = string.IsNullOrEmpty(url) ? 15 : 13;
                UrlText.Text = url;
                UrlText.Visibility = Visibility.Collapsed;
                ToggleButton.Content = "Stop";
                ToggleButton.Background = new SolidColorBrush(Color.FromRgb(0xff, 0x3b, 0x30));
                CopyButton.IsEnabled = true;
                if (_remoteService.IsLikelyHotspot())
                    InfoText.Text = "Hotspot detected. Scan QR or open the URL above on your phone.";
                else
                    InfoText.Text = "⚠ This IP may NOT be a mobile hotspot. Phone may not be able to connect.";

                // Load QR code if URL changed
                if (url != _qrUrl)
                {
                    _qrUrl = url;
                    _ = LoadQrCodeAsync(url);
                }
            }
            else if (!string.IsNullOrEmpty(error))
            {
                StatusDot.Fill = new SolidColorBrush(Color.FromRgb(0xff, 0x3b, 0x30));
                StatusText.Text = "No network";
                StatusText.FontSize = 15;
                UrlText.Visibility = Visibility.Collapsed;
                ToggleButton.Content = "Retry";
                ToggleButton.Background = new SolidColorBrush(Color.FromRgb(0x00, 0x66, 0xcc));
                CopyButton.IsEnabled = false;
                QrImage.Visibility = Visibility.Collapsed;
                InfoText.Text = error;
            }
            else
            {
                StatusDot.Fill = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55));
                StatusText.Text = "Service stopped";
                StatusText.FontSize = 15;
                UrlText.Visibility = Visibility.Collapsed;
                ToggleButton.Content = "Start";
                ToggleButton.Background = new SolidColorBrush(Color.FromRgb(0x00, 0x66, 0xcc));
                CopyButton.IsEnabled = false;
                QrImage.Visibility = Visibility.Collapsed;
                InfoText.Text = "Connect PC to phone hotspot, then click Start.";
            }
        }

        private System.Threading.Tasks.Task LoadQrCodeAsync(string url)
        {
            return System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    using var qrGenerator = new QRCodeGenerator();
                    using var qrData = qrGenerator.CreateQrCode(url, QRCodeGenerator.ECCLevel.Q);
                    var pngQr = new PngByteQRCode(qrData);
                    var bytes = pngQr.GetGraphic(8);
                    Dispatcher.Invoke(() =>
                    {
                        var bmp = new System.Windows.Media.Imaging.BitmapImage();
                        using (var ms = new System.IO.MemoryStream(bytes))
                        {
                            bmp.BeginInit();
                            bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                            bmp.StreamSource = ms;
                            bmp.EndInit();
                        }
                        QrImage.Source = bmp;
                        QrImage.Visibility = Visibility.Visible;
                    });
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine("QR gen failed: " + ex.Message);
                    Dispatcher.Invoke(() => QrImage.Visibility = Visibility.Collapsed);
                }
            });
        }private void ToggleButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_isRunning)
                {
                    _remoteService.Stop();
                }
                else
                {
                    _remoteService.Start();
                }
                RefreshStatus();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error: " + ex.Message, "Remote Control", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void CopyButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var url = _remoteService.LocalUrl;
                if (!string.IsNullOrEmpty(url))
                {
                    Clipboard.SetText(url);
                    var prev = CopyButton.Content.ToString();
                    CopyButton.Content = "Copied!";
                    var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
                    timer.Tick += (s, args) => { CopyButton.Content = prev; timer.Stop(); };
                    timer.Start();
                }
            }
            catch { }
        }

        private void CloseButton_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            _refreshTimer.Stop();
            Close();
        }
    }
}
