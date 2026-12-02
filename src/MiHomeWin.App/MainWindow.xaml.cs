using System.ComponentModel;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using MiHomeWin.App.Views;
using MiHomeWin.Core.Models;
using MiHomeWin.Core.ViewModels;
using MiHomeWin.Protocol.Cloud;
using Windows.Graphics;
using Windows.UI;

namespace MiHomeWin.App;

public sealed partial class MainWindow : Window
{
    private readonly ShellViewModel _shell = App.ShellVm;
    private readonly DispatcherTimer _toastTimer;
    private bool _isUpdatingHomeCombo;

    public MainWindow()
    {
        InitializeComponent();

        ConfigureWindowChrome();

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2600) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            ToastBanner.Visibility = Visibility.Collapsed;
        };

        ApplyVisualPreferences();
        UpdateAuthVisibility();

        _shell.PropertyChanged += Shell_PropertyChanged;
        _shell.UpdateVm.PropertyChanged += UpdateVm_PropertyChanged;
        _shell.ToastRequested += Shell_ToastRequested;
        _shell.VisualPreferencesChanged += (_, _) => RunOnUiThread(ApplyVisualPreferences);
        _shell.HomeDatasetChanged += (_, _) => RunOnUiThread(BindShellData);
        _shell.AuthenticationChanged += (_, _) => RunOnUiThread(UpdateAuthVisibility);

        SizeChanged += MainWindow_SizeChanged;

        _ = _shell.InitializeSessionAsync();
        _ = CheckForUpdatesDelayedAsync();
    }

    private void RunOnUiThread(Action action)
    {
        if (DispatcherQueue.HasThreadAccess)
        {
            action();
        }
        else
        {
            DispatcherQueue.TryEnqueue(() => action());
        }
    }

    private void ConfigureWindowChrome()
    {
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        if (AppWindow is not null)
        {
            var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
            if (File.Exists(iconPath))
            {
                AppWindow.SetIcon(iconPath);
            }

            AppWindow.Resize(new SizeInt32(1380, 860));

            var displayArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
            if (displayArea is not null)
            {
                var x = (displayArea.WorkArea.Width - 1380) / 2 + displayArea.WorkArea.X;
                var y = (displayArea.WorkArea.Height - 860) / 2 + displayArea.WorkArea.Y;
                AppWindow.Move(new PointInt32(Math.Max(0, x), Math.Max(0, y)));
            }
        }
    }

    private void UpdateAuthVisibility()
    {
        var authed = _shell.IsAuthenticated;
        var initializing = _shell.IsInitializingSession;

        AuthenticatedBodyGrid.Visibility = authed ? Visibility.Visible : Visibility.Collapsed;
        AuthGateGrid.Visibility = authed ? Visibility.Collapsed : Visibility.Visible;

        SidebarToggleBtn.Visibility = authed ? Visibility.Visible : Visibility.Collapsed;
        HomeSelectorCombo.Visibility = authed ? Visibility.Visible : Visibility.Collapsed;
        GlobalSearchBox.Visibility = authed ? Visibility.Visible : Visibility.Collapsed;
        SyncNowButton.Visibility = authed ? Visibility.Visible : Visibility.Collapsed;

        if (authed)
        {
            QrLoginControl.StopLoginFlow();
            BindShellData();
            NavigateToSection(_shell.CurrentSection);
        }
        else if (initializing)
        {
            SessionRestoringCard.Visibility = Visibility.Visible;
            QrLoginControl.Visibility = Visibility.Collapsed;
            QrLoginControl.StopLoginFlow();
        }
        else
        {
            SessionRestoringCard.Visibility = Visibility.Collapsed;
            QrLoginControl.Visibility = Visibility.Visible;
            QrLoginControl.SetErrorMessage(_shell.AuthErrorMessage);
            QrLoginControl.ActivateLoginFlow();
        }
    }

    private void BindShellData()
    {
        _isUpdatingHomeCombo = true;
        try
        {
            HomeSelectorCombo.ItemsSource = _shell.Homes.ToList();
            HomeSelectorCombo.SelectedItem = _shell.SelectedHome;
            SidebarRoomsRepeater.ItemsSource = _shell.SidebarRooms.ToList();
            UpdateHomeFooterHint();
            UpdateSyncButtonState();
        }
        finally
        {
            _isUpdatingHomeCombo = false;
        }
    }

    private void UpdateHomeFooterHint()
    {
        if (_shell.SelectedHome is not null)
        {
            HomeHintFooterText.Text = $"UID {_shell.CloudUserId} · {_shell.SelectedHome.Name}";
        }
        else if (!string.IsNullOrEmpty(_shell.CloudUserId))
        {
            HomeHintFooterText.Text = $"UID {_shell.CloudUserId} · {_shell.CloudCountry.ToUpperInvariant()}";
        }
        else
        {
            HomeHintFooterText.Text = "米家云端";
        }
    }

    private void UpdateSyncButtonState()
    {
        SyncNowButton.IsEnabled = !_shell.IsBusySyncing;
        SyncNowLabel.Text = _shell.IsBusySyncing ? "同步中..." : "同步云端";
    }

    private void Shell_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        RunOnUiThread(() =>
        {
            switch (e.PropertyName)
            {
                case nameof(ShellViewModel.CurrentSection):
                    if (_shell.IsAuthenticated) NavigateToSection(_shell.CurrentSection);
                    break;
                case nameof(ShellViewModel.IsSidebarExpanded):
                    UpdateSidebarLayout();
                    break;
                case nameof(ShellViewModel.SelectedHome):
                    _isUpdatingHomeCombo = true;
                    HomeSelectorCombo.SelectedItem = _shell.SelectedHome;
                    _isUpdatingHomeCombo = false;
                    UpdateHomeFooterHint();
                    break;
                case nameof(ShellViewModel.IsInitializingSession):
                case nameof(ShellViewModel.IsAuthenticated):
                case nameof(ShellViewModel.AuthErrorMessage):
                    UpdateAuthVisibility();
                    break;
                case nameof(ShellViewModel.IsBusySyncing):
                    UpdateSyncButtonState();
                    break;
            }
        });
    }

    private void Shell_ToastRequested(object? sender, string message)
    {
        RunOnUiThread(() =>
        {
            ToastText.Text = message;
            ToastBanner.Visibility = Visibility.Visible;
            _toastTimer.Stop();
            _toastTimer.Start();
        });
    }

    private void ApplyVisualPreferences()
    {
        var targetTheme = _shell.ThemePreference switch
        {
            AppThemePreference.Light => ElementTheme.Light,
            AppThemePreference.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default
        };
        RootShellGrid.RequestedTheme = targetTheme;

        var isDark = RootShellGrid.ActualTheme == ElementTheme.Dark
                     || targetTheme == ElementTheme.Dark;

        ThemeToggleIcon.Glyph = isDark ? "\uE706" : "\uE708";

        if (AppWindow is not null && AppWindowTitleBar.IsCustomizationSupported())
        {
            var tb = AppWindow.TitleBar;
            tb.ButtonBackgroundColor = Colors.Transparent;
            tb.ButtonInactiveBackgroundColor = Colors.Transparent;
            tb.ButtonForegroundColor = isDark ? Color.FromArgb(255, 240, 244, 250) : Color.FromArgb(255, 24, 29, 39);
            tb.ButtonHoverForegroundColor = isDark ? Colors.White : Colors.Black;
            tb.ButtonHoverBackgroundColor = isDark ? Color.FromArgb(28, 255, 255, 255) : Color.FromArgb(18, 0, 0, 0);
            tb.ButtonInactiveForegroundColor = isDark ? Color.FromArgb(255, 130, 140, 156) : Color.FromArgb(255, 120, 130, 146);
        }

        SystemBackdrop = _shell.BackdropPreference switch
        {
            BackdropPreference.Mica => new MicaBackdrop { Kind = MicaKind.Base },
            BackdropPreference.MicaAlt => new MicaBackdrop { Kind = MicaKind.BaseAlt },
            BackdropPreference.Acrylic => new DesktopAcrylicBackdrop(),
            _ => null
        };

        RootShellGrid.Background = _shell.BackdropPreference == BackdropPreference.Solid
            ? MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(RootShellGrid, "MiCardActiveBrush")
            : new SolidColorBrush(Colors.Transparent);

        UpdateNavHighlight(_shell.CurrentSection);
    }

    private void NavigateToSection(AppSection section)
    {
        var pageType = section switch
        {
            AppSection.Home => typeof(HomePage),
            AppSection.Smart => typeof(SmartPage),
            AppSection.Cameras => typeof(CameraWallPage),
            AppSection.Activity => typeof(ActivityLogPage),
            AppSection.Settings => typeof(SettingsPage),
            _ => typeof(HomePage)
        };

        if (ContentFrame.CurrentSourcePageType != pageType)
        {
            ContentFrame.Navigate(pageType, null, new DrillInNavigationTransitionInfo());
        }

        UpdateNavHighlight(section);
    }

    private void UpdateNavHighlight(AppSection active)
    {
        StyleNavButton(NavHomeBtn, NavHomeIcon, NavHomeLabel, active == AppSection.Home);
        StyleNavButton(NavSmartBtn, NavSmartIcon, NavSmartLabel, active == AppSection.Smart);
        StyleNavButton(NavCamerasBtn, NavCamerasIcon, NavCamerasLabel, active == AppSection.Cameras);
        StyleNavButton(NavActivityBtn, NavActivityIcon, NavActivityLabel, active == AppSection.Activity);
        StyleNavButton(NavSettingsBtn, NavSettingsIcon, NavSettingsLabel, active == AppSection.Settings);
    }

    private void StyleNavButton(Button btn, FontIcon icon, TextBlock label, bool isActive)
    {
        if (isActive)
        {
            btn.Background = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(RootShellGrid, "MiSidebarActiveBrush");
            var brand = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(RootShellGrid, "MiBrandBrush");
            icon.Foreground = brand;
            label.Foreground = brand;
        }
        else
        {
            btn.Background = new SolidColorBrush(Colors.Transparent);
            icon.Foreground = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(RootShellGrid, "MiTextSecondaryBrush");
            label.Foreground = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(RootShellGrid, "MiTextPrimaryBrush");
        }
    }

    private void UpdateSidebarLayout()
    {
        var expanded = _shell.IsSidebarExpanded;
        SidebarColumn.Width = new GridLength(expanded ? 236 : 72);
        var labelVis = expanded ? Visibility.Visible : Visibility.Collapsed;

        NavHomeLabel.Visibility = labelVis;
        NavSmartLabel.Visibility = labelVis;
        NavCamerasLabel.Visibility = labelVis;
        NavActivityLabel.Visibility = labelVis;
        NavSettingsLabel.Visibility = labelVis;
        RoomsSidebarSection.Visibility = labelVis;
        CloudStatusFooter.Visibility = labelVis;
    }

    private void MainWindow_SizeChanged(object sender, WindowSizeChangedEventArgs args)
    {
        if (args.Size.Width < 960 && _shell.IsSidebarExpanded)
        {
            _shell.IsSidebarExpanded = false;
        }
        else if (args.Size.Width >= 1120 && !_shell.IsSidebarExpanded)
        {
            _shell.IsSidebarExpanded = true;
        }
    }

    private async void QrLoginControl_LoginConfirmed(object? sender, MiCloudCredentials credentials)
    {
        try
        {
            await _shell.CompleteCloudLoginAsync(credentials);
        }
        catch (Exception ex)
        {
            QrLoginControl.SetErrorMessage($"登录成功但同步云端数据失败：{ex.Message}");
            QrLoginControl.StopLoginFlow();
            QrLoginControl.ActivateLoginFlow();
        }
    }

    private void ToggleSidebar_Click(object sender, RoutedEventArgs e) => _shell.ToggleSidebar();

    private void QuickThemeToggle_Click(object sender, RoutedEventArgs e) => _shell.ToggleQuickTheme();

    private async void HomeSelectorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingHomeCombo) return;
        if (HomeSelectorCombo.SelectedItem is SmartHome home)
        {
            await _shell.SwitchHomeByIdAsync(home.Id);
        }
    }

    private void GlobalSearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        _shell.GlobalSearchQuery = sender.Text;
    }

    private async void SyncNow_Click(object sender, RoutedEventArgs e)
    {
        await _shell.RefreshCurrentHomeAsync();
    }

    private void NavHome_Click(object sender, RoutedEventArgs e) => _shell.NavigateToSection(AppSection.Home);
    private void NavSmart_Click(object sender, RoutedEventArgs e) => _shell.NavigateToSection(AppSection.Smart);
    private void NavCameras_Click(object sender, RoutedEventArgs e) => _shell.NavigateToSection(AppSection.Cameras);
    private void NavActivity_Click(object sender, RoutedEventArgs e) => _shell.NavigateToSection(AppSection.Activity);
    private void NavSettings_Click(object sender, RoutedEventArgs e) => _shell.NavigateToSection(AppSection.Settings);

    private void SidebarRoom_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string roomId)
        {
            _shell.NavigateToRoom(roomId);
        }
    }

    private async Task CheckForUpdatesDelayedAsync()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(3));
            await _shell.UpdateVm.CheckOnStartupAsync();
            RunOnUiThread(RefreshUpdateBadge);
        }
        catch
        {
            // Never interrupt startup on background update check errors.
        }
    }

    private void UpdateVm_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppUpdateViewModel.HasVisibleUpdateBanner)
            or nameof(AppUpdateViewModel.AvailableUpdate)
            or nameof(AppUpdateViewModel.State)
            or nameof(AppUpdateViewModel.DownloadProgressPercent))
        {
            RunOnUiThread(RefreshUpdateBadge);
        }
    }

    private void RefreshUpdateBadge()
    {
        var vm = _shell.UpdateVm;
        if (vm.IsDownloading && vm.AvailableUpdate is not null)
        {
            UpdateAvailableButton.Visibility = Visibility.Visible;
            UpdateAvailableLabel.Text = vm.State == AppUpdateState.Verifying
                ? "校验更新..."
                : $"下载中 {vm.DownloadProgressPercent:0}%";
            return;
        }

        if (vm.HasVisibleUpdateBanner && vm.AvailableUpdate is not null)
        {
            UpdateAvailableButton.Visibility = Visibility.Visible;
            UpdateAvailableLabel.Text = $"更新 v{vm.AvailableUpdate.Version}";
        }
        else
        {
            UpdateAvailableButton.Visibility = Visibility.Collapsed;
        }
    }

    private async void UpdateAvailable_Click(object sender, RoutedEventArgs e)
    {
        var vm = _shell.UpdateVm;
        if (vm.AvailableUpdate is null) return;

        if (vm.IsDownloading && _shell.IsAuthenticated)
        {
            _shell.NavigateToSection(AppSection.Settings);
            return;
        }

        if (Content?.XamlRoot is null) return;

        var update = vm.AvailableUpdate;
        var sizeText = update.InstallerSizeBytes > 0
            ? $"{update.InstallerSizeBytes / (1024.0 * 1024.0):0.0} MB"
            : "未知大小";
        var notes = string.IsNullOrWhiteSpace(update.ReleaseNotes)
            ? "包含功能优化与问题修复，升级过程将自动保留您的本地小米账号登录状态。"
            : update.ReleaseNotes;

        var panel = new StackPanel { Spacing = 10, MinWidth = 380 };
        panel.Children.Add(new TextBlock
        {
            Text = $"当前版本：v{vm.CurrentVersion}  →  最新版本：v{update.Version}（{sizeText}）",
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(new ScrollViewer
        {
            MaxHeight = 220,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new TextBlock
            {
                Text = notes,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12.5,
                Opacity = 0.88
            }
        });

        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            Title = $"发现新版本 · {update.ReleaseName}",
            Content = panel,
            PrimaryButtonText = vm.IsDownloading ? "查看下载进度" : "立即下载并更新",
            SecondaryButtonText = "忽略此版本",
            CloseButtonText = "稍后",
            DefaultButton = ContentDialogButton.Primary
        };

        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary)
        {
            if (_shell.IsAuthenticated)
            {
                _shell.NavigateToSection(AppSection.Settings);
            }

            if (!vm.IsDownloading)
            {
                _ = vm.DownloadAndInstallAsync(App.RequestGracefulExit);
            }
        }
        else if (result == ContentDialogResult.Secondary)
        {
            await vm.SkipAvailableVersionAsync();
        }
    }
}
