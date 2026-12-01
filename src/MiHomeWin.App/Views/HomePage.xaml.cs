using System.ComponentModel;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using MiHomeWin.App.Controls;
using MiHomeWin.Core.Models;
using MiHomeWin.Core.Services;
using MiHomeWin.Core.ViewModels;

namespace MiHomeWin.App.Views;

public sealed partial class HomePage : Page
{
    public HomeViewModel Vm { get; } = App.ShellVm.HomeVm;
    private readonly ShellViewModel _shell = App.ShellVm;
    private bool _isDialogOpen;

    public HomePage()
    {
        InitializeComponent();
        Loaded += HomePage_Loaded;
        Unloaded += HomePage_Unloaded;
    }

    private void HomePage_Loaded(object sender, RoutedEventArgs e)
    {
        BuildRoomTabs();
        BuildCategoryChips();
        ApplyCardDensity();
        RefreshRepeaterSnapshots();

        Vm.PropertyChanged += Vm_PropertyChanged;
        Vm.ListsUpdated += Vm_ListsUpdated;
        _shell.HomeDatasetChanged += Shell_HomeDatasetChanged;
        _shell.VisualPreferencesChanged += Shell_VisualPreferencesChanged;
        ActualThemeChanged += HomePage_ActualThemeChanged;
    }

    private void HomePage_Unloaded(object sender, RoutedEventArgs e)
    {
        Vm.PropertyChanged -= Vm_PropertyChanged;
        Vm.ListsUpdated -= Vm_ListsUpdated;
        _shell.HomeDatasetChanged -= Shell_HomeDatasetChanged;
        _shell.VisualPreferencesChanged -= Shell_VisualPreferencesChanged;
        ActualThemeChanged -= HomePage_ActualThemeChanged;

        ScenesRepeater.ItemsSource = null;
        FeaturedRepeater.ItemsSource = null;
        DevicesRepeater.ItemsSource = null;
        Bindings?.StopTracking();
    }

    private void HomePage_ActualThemeChanged(FrameworkElement sender, object args)
    {
        if (!IsLoaded) return;
        BuildRoomTabs();
        BuildCategoryChips();
    }

    private void Shell_HomeDatasetChanged(object? sender, EventArgs e)
    {
        if (!IsLoaded) return;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!IsLoaded) return;
            BuildRoomTabs();
            BuildCategoryChips();
            RefreshRepeaterSnapshots();
        });
    }

    private void Vm_ListsUpdated(object? sender, EventArgs e)
    {
        if (!IsLoaded) return;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (IsLoaded) RefreshRepeaterSnapshots();
        });
    }

    private void RefreshRepeaterSnapshots()
    {
        ScenesRepeater.ItemsSource = Vm.QuickScenes.ToList();
        FeaturedRepeater.ItemsSource = Vm.FeaturedDevices.ToList();
        DevicesRepeater.ItemsSource = Vm.FilteredDevices.ToList();
    }

    private void Shell_VisualPreferencesChanged(object? sender, EventArgs e)
    {
        if (!IsLoaded) return;
        ApplyCardDensity();
        BuildRoomTabs();
        BuildCategoryChips();
    }

    private void ApplyCardDensity()
    {
        var compact = _shell.CardDensity == CardDensityPreference.Compact;
        DevicesGridLayout.MinItemWidth = compact ? 192 : 224;
        DevicesGridLayout.MinItemHeight = compact ? 152 : 164;
        DevicesGridLayout.MinColumnSpacing = compact ? 10 : 14;
        DevicesGridLayout.MinRowSpacing = compact ? 10 : 14;
    }

    private void Vm_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!IsLoaded) return;
        if (e.PropertyName == nameof(HomeViewModel.SelectedRoomId))
        {
            BuildRoomTabs();
        }
        else if (e.PropertyName == nameof(HomeViewModel.SelectedCategory))
        {
            BuildCategoryChips();
        }
    }

    private void BuildRoomTabs()
    {
        RoomTabsPanel.Children.Clear();
        var brandBrush = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiBrandBrush");
        var pillBg = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiPillSurfaceBrush");
        var borderBrush = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiCardBorderBrush");
        var secondaryText = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiTextSecondaryBrush");

        foreach (var room in Vm.RoomTabs)
        {
            var isSelected = room.Id == Vm.SelectedRoomId;
            var btn = new Button
            {
                Content = room.Name,
                Tag = room.Id,
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(16, 7, 16, 7),
                FontSize = 13.5,
                FontWeight = isSelected ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
                Background = isSelected ? brandBrush : pillBg,
                Foreground = isSelected ? new SolidColorBrush(Colors.White) : secondaryText,
                BorderBrush = isSelected ? brandBrush : borderBrush,
                BorderThickness = new Thickness(1)
            };
            btn.Click += (s, _) =>
            {
                if (s is Button b && b.Tag is string id) Vm.SelectRoomById(id);
            };
            RoomTabsPanel.Children.Add(btn);
        }
    }

    private void BuildCategoryChips()
    {
        CategoryChipsPanel.Children.Clear();
        var brandSoft = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiBrandSoftBrush");
        var brandBrush = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiBrandBrush");
        var subtleBg = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiSubtleSurfaceBrush");
        var secondaryText = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiTextSecondaryBrush");

        foreach (var item in Vm.CategoryFilters)
        {
            var isSelected = item.Category == Vm.SelectedCategory;
            var chip = new Button
            {
                Content = item.Label,
                Tag = item.Category,
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(12, 5, 12, 5),
                FontSize = 12,
                FontWeight = isSelected ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
                Background = isSelected ? brandSoft : subtleBg,
                Foreground = isSelected ? brandBrush : secondaryText,
                BorderThickness = new Thickness(0)
            };
            chip.Click += (s, _) =>
            {
                if (s is Button b && b.Tag is DeviceCategory cat) Vm.SelectCategory(cat);
            };
            CategoryChipsPanel.Children.Add(chip);
        }
    }

    private void ScenePill_SceneInvoked(object? sender, SmartScene scene) => Vm.ExecuteScene(scene);

    private void TurnOffAllLights_Click(object sender, RoutedEventArgs e) => Vm.TurnOffAllLights();

    private void DeviceCard_PowerToggled(object? sender, SmartDevice device) => Vm.ToggleDevicePower(device);

    private void DeviceCard_TemperatureStepped(object? sender, (SmartDevice Device, double Delta) e)
        => Vm.AdjustDeviceTemperature(e.Device, e.Delta);

    private void DeviceCard_InlineUpdated(object? sender, (SmartDevice Device, string Description, DeviceControlKind Kind, bool Debounce) e)
        => Vm.NotifyDeviceModified(e.Device, e.Description, e.Kind, e.Debounce);

    private async void DeviceCard_CardClicked(object? sender, SmartDevice device)
    {
        if (_isDialogOpen || XamlRoot is null) return;
        _isDialogOpen = true;
        try
        {
            var dialog = new DeviceDetailDialog(device, Vm)
            {
                XamlRoot = XamlRoot,
                RequestedTheme = ActualTheme
            };
            await dialog.ShowAsync();
        }
        finally
        {
            _isDialogOpen = false;
        }
    }
}
