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

    private void SettingsPage_Loaded(object sender, RoutedEventArgs e)
    {
        Vm.Shell.VisualPreferencesChanged += Shell_VisualPreferencesChanged;
        ActualThemeChanged += SettingsPage_ActualThemeChanged;
        SyncUiState();
    }

    private void SettingsPage_Unloaded(object sender, RoutedEventArgs e)
    {
        Vm.Shell.VisualPreferencesChanged -= Shell_VisualPreferencesChanged;
        ActualThemeChanged -= SettingsPage_ActualThemeChanged;
    }

    private void SettingsPage_ActualThemeChanged(FrameworkElement sender, object args)
    {
        if (IsLoaded) SyncUiState();
    }

    private void Shell_VisualPreferencesChanged(object? sender, EventArgs e)
    {
        if (IsLoaded) SyncUiState();
    }

    private void SyncUiState()
    {
        _isInitializing = true;
        try
        {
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
        }
        finally
        {
            _isInitializing = false;
        }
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

    private void SettingsHomeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (SettingsHomeCombo.SelectedItem is SmartHome home)
        {
            Vm.Shell.SwitchHomeById(home.Id);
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

    private void ResetSimulation_Click(object sender, RoutedEventArgs e) => Vm.ResetSimulation();
}
