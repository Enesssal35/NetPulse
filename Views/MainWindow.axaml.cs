using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using NetPulse.Models;
using NetPulse.Services;

namespace NetPulse.Views;

public partial class MainWindow : Window
{
    private readonly SpeedTestService _speedTestService = new();
    private readonly HistoryService _historyService = new();
    private readonly List<SpeedTestRecord> _history;

    private CancellationTokenSource? _cts;
    private NetworkInfo _networkInfo = new("—", "", "", "Bilinmiyor", "Cloudflare Edge");
    private SpeedTestRecord? _lastRecord;
    private bool _isRunning;

    private double _targetGaugeValue;
    private double _displayedGaugeValue;
    private readonly DispatcherTimer _animTimer;

    public MainWindow()
    {
        InitializeComponent();
        _history = _historyService.Load();
        RenderHistory();

        _animTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(33)
        };
        _animTimer.Tick += (_, _) =>
        {
            double diff = _targetGaugeValue - _displayedGaugeValue;
            if (Math.Abs(diff) < 0.05)
                _displayedGaugeValue = _targetGaugeValue;
            else
                _displayedGaugeValue += diff * 0.18;

            Gauge.Value = _displayedGaugeValue;
        };
        _animTimer.Start();

        Opened += async (_, _) => await LoadNetworkInfoAsync();
        Closed += (_, _) =>
        {
            _animTimer.Stop();
            _cts?.Cancel();
            _cts?.Dispose();
            _speedTestService.Dispose();
        };
    }

    private async Task LoadNetworkInfoAsync()
    {
        try
        {
            _networkInfo = await _speedTestService.GetNetworkInfoAsync(CancellationToken.None);
            string city = string.IsNullOrWhiteSpace(_networkInfo.City) ? "" : $", {_networkInfo.City}";
            ConnectionMetaText.Text = $"{_networkInfo.ServerLabel}  •  {_networkInfo.Isp}{city}";
        }
        catch
        {
            ConnectionMetaText.Text = "Cloudflare Edge";
        }
    }

    private async void OnStartStopClick(object? sender, RoutedEventArgs e)
    {
        if (_isRunning)
        {
            _cts?.Cancel();
            return;
        }

        await RunTestAsync();
    }

    private async Task RunTestAsync()
    {
        _isRunning = true;
        _cts?.Dispose();
        _cts = new CancellationTokenSource();

        StartStopButton.Content = "Durdur";
        StartStopButton.Classes.Remove("action");
        StartStopButton.Classes.Add("stop");
        CopyButton.IsEnabled = false;

        PingValueText.Text = "—";
        JitterValueText.Text = "—";
        DownloadValueText.Text = "—";
        UploadValueText.Text = "—";
        PhaseProgressBar.Value = 0;
        _targetGaugeValue = 0;
        Gauge.Progress = 0;
        Chart.Reset();

        var progress = new Progress<SpeedProgress>(UpdateUiProgress);

        try
        {
            await LoadNetworkInfoAsync();
            var record = await _speedTestService.RunFullTestAsync(_networkInfo, progress, _cts.Token);
            _lastRecord = record;

            _history.Insert(0, record);
            _historyService.Save(_history);
            RenderHistory();

            PingValueText.Text = $"{record.PingMs:F0}";
            JitterValueText.Text = $"{record.JitterMs:F1}";
            DownloadValueText.Text = $"{record.DownloadMbps:F1}";
            UploadValueText.Text = $"{record.UploadMbps:F1}";

            _targetGaugeValue = record.DownloadMbps;
            Gauge.Phase = TestPhase.Completed;
            Gauge.Subtitle = "Tamamlandı";
            Gauge.Progress = 1;
            PhaseProgressBar.Value = 1;
            PhaseProgressBar.Foreground = new SolidColorBrush(Color.Parse("#3B82F6"));

            StatusMessageText.Text = $"Ölçüm tamamlandı  •  İndirme {record.DownloadMbps:F1} Mbps  •  Yükleme {record.UploadMbps:F1} Mbps";
            CopyButton.IsEnabled = true;
        }
        catch (OperationCanceledException)
        {
            _targetGaugeValue = 0;
            Gauge.Phase = TestPhase.Cancelled;
            Gauge.Subtitle = "Durduruldu";
            Gauge.Progress = 0;
            PhaseProgressBar.Value = 0;
            StatusMessageText.Text = "Test durduruldu.";
        }
        catch (Exception ex)
        {
            _targetGaugeValue = 0;
            Gauge.Phase = TestPhase.Error;
            Gauge.Subtitle = "Hata";
            Gauge.Progress = 0;
            PhaseProgressBar.Value = 0;
            StatusMessageText.Text = $"Bağlantı hatası: {ex.Message}";
        }
        finally
        {
            _isRunning = false;
            StartStopButton.Content = _lastRecord is null ? "Testi Başlat" : "Tekrar Test Et";
            StartStopButton.Classes.Remove("stop");
            StartStopButton.Classes.Add("action");
        }
    }

    private void UpdateUiProgress(SpeedProgress p)
    {
        Gauge.Phase = p.Phase;
        Gauge.Progress = p.PhaseProgress;
        PhaseProgressBar.Value = p.PhaseProgress;
        StatusMessageText.Text = p.StatusText;

        if (p.PingMs > 0)
        {
            PingValueText.Text = $"{p.PingMs:F0}";
            JitterValueText.Text = $"{p.JitterMs:F1}";
        }

        switch (p.Phase)
        {
            case TestPhase.Ping:
                _targetGaugeValue = 0;
                Gauge.Subtitle = "Ping ölçülüyor";
                PhaseProgressBar.Foreground = new SolidColorBrush(Color.Parse("#EAB308"));
                break;

            case TestPhase.Download:
                _targetGaugeValue = p.CurrentMbps;
                Gauge.Subtitle = "Download";
                PhaseProgressBar.Foreground = new SolidColorBrush(Color.Parse("#3B82F6"));
                if (p.DownloadMbps.HasValue)
                {
                    DownloadValueText.Text = $"{p.DownloadMbps.Value:F1}";
                    Chart.AddDownloadSample(p.DownloadMbps.Value);
                }
                break;

            case TestPhase.Upload:
                _targetGaugeValue = p.CurrentMbps;
                Gauge.Subtitle = "Upload";
                PhaseProgressBar.Foreground = new SolidColorBrush(Color.Parse("#22C55E"));
                if (p.DownloadMbps.HasValue)
                    DownloadValueText.Text = $"{p.DownloadMbps.Value:F1}";
                if (p.UploadMbps.HasValue)
                {
                    UploadValueText.Text = $"{p.UploadMbps.Value:F1}";
                    Chart.AddUploadSample(p.UploadMbps.Value);
                }
                break;
        }
    }

    private void RenderHistory()
    {
        HistoryPanel.Children.Clear();

        if (_history.Count == 0)
        {
            HistoryPanel.Children.Add(new TextBlock
            {
                Text = "Henüz kayıtlı ölçüm yok.",
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.Parse("#52525B")),
                Margin = new Thickness(0, 8, 0, 0)
            });
            return;
        }

        foreach (var item in _history.Take(10))
        {
            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto")
            };

            row.Children.Add(new TextBlock
            {
                Text = item.FormattedTime,
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.Parse("#71717A")),
                VerticalAlignment = VerticalAlignment.Center
            });

            var pingText = new TextBlock
            {
                Text = $"{item.PingMs:F0} ms",
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.Parse("#A1A1AA")),
                Margin = new Thickness(12, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(pingText, 1);
            row.Children.Add(pingText);

            var downText = new TextBlock
            {
                Text = $"↓ {item.DownloadMbps:F1}",
                FontSize = 11.5,
                FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(Color.Parse("#60A5FA")),
                Margin = new Thickness(12, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(downText, 2);
            row.Children.Add(downText);

            var upText = new TextBlock
            {
                Text = $"↑ {item.UploadMbps:F1}",
                FontSize = 11.5,
                FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(Color.Parse("#4ADE80")),
                Margin = new Thickness(12, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(upText, 3);
            row.Children.Add(upText);

            HistoryPanel.Children.Add(new Border
            {
                BorderBrush = new SolidColorBrush(Color.Parse("#27272A")),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(2, 7),
                Child = row
            });
        }
    }

    private void OnClearHistoryClick(object? sender, RoutedEventArgs e)
    {
        _history.Clear();
        _historyService.Clear();
        RenderHistory();
    }

    private async void OnCopyResultClick(object? sender, RoutedEventArgs e)
    {
        if (_lastRecord is null) return;

        string summary =
            $"NetPulse ({_lastRecord.FormattedTime})\n" +
            $"Ping: {_lastRecord.PingMs:F0} ms | Jitter: {_lastRecord.JitterMs:F1} ms\n" +
            $"Download: {_lastRecord.DownloadMbps:F1} Mbps\n" +
            $"Upload: {_lastRecord.UploadMbps:F1} Mbps\n" +
            $"Sunucu: {_lastRecord.ServerLabel} ({_lastRecord.Isp})";

        if (Clipboard is not null)
        {
            await Clipboard.SetTextAsync(summary);
            CopyButton.Content = "Kopyalandı";
            await Task.Delay(1600);
            CopyButton.Content = "Sonucu Kopyala";
        }
    }
}
