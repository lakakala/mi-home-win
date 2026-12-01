using System.ComponentModel;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using MiHomeWin.App.Helpers;
using MiHomeWin.Core.Models;
using MiHomeWin.Core.ViewModels;
using Windows.UI;

namespace MiHomeWin.App.Views;

public sealed partial class SmartPage : Page
{
    public SmartViewModel Vm { get; } = App.ShellVm.SmartVm;
    private bool _suppressSwitchEvent = true;

    public SmartPage()
    {
        InitializeComponent();
        Loaded += SmartPage_Loaded;
        Unloaded += SmartPage_Unloaded;
    }

    private void SmartPage_Loaded(object sender, RoutedEventArgs e)
    {
        Vm.PropertyChanged += Vm_PropertyChanged;
        Vm.DatasetLoaded += Vm_DatasetLoaded;
        ActualThemeChanged += SmartPage_ActualThemeChanged;
        RefreshListSnapshots();
        UpdateSegmentStyles();
        RenderInspector();
    }

    private void SmartPage_Unloaded(object sender, RoutedEventArgs e)
    {
        Vm.PropertyChanged -= Vm_PropertyChanged;
        Vm.DatasetLoaded -= Vm_DatasetLoaded;
        ActualThemeChanged -= SmartPage_ActualThemeChanged;
        AutomationsList.ItemsSource = null;
        ScenesList.ItemsSource = null;
        Bindings?.StopTracking();
    }

    private void SmartPage_ActualThemeChanged(FrameworkElement sender, object args)
    {
        if (!IsLoaded) return;
        UpdateSegmentStyles();
        RenderInspector();
    }

    private void Vm_DatasetLoaded(object? sender, EventArgs e)
    {
        if (!IsLoaded) return;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!IsLoaded) return;
            RefreshListSnapshots();
            RenderInspector();
        });
    }

    private void RefreshListSnapshots()
    {
        _suppressSwitchEvent = true;
        try
        {
            AutomationsList.ItemsSource = Vm.Automations.ToList();
            ScenesList.ItemsSource = Vm.Scenes.ToList();
            AutomationsList.SelectedItem = Vm.SelectedAutomation;
            ScenesList.SelectedItem = Vm.SelectedScene;
        }
        finally
        {
            _suppressSwitchEvent = false;
        }
    }

    private void Vm_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!IsLoaded) return;
        UpdateSegmentStyles();
        RenderInspector();
    }

    private void UpdateSegmentStyles()
    {
        var activeBg = VisualAccentHelper.GetThemeBrush(this, "MiCardActiveBrush");
        var activeFg = VisualAccentHelper.GetThemeBrush(this, "MiTextPrimaryBrush");
        var mutedFg = VisualAccentHelper.GetThemeBrush(this, "MiTextSecondaryBrush");

        TabAutomationBtn.Background = Vm.IsShowingAutomations ? activeBg : new SolidColorBrush(Colors.Transparent);
        TabAutomationBtn.Foreground = Vm.IsShowingAutomations ? activeFg : mutedFg;
        TabAutomationBtn.FontWeight = Vm.IsShowingAutomations ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;

        TabScenesBtn.Background = Vm.IsShowingScenes ? activeBg : new SolidColorBrush(Colors.Transparent);
        TabScenesBtn.Foreground = Vm.IsShowingScenes ? activeFg : mutedFg;
        TabScenesBtn.FontWeight = Vm.IsShowingScenes ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
    }

    private void RenderInspector()
    {
        _suppressSwitchEvent = true;
        try
        {
            if (Vm.IsShowingAutomations && Vm.SelectedAutomation is { } rule)
            {
                var accent = VisualAccentHelper.ParseHexColor(rule.AccentHex, Colors.MediumAquamarine);
                AutoDetailIconBox.Background = new SolidColorBrush(Color.FromArgb(36, accent.R, accent.G, accent.B));
                AutoDetailIcon.Glyph = rule.IconGlyph;
                AutoDetailIcon.Foreground = new SolidColorBrush(accent);
                AutoDetailTitle.Text = rule.Name;
                AutoDetailSummary.Text = rule.Summary;
                AutoDetailStatus.Text = rule.StatusBadge;
                AutoScheduleText.Text = $"生效时段：{rule.ScheduleWindow}";
                AutoLastRunText.Text = rule.LastTriggeredText;

                AutoTriggersStack.Children.Clear();
                foreach (var trig in rule.Triggers)
                {
                    AutoTriggersStack.Children.Add(BuildDetailRow("\uE945", trig, "满足条件时触发"));
                }

                AutoActionsStack.Children.Clear();
                foreach (var act in rule.Actions)
                {
                    AutoActionsStack.Children.Add(BuildDetailRow("\uE768", act.DisplayTitle, act.DisplayDetail));
                }
            }
            else if (Vm.IsShowingScenes && Vm.SelectedScene is { } scene)
            {
                var accent = VisualAccentHelper.ParseHexColor(scene.AccentHex, Colors.MediumAquamarine);
                SceneDetailIconBox.Background = new SolidColorBrush(Color.FromArgb(36, accent.R, accent.G, accent.B));
                SceneDetailIcon.Glyph = scene.IconGlyph;
                SceneDetailIcon.Foreground = new SolidColorBrush(accent);
                SceneDetailTitle.Text = scene.Name;
                SceneDetailSubtitle.Text = scene.Subtitle;
                SceneLastRunText.Text = scene.LastRunText;

                SceneActionsStack.Children.Clear();
                foreach (var act in scene.Actions)
                {
                    SceneActionsStack.Children.Add(BuildDetailRow("\uE73E", act.DisplayTitle, act.DisplayDetail));
                }
            }
        }
        finally
        {
            _suppressSwitchEvent = false;
        }
    }

    private Border BuildDetailRow(string glyph, string title, string subtitle)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var iconWrap = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(10),
            Background = VisualAccentHelper.GetThemeBrush(this, "MiCardActiveBrush"),
            Child = new FontIcon
            {
                Glyph = glyph,
                FontSize = 13,
                Foreground = VisualAccentHelper.GetThemeBrush(this, "MiBrandBrush")
            }
        };
        Grid.SetColumn(iconWrap, 0);

        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
        textStack.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 13.5,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = VisualAccentHelper.GetThemeBrush(this, "MiTextPrimaryBrush")
        });
        textStack.Children.Add(new TextBlock
        {
            Text = subtitle,
            FontSize = 12,
            Foreground = VisualAccentHelper.GetThemeBrush(this, "MiTextSecondaryBrush")
        });
        Grid.SetColumn(textStack, 1);

        grid.Children.Add(iconWrap);
        grid.Children.Add(textStack);

        return new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 10, 12, 10),
            Background = VisualAccentHelper.GetThemeBrush(this, "MiCardActiveBrush"),
            Child = grid
        };
    }

    private void TabAutomation_Click(object sender, RoutedEventArgs e) => Vm.SwitchToAutomations();
    private void TabScenes_Click(object sender, RoutedEventArgs e) => Vm.SwitchToScenes();

    private void AutomationSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_suppressSwitchEvent) return;
        if (sender is ToggleSwitch sw && sw.DataContext is AutomationRule rule && sw.IsLoaded)
        {
            Vm.NotifyAutomationToggled(rule);
            if (rule == Vm.SelectedAutomation) RenderInspector();
        }
    }

    private void TriggerAutomation_Click(object sender, RoutedEventArgs e)
    {
        Vm.TriggerSelectedAutomation();
        RenderInspector();
    }

    private void RunScene_Click(object sender, RoutedEventArgs e)
    {
        Vm.RunSelectedScene();
        RenderInspector();
    }
}
