using System.ComponentModel;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using MiHomeWin.App.Controls;
using MiHomeWin.App.Views;
using MiHomeWin.Core.Models;
using MiHomeWin.Core.ViewModels;
using Windows.Graphics;
using Windows.UI;

namespace MiHomeWin.App;

public sealed partial class MainWindow : Window
{
    private readonly ShellViewModel _shell = App.ShellVm;
    private readonly DispatcherTimer _toastTimer;
    private bool _isUpdatingHomeCombo;
    private bool _isDialogOpen;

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

        BindShellData();
        ApplyVisualPreferences();
        NavigateToSection(_shell.CurrentSection);

        _shell.PropertyChanged += Shell_PropertyChanged;
        _shell.ToastRequested += Shell_ToastRequested;
        _shell.VisualPreferencesChanged += (_, _) => ApplyVisualPreferences();
        _shell.HomeDatasetChanged += (_, _) => SidebarRoomsRepeater.ItemsSource = _shell.SidebarRooms.ToList();

        SizeChanged += MainWindow_SizeChanged;
    }

    private void ConfigureWindowChrome()
    {
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        if (AppWindow is not null)
        {
            AppWindow.Resize(new SizeInt32(1380, 860));

            // Center window on primary display
            var displayArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
            if (displayArea is not null)
            {
                var x = (displayArea.WorkArea.Width - 1380) / 2 + displayArea.WorkArea.X;
                var y = (displayArea.WorkArea.Height - 860) / 2 + displayArea.WorkArea.Y;
                AppWindow.Move(new PointInt32(Math.Max(0, x), Math.Max(0, y)));
            }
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
        }
        finally
        {
            _isUpdatingHomeCombo = false;
        }
    }

    private void UpdateHomeFooterHint()
    {
        HomeHintFooterText.Text = _shell.SelectedHome?.AddressHint ?? "本地模拟家居";
    }

    private void Shell_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ShellViewModel.CurrentSection):
                NavigateToSection(_shell.CurrentSection);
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
        }
    }

    private void Shell_ToastRequested(object? sender, string message)
    {
        ToastText.Text = message;
        ToastBanner.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void ApplyVisualPreferences()
    {
        // 1. Requested theme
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

        // 2. Sync Win11 native caption buttons with current theme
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

        // 3. System Backdrop (Mica / Mica Alt / Acrylic / Solid)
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
        MockStatusFooter.Visibility = labelVis;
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

    private void ToggleSidebar_Click(object sender, RoutedEventArgs e) => _shell.ToggleSidebar();

    private void QuickThemeToggle_Click(object sender, RoutedEventArgs e) => _shell.ToggleQuickTheme();

    private void HomeSelectorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingHomeCombo) return;
        if (HomeSelectorCombo.SelectedItem is SmartHome home)
        {
            _shell.SwitchHomeById(home.Id);
        }
    }

    private void GlobalSearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        _shell.GlobalSearchQuery = sender.Text;
    }

    private async void AddDevice_Click(object sender, RoutedEventArgs e)
    {
        if (_isDialogOpen || RootShellGrid.XamlRoot is null) return;
        _isDialogOpen = true;
        try
        {
            var dialog = new AddMockDeviceDialog(_shell.HomeVm.RoomTabs)
            {
                XamlRoot = RootShellGrid.XamlRoot,
                RequestedTheme = RootShellGrid.ActualTheme
            };

            var result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary)
            {
                _shell.HomeVm.AddMockDevice(
                    dialog.DeviceNameResult,
                    dialog.SelectedRoomIdResult,
                    dialog.SelectedTypeResult,
                    dialog.PinToFavoritesResult);
            }
        }
        finally
        {
            _isDialogOpen = false;
        }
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
}
