using System.ComponentModel;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using MiHomeWin.Core.Models;
using MiHomeWin.Core.ViewModels;

namespace MiHomeWin.App.Views;

public sealed partial class ActivityLogPage : Page
{
    public ActivityLogViewModel Vm { get; } = App.ShellVm.ActivityLogVm;

    public ActivityLogPage()
    {
        InitializeComponent();
        Loaded += ActivityLogPage_Loaded;
        Unloaded += ActivityLogPage_Unloaded;
    }

    private void ActivityLogPage_Loaded(object sender, RoutedEventArgs e)
    {
        Vm.PropertyChanged += Vm_PropertyChanged;
        Vm.EntriesUpdated += Vm_EntriesUpdated;
        ActualThemeChanged += ActivityLogPage_ActualThemeChanged;
        UpdateFilterStyles();
        ActivityRepeater.ItemsSource = Vm.FilteredEntries.ToList();
    }

    private void ActivityLogPage_Unloaded(object sender, RoutedEventArgs e)
    {
        Vm.PropertyChanged -= Vm_PropertyChanged;
        Vm.EntriesUpdated -= Vm_EntriesUpdated;
        ActualThemeChanged -= ActivityLogPage_ActualThemeChanged;
        ActivityRepeater.ItemsSource = null;
        Bindings?.StopTracking();
    }

    private void ActivityLogPage_ActualThemeChanged(FrameworkElement sender, object args)
    {
        if (IsLoaded) UpdateFilterStyles();
    }

    private void Vm_EntriesUpdated(object? sender, EventArgs e)
    {
        if (!IsLoaded) return;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (IsLoaded) ActivityRepeater.ItemsSource = Vm.FilteredEntries.ToList();
        });
    }

    private void Vm_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (IsLoaded) UpdateFilterStyles();
    }

    private void UpdateFilterStyles()
    {
        StyleBtn(FilterAllBtn, Vm.SelectedCategory == ActivityCategory.All);
        StyleBtn(FilterDeviceBtn, Vm.SelectedCategory == ActivityCategory.Device);
        StyleBtn(FilterSceneBtn, Vm.SelectedCategory == ActivityCategory.Scene);
        StyleBtn(FilterSecurityBtn, Vm.SelectedCategory == ActivityCategory.Security);
    }

    private void StyleBtn(Button btn, bool active)
    {
        if (active)
        {
            btn.Background = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiBrandBrush");
            btn.Foreground = new SolidColorBrush(Colors.White);
            btn.BorderThickness = new Thickness(0);
        }
        else
        {
            btn.Background = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiPillSurfaceBrush");
            btn.Foreground = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiTextSecondaryBrush");
            btn.BorderBrush = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiCardBorderBrush");
            btn.BorderThickness = new Thickness(1);
        }
    }

    private void FilterAll_Click(object sender, RoutedEventArgs e) => Vm.SelectCategory(ActivityCategory.All);
    private void FilterDevice_Click(object sender, RoutedEventArgs e) => Vm.SelectCategory(ActivityCategory.Device);
    private void FilterScene_Click(object sender, RoutedEventArgs e) => Vm.SelectCategory(ActivityCategory.Scene);
    private void FilterSecurity_Click(object sender, RoutedEventArgs e) => Vm.SelectCategory(ActivityCategory.Security);
    private void ClearLogs_Click(object sender, RoutedEventArgs e) => Vm.ClearLogs();
}
