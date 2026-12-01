using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MiHomeWin.App.Helpers;
using MiHomeWin.Protocol.Cloud;
using Windows.ApplicationModel.DataTransfer;

namespace MiHomeWin.App.Controls;

public sealed partial class QrLoginView : UserControl
{
    private sealed record RegionItem(string Code, string Label)
    {
        public override string ToString() => Label;
    }

    private CancellationTokenSource? _flowCts;
    private readonly DispatcherTimer _countdownTimer;
    private DateTimeOffset _expiresAt;
    private string _currentLoginUrl = string.Empty;
    private bool _isInitializingCombo = true;
    private bool _isActive;

    public event EventHandler<MiCloudCredentials>? LoginConfirmed;

    public QrLoginView()
    {
        InitializeComponent();

        _countdownTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _countdownTimer.Tick += CountdownTimer_Tick;

        foreach (var (code, displayName) in MiCloudRegion.SupportedRegions)
        {
            RegionCombo.Items.Add(new RegionItem(code, displayName));
        }
        RegionCombo.SelectedIndex = 0;
        _isInitializingCombo = false;

        Unloaded += (_, _) => StopLoginFlow();
    }

    public void SetErrorMessage(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            ErrorBanner.Visibility = Visibility.Collapsed;
            ErrorBannerText.Text = string.Empty;
        }
        else
        {
            ErrorBannerText.Text = message;
            ErrorBanner.Visibility = Visibility.Visible;
        }
    }

    public void ActivateLoginFlow()
    {
        if (_isActive) return;
        _isActive = true;
        _ = StartLoginFlowAsync();
    }

    public void StopLoginFlow()
    {
        _isActive = false;
        _countdownTimer.Stop();
        var old = Interlocked.Exchange(ref _flowCts, null);
        if (old is not null)
        {
            old.Cancel();
            old.Dispose();
        }
    }

    private string SelectedCountry =>
        (RegionCombo.SelectedItem as RegionItem)?.Code ?? MiCloudRegion.China;

    private async Task StartLoginFlowAsync()
    {
        var previous = Interlocked.Exchange(ref _flowCts, new CancellationTokenSource());
        if (previous is not null)
        {
            previous.Cancel();
            previous.Dispose();
        }

        var cts = _flowCts;
        if (cts is null) return;
        var ct = cts.Token;

        _countdownTimer.Stop();
        _currentLoginUrl = string.Empty;
        CopyLinkBtn.IsEnabled = false;
        QrImage.Source = null;
        QrImage.Visibility = Visibility.Collapsed;
        ExpiredOverlay.Visibility = Visibility.Collapsed;
        LoadingOverlay.Visibility = Visibility.Visible;
        LoadingOverlayText.Text = "正在获取米家登录二维码...";
        StatusText.Text = "正在连接小米账号服务器...";
        CountdownText.Text = string.Empty;

        try
        {
            using var session = await MiQrLoginSession.BeginAsync(SelectedCountry, cancellationToken: ct);
            if (ct.IsCancellationRequested) return;

            LoadingOverlayText.Text = "正在加载二维码图片...";
            var qrImageBytes = await session.DownloadQrImageAsync(ct);
            if (ct.IsCancellationRequested) return;

            var qrBitmap = await QrBitmapHelper.CreateBitmapFromBytesAsync(qrImageBytes);
            if (ct.IsCancellationRequested) return;

            _currentLoginUrl = session.LoginUrl;
            QrImage.Source = qrBitmap;
            QrImage.Visibility = Visibility.Visible;
            LoadingOverlay.Visibility = Visibility.Collapsed;
            CopyLinkBtn.IsEnabled = !string.IsNullOrWhiteSpace(_currentLoginUrl);

            _expiresAt = DateTimeOffset.Now.AddSeconds(session.TimeoutSeconds);
            UpdateCountdownLabel();
            _countdownTimer.Start();
            StatusText.Text = "请使用手机米家 App 扫码并点击确认";

            while (!ct.IsCancellationRequested)
            {
                var status = await session.PollAsync(TimeSpan.FromSeconds(session.TimeoutSeconds), ct);
                if (ct.IsCancellationRequested) return;

                switch (status)
                {
                    case QrLoginStatus.Confirmed:
                        _countdownTimer.Stop();
                        LoadingOverlayText.Text = "扫码成功，正在同步云端家庭...";
                        LoadingOverlay.Visibility = Visibility.Visible;
                        StatusText.Text = $"已验证小米账号 (UID {session.Credentials.UserId})";
                        CountdownText.Text = "正在拉取设备列表与状态...";
                        LoginConfirmed?.Invoke(this, session.Credentials);
                        return;

                    case QrLoginStatus.Waiting:
                        if (DateTimeOffset.Now >= _expiresAt)
                        {
                            ShowExpiredState("二维码已超时，请点击刷新");
                            return;
                        }
                        continue;

                    case QrLoginStatus.Expired:
                        ShowExpiredState("二维码已过期或被取消");
                        return;

                    case QrLoginStatus.Cancelled:
                        return;

                    case QrLoginStatus.Error:
                        ShowExpiredState("扫码状态轮询失败，请重试");
                        return;
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Cancelled due to refresh, region switch, or unload.
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested)
            {
                ShowExpiredState("获取二维码失败");
                SetErrorMessage($"连接小米账号服务失败：{ex.Message}");
            }
        }
    }

    private void ShowExpiredState(string message)
    {
        _countdownTimer.Stop();
        LoadingOverlay.Visibility = Visibility.Collapsed;
        ExpiredOverlayText.Text = message;
        ExpiredOverlay.Visibility = Visibility.Visible;
        StatusText.Text = message;
        CountdownText.Text = string.Empty;
    }

    private void CountdownTimer_Tick(object? sender, object e)
    {
        UpdateCountdownLabel();
    }

    private void UpdateCountdownLabel()
    {
        var remaining = _expiresAt - DateTimeOffset.Now;
        if (remaining <= TimeSpan.Zero)
        {
            _countdownTimer.Stop();
            CountdownText.Text = "二维码已过期";
            return;
        }

        CountdownText.Text = $"二维码有效剩余 {(int)remaining.TotalMinutes:D2}:{remaining.Seconds:D2}";
    }

    private void RegionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializingCombo || !_isActive) return;
        SetErrorMessage(null);
        _ = StartLoginFlowAsync();
    }

    private void RefreshQr_Click(object sender, RoutedEventArgs e)
    {
        SetErrorMessage(null);
        _isActive = true;
        _ = StartLoginFlowAsync();
    }

    private void CopyLink_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_currentLoginUrl)) return;
        var pkg = new DataPackage();
        pkg.SetText(_currentLoginUrl);
        Clipboard.SetContent(pkg);
        StatusText.Text = "已复制登录链接到剪贴板，可在手机浏览器打开确认";
    }
}
