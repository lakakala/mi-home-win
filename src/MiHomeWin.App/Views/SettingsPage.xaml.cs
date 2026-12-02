using System.ComponentModel;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using MiHomeWin.Core.Models;
using MiHomeWin.Core.ViewModels;

namespace MiHomeWin.App.Views;

public sealed partial class SettingsPage : Page
{
    public SettingsViewModel Vm { get; } = App.ShellVm.SettingsVm;
    private bool _isInitializing = true;

    public SettingsPage()
    {
        InitializeComponent();
        Loaded += SettingsPage_Loaded;
        Unloaded += SettingsPage_Unloaded;
    }

    private async void SettingsPage_Loaded(object sender, RoutedEventArgs e)
    {
        Vm.Shell.VisualPreferencesChanged += Shell_VisualPreferencesChanged;
        Vm.Shell.HomeDatasetChanged += Shell_HomeDatasetChanged;
        Vm.Shell.PropertyChanged += Shell_PropertyChanged;
        Vm.Shell.UpdateVm.PropertyChanged += UpdateVm_PropertyChanged;
        ActualThemeChanged += SettingsPage_ActualThemeChanged;
        await Vm.Shell.UpdateVm.LoadPreferencesAsync();
        SyncUiState();
    }

    private void SettingsPage_Unloaded(object sender, RoutedEventArgs e)
    {
        Vm.Shell.VisualPreferencesChanged -= Shell_VisualPreferencesChanged;
        Vm.Shell.HomeDatasetChanged -= Shell_HomeDatasetChanged;
        Vm.Shell.PropertyChanged -= Shell_PropertyChanged;
        Vm.Shell.UpdateVm.PropertyChanged -= UpdateVm_PropertyChanged;
        ActualThemeChanged -= SettingsPage_ActualThemeChanged;
    }

    private void UpdateVm_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (IsLoaded) DispatcherQueue.TryEnqueue(SyncUpdateState);
    }

    private void SettingsPage_ActualThemeChanged(FrameworkElement sender, object args)
    {
        if (IsLoaded) SyncUiState();
    }

    private void Shell_VisualPreferencesChanged(object? sender, EventArgs e)
    {
        if (IsLoaded) DispatcherQueue.TryEnqueue(SyncUiState);
    }

    private void Shell_HomeDatasetChanged(object? sender, EventArgs e)
    {
        if (IsLoaded) DispatcherQueue.TryEnqueue(SyncUiState);
    }

    private void Shell_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (IsLoaded && e.PropertyName is nameof(ShellViewModel.IsBusySyncing)
            or nameof(ShellViewModel.LastSyncText)
            or nameof(ShellViewModel.CloudUserId))
        {
            DispatcherQueue.TryEnqueue(SyncUiState);
        }
    }

    private void SyncUiState()
    {
        _isInitializing = true;
        try
        {
            AccountUidText.Text = string.IsNullOrEmpty(Vm.Shell.CloudUserId)
                ? "未登录"
                : $"小米账号 UID：{Vm.Shell.CloudUserId} · 服务器区域 {Vm.Shell.CloudCountry.ToUpperInvariant()}";
            AccountSyncMetaText.Text = $"上次云端同步：{Vm.Shell.LastSyncText} · 凭据已使用 Windows DPAPI 加密保护";
            SyncCloudBtn.IsEnabled = !Vm.Shell.IsBusySyncing;
            SyncCloudBtnText.Text = Vm.Shell.IsBusySyncing ? "正在同步..." : "立即同步云端设备";

            SettingsHomeCombo.ItemsSource = Vm.Shell.Homes.ToList();
            SettingsHomeCombo.SelectedItem = Vm.Shell.SelectedHome;
            CurrentHomeAddressText.Text = Vm.Shell.SelectedHome?.AddressHint ?? string.Empty;

            StyleTogglePill(ThemeLightBtn, Vm.Shell.ThemePreference == AppThemePreference.Light);
            StyleTogglePill(ThemeDarkBtn, Vm.Shell.ThemePreference == AppThemePreference.Dark);
            StyleTogglePill(ThemeSystemBtn, Vm.Shell.ThemePreference == AppThemePreference.System);

            StyleTogglePill(DensityComfortBtn, Vm.Shell.CardDensity == CardDensityPreference.Comfortable);
            StyleTogglePill(DensityCompactBtn, Vm.Shell.CardDensity == CardDensityPreference.Compact);

            var tag = Vm.Shell.BackdropPreference.ToString();
            for (var i = 0; i < BackdropCombo.Items.Count; i++)
            {
                if (BackdropCombo.Items[i] is ComboBoxItem item && item.Tag as string == tag)
                {
                    BackdropCombo.SelectedIndex = i;
                    break;
                }
            }

            SyncUpdateStateCore();
        }
        finally
        {
            _isInitializing = false;
        }
    }

    private void SyncUpdateState()
    {
        _isInitializing = true;
        try
        {
            SyncUpdateStateCore();
        }
        finally
        {
            _isInitializing = false;
        }
    }

    private void SyncUpdateStateCore()
    {
        var upd = Vm.Shell.UpdateVm;
        CurrentVersionBadgeText.Text = $"当前版本 v{upd.CurrentVersion}";
        UpdateStatusText.Text = upd.StatusMessage;
        UpdateSourceMetaText.Text = $"更新源：GitHub Releases ({upd.Repository}) · 下载前自动校验 SHA256";

        AutoCheckUpdateToggle.IsOn = upd.AutoCheckOnStartup;
        IncludePrereleaseToggle.IsOn = upd.IncludePrereleases;

        CheckUpdateBtn.IsEnabled = !upd.IsBusy;
        CheckUpdateBtnText.Text = upd.IsChecking ? "正在检查..." : "检查更新";

        var hasUpdate = upd.AvailableUpdate is not null;
        if (hasUpdate && upd.AvailableUpdate is { } release)
        {
            var sizeStr = release.InstallerSizeBytes > 0
                ? $" · {release.InstallerSizeBytes / (1024.0 * 1024.0):0.0} MB"
                : string.Empty;
            var dateStr = release.PublishedAt is not null
                ? $" · 发布于 {release.PublishedAt.Value.ToLocalTime():yyyy-MM-dd}"
                : string.Empty;
            UpdateReleaseHeaderText.Text = $"{release.ReleaseName}（v{release.Version}{sizeStr}{dateStr}）";
            UpdateReleaseNotesText.Text = string.IsNullOrWhiteSpace(release.ReleaseNotes)
                ? "升级完成后将自动重启，您的登录凭据与本地缓存将自动保留。"
                : release.ReleaseNotes;
            UpdateReleaseNotesPanel.Visibility = Visibility.Visible;
            DownloadUpdateBtnText.Text = $"下载并安装 v{release.Version}";
        }
        else
        {
            UpdateReleaseNotesPanel.Visibility = Visibility.Collapsed;
        }

        DownloadUpdateBtn.Visibility = hasUpdate && !upd.IsDownloading && upd.State != AppUpdateState.ReadyToInstall
            ? Visibility.Visible
            : Visibility.Collapsed;
        DownloadUpdateBtn.IsEnabled = !upd.IsBusy;

        CancelUpdateBtn.Visibility = upd.IsDownloading ? Visibility.Visible : Visibility.Collapsed;

        UpdateProgressPanel.Visibility = upd.IsDownloading || upd.State == AppUpdateState.ReadyToInstall
            ? Visibility.Visible
            : Visibility.Collapsed;
        UpdateProgressBar.IsIndeterminate = upd.State == AppUpdateState.Verifying;
        UpdateProgressBar.Value = upd.DownloadProgressPercent;
        UpdateProgressDetailText.Text = upd.DownloadProgressDetail;
    }

    private void StyleTogglePill(Button btn, bool active)
    {
        if (active)
        {
            btn.Background = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiBrandBrush");
            btn.Foreground = new SolidColorBrush(Colors.White);
            btn.BorderThickness = new Thickness(0);
        }
        else
        {
            btn.Background = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiSubtleSurfaceBrush");
            btn.Foreground = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiTextSecondaryBrush");
            btn.BorderThickness = new Thickness(0);
        }
    }

    private async void SettingsHomeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (SettingsHomeCombo.SelectedItem is SmartHome home)
        {
            await Vm.Shell.SwitchHomeByIdAsync(home.Id);
            CurrentHomeAddressText.Text = home.AddressHint;
        }
    }

    private void ThemeLight_Click(object sender, RoutedEventArgs e) => Vm.Shell.ThemePreference = AppThemePreference.Light;
    private void ThemeDark_Click(object sender, RoutedEventArgs e) => Vm.Shell.ThemePreference = AppThemePreference.Dark;
    private void ThemeSystem_Click(object sender, RoutedEventArgs e) => Vm.Shell.ThemePreference = AppThemePreference.System;

    private void DensityComfort_Click(object sender, RoutedEventArgs e)
    {
        Vm.Shell.CardDensity = CardDensityPreference.Comfortable;
        Vm.Shell.ShowToast("卡片密度已切换为「舒适 (iPad 标准)」");
    }

    private void DensityCompact_Click(object sender, RoutedEventArgs e)
    {
        Vm.Shell.CardDensity = CardDensityPreference.Compact;
        Vm.Shell.ShowToast("卡片密度已切换为「紧凑 (高密度)」");
    }

    private void BackdropCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (BackdropCombo.SelectedItem is ComboBoxItem item &&
            item.Tag is string tag &&
            Enum.TryParse<BackdropPreference>(tag, out var pref))
        {
            Vm.Shell.BackdropPreference = pref;
        }
    }

    private async void SyncCloud_Click(object sender, RoutedEventArgs e)
    {
        await Vm.SyncCloudNowAsync();
    }

    private async void SignOut_Click(object sender, RoutedEventArgs e)
    {
        await Vm.SignOutAsync();
    }

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        await Vm.Shell.UpdateVm.CheckForUpdatesAsync(silent: false);
    }

    private async void DownloadUpdate_Click(object sender, RoutedEventArgs e)
    {
        await Vm.Shell.UpdateVm.DownloadAndInstallAsync(App.RequestGracefulExit);
    }

    private void CancelUpdate_Click(object sender, RoutedEventArgs e)
    {
        Vm.Shell.UpdateVm.CancelDownload();
    }

    private async void OpenReleases_Click(object sender, RoutedEventArgs e)
    {
        var url = Vm.Shell.UpdateVm.AvailableUpdate?.ReleasePageUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            url = Vm.Shell.UpdateVm.ReleasesPageUrl;
        }

        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            await Windows.System.Launcher.LaunchUriAsync(uri);
        }
    }

    private async void AutoCheckUpdateToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        await Vm.Shell.UpdateVm.SetAutoCheckOnStartupAsync(AutoCheckUpdateToggle.IsOn);
    }

    private async void IncludePrereleaseToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        await Vm.Shell.UpdateVm.SetIncludePrereleasesAsync(IncludePrereleaseToggle.IsOn);
    }
}
