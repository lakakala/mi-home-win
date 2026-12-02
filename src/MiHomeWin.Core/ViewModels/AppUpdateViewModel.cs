using CommunityToolkit.Mvvm.ComponentModel;
using MiHomeWin.Core.Models;
using MiHomeWin.Core.Services;

namespace MiHomeWin.Core.ViewModels;

/// <summary>
/// Shared reactive update state for both the MainWindow update badge/dialog
/// and the Settings page update management card.
/// </summary>
public partial class AppUpdateViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;
    private readonly IAppUpdateService _updateService;
    private readonly IUpdatePreferencesStore _preferencesStore;
    private readonly IUpdateInstallerLauncher _launcher;

    private CancellationTokenSource? _downloadCts;
    private bool _preferencesLoaded;
    private bool _startupCheckAttempted;
    private string _skippedVersion = string.Empty;

    public string CurrentVersion => _updateService.CurrentVersion;
    public string Repository => _updateService.Repository;
    public string ReleasesPageUrl => _updateService.ReleasesPageUrl;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChecking))]
    [NotifyPropertyChangedFor(nameof(IsDownloading))]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    [NotifyPropertyChangedFor(nameof(HasAvailableUpdate))]
    [NotifyPropertyChangedFor(nameof(HasVisibleUpdateBanner))]
    private AppUpdateState _state = AppUpdateState.Idle;

    [ObservableProperty]
    private string _statusMessage = "尚未检查更新";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAvailableUpdate))]
    [NotifyPropertyChangedFor(nameof(HasVisibleUpdateBanner))]
    private AppUpdateInfo? _availableUpdate;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVisibleUpdateBanner))]
    private bool _isBannerDismissed;

    [ObservableProperty]
    private double _downloadProgressPercent;

    [ObservableProperty]
    private string _downloadProgressDetail = string.Empty;

    [ObservableProperty]
    private bool _autoCheckOnStartup = true;

    [ObservableProperty]
    private bool _includePrereleases;

    public bool IsChecking => State == AppUpdateState.Checking;
    public bool IsDownloading => State is AppUpdateState.Downloading or AppUpdateState.Verifying;
    public bool IsBusy => IsChecking || IsDownloading || State == AppUpdateState.ReadyToInstall;
    public bool HasAvailableUpdate => AvailableUpdate is not null &&
                                      State is AppUpdateState.UpdateAvailable or AppUpdateState.Downloading
                                          or AppUpdateState.Verifying or AppUpdateState.ReadyToInstall or AppUpdateState.Error;
    public bool HasVisibleUpdateBanner => AvailableUpdate is not null && !IsBannerDismissed;

    public AppUpdateViewModel(
        ShellViewModel shell,
        IAppUpdateService updateService,
        IUpdatePreferencesStore preferencesStore,
        IUpdateInstallerLauncher launcher)
    {
        _shell = shell;
        _updateService = updateService;
        _preferencesStore = preferencesStore;
        _launcher = launcher;
    }

    public async Task LoadPreferencesAsync(CancellationToken cancellationToken = default)
    {
        if (_preferencesLoaded) return;

        var prefs = await _preferencesStore.LoadAsync(cancellationToken).ConfigureAwait(false);
        AutoCheckOnStartup = prefs.AutoCheckOnStartup;
        IncludePrereleases = prefs.IncludePrereleases;
        _skippedVersion = prefs.SkippedVersion;
        _preferencesLoaded = true;
    }

    public async Task SetAutoCheckOnStartupAsync(bool enabled)
    {
        await LoadPreferencesAsync().ConfigureAwait(false);
        AutoCheckOnStartup = enabled;
        await SavePreferencesAsync().ConfigureAwait(false);
    }

    public async Task SetIncludePrereleasesAsync(bool enabled)
    {
        await LoadPreferencesAsync().ConfigureAwait(false);
        IncludePrereleases = enabled;
        await SavePreferencesAsync().ConfigureAwait(false);
    }

    public async Task CheckOnStartupAsync(CancellationToken cancellationToken = default)
    {
        if (_startupCheckAttempted) return;
        _startupCheckAttempted = true;

        await LoadPreferencesAsync(cancellationToken).ConfigureAwait(false);
        if (!AutoCheckOnStartup)
        {
            return;
        }

        await CheckForUpdatesAsync(silent: true, cancellationToken).ConfigureAwait(false);
    }

    public async Task CheckForUpdatesAsync(bool silent = false, CancellationToken cancellationToken = default)
    {
        if (IsBusy) return;

        await LoadPreferencesAsync(cancellationToken).ConfigureAwait(false);
        State = AppUpdateState.Checking;
        StatusMessage = "正在从 GitHub Releases 检查更新...";

        try
        {
            var result = await _updateService.CheckForUpdateAsync(IncludePrereleases, cancellationToken)
                .ConfigureAwait(false);

            if (result.HasUpdate && result.LatestRelease is not null)
            {
                AvailableUpdate = result.LatestRelease;
                var isSkipped = silent &&
                                string.Equals(_skippedVersion, result.LatestRelease.Version, StringComparison.OrdinalIgnoreCase);
                IsBannerDismissed = isSkipped;
                State = AppUpdateState.UpdateAvailable;
                StatusMessage = $"发现新版本 v{result.LatestRelease.Version}";
            }
            else
            {
                AvailableUpdate = null;
                IsBannerDismissed = true;
                State = AppUpdateState.UpToDate;
                StatusMessage = result.Message ?? $"当前已是最新版本 (v{CurrentVersion})";
                if (!silent)
                {
                    _shell.ShowToast(StatusMessage);
                }
            }
        }
        catch (OperationCanceledException)
        {
            State = AvailableUpdate is not null ? AppUpdateState.UpdateAvailable : AppUpdateState.Idle;
            StatusMessage = "已取消检查更新";
        }
        catch (Exception ex)
        {
            if (silent)
            {
                State = AppUpdateState.Idle;
                StatusMessage = "尚未检查更新";
            }
            else
            {
                State = AppUpdateState.Error;
                StatusMessage = $"检查更新失败：{ex.Message}";
            }
        }
    }

    public async Task DownloadAndInstallAsync(Action requestAppExit)
    {
        ArgumentNullException.ThrowIfNull(requestAppExit);
        if (AvailableUpdate is null || IsDownloading) return;

        var targetUpdate = AvailableUpdate;
        var cts = new CancellationTokenSource();
        var oldCts = Interlocked.Exchange(ref _downloadCts, cts);
        oldCts?.Cancel();
        oldCts?.Dispose();

        State = AppUpdateState.Downloading;
        DownloadProgressPercent = 0;
        DownloadProgressDetail = "正在连接下载服务器...";
        StatusMessage = $"正在下载 v{targetUpdate.Version} 安装包...";

        var progress = new Progress<AppUpdateDownloadProgress>(p =>
        {
            if (p.IsVerifying)
            {
                State = AppUpdateState.Verifying;
                DownloadProgressPercent = 100;
                DownloadProgressDetail = "正在校验安装包 SHA256 完整性...";
                StatusMessage = "下载完成，正在进行安全校验...";
            }
            else
            {
                DownloadProgressPercent = p.Percentage;
                DownloadProgressDetail = FormatDownloadDetail(p);
            }
        });

        try
        {
            var installerPath = await _updateService.DownloadInstallerAsync(targetUpdate, progress, cts.Token)
                .ConfigureAwait(false);

            State = AppUpdateState.ReadyToInstall;
            DownloadProgressPercent = 100;
            DownloadProgressDetail = "校验通过，正在启动静默升级安装程序...";
            StatusMessage = $"正在安装 v{targetUpdate.Version}，完成后将自动重启...";

            if (_launcher.TryLaunchInstaller(installerPath, out var errorMessage))
            {
                requestAppExit();
            }
            else
            {
                State = AppUpdateState.UpdateAvailable;
                StatusMessage = errorMessage ?? "已取消安装升级";
                DownloadProgressDetail = string.Empty;
                _shell.ShowToast(StatusMessage);
            }
        }
        catch (OperationCanceledException)
        {
            State = AppUpdateState.UpdateAvailable;
            StatusMessage = "已取消下载更新";
            DownloadProgressPercent = 0;
            DownloadProgressDetail = string.Empty;
        }
        catch (Exception ex)
        {
            State = AppUpdateState.Error;
            StatusMessage = $"下载或校验更新失败：{ex.Message}";
            DownloadProgressDetail = string.Empty;
        }
        finally
        {
            if (ReferenceEquals(_downloadCts, cts))
            {
                Interlocked.CompareExchange(ref _downloadCts, null, cts);
            }
            cts.Dispose();
        }
    }

    public void CancelDownload()
    {
        var cts = Interlocked.Exchange(ref _downloadCts, null);
        if (cts is not null)
        {
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Already completed.
            }
        }
    }

    public async Task SkipAvailableVersionAsync()
    {
        if (AvailableUpdate is null) return;
        await LoadPreferencesAsync().ConfigureAwait(false);
        _skippedVersion = AvailableUpdate.Version;
        IsBannerDismissed = true;
        await SavePreferencesAsync().ConfigureAwait(false);
        _shell.ShowToast($"已忽略版本 v{AvailableUpdate.Version} 的自动提醒");
    }

    public void DismissBanner()
    {
        IsBannerDismissed = true;
    }

    private Task SavePreferencesAsync() =>
        _preferencesStore.SaveAsync(new AppUpdatePreferences
        {
            AutoCheckOnStartup = AutoCheckOnStartup,
            IncludePrereleases = IncludePrereleases,
            SkippedVersion = _skippedVersion
        });

    private static string FormatDownloadDetail(AppUpdateDownloadProgress p)
    {
        var receivedMb = p.BytesReceived / (1024.0 * 1024.0);
        if (p.TotalBytes is > 0)
        {
            var totalMb = p.TotalBytes.Value / (1024.0 * 1024.0);
            return $"{p.Percentage:0}% ({receivedMb:0.0} MB / {totalMb:0.0} MB)";
        }

        return $"已下载 {receivedMb:0.0} MB";
    }
}
