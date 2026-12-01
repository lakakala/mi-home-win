using System.ComponentModel;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using MiHomeWin.App.Controls;
using MiHomeWin.Core.Models;
using MiHomeWin.Core.ViewModels;

namespace MiHomeWin.App.Views;

public sealed partial class CameraWallPage : Page
{
    public CameraWallViewModel Vm { get; } = App.ShellVm.CameraWallVm;

    public CameraWallPage()
    {
        InitializeComponent();
        Loaded += CameraWallPage_Loaded;
        Unloaded += CameraWallPage_Unloaded;
    }

    private void CameraWallPage_Loaded(object sender, RoutedEventArgs e)
    {
        Vm.PropertyChanged += Vm_PropertyChanged;
        App.ShellVm.HomeDatasetChanged += Shell_HomeDatasetChanged;
        ActualThemeChanged += CameraWallPage_ActualThemeChanged;
        UpdateToolbarStyles();
        RenderCameraStage();
        RenderInspector();
    }

    private void CameraWallPage_Unloaded(object sender, RoutedEventArgs e)
    {
        Vm.PropertyChanged -= Vm_PropertyChanged;
        App.ShellVm.HomeDatasetChanged -= Shell_HomeDatasetChanged;
        ActualThemeChanged -= CameraWallPage_ActualThemeChanged;
        CameraStageGrid.Children.Clear();
        Bindings?.StopTracking();
    }

    private void CameraWallPage_ActualThemeChanged(FrameworkElement sender, object args)
    {
        if (IsLoaded) UpdateToolbarStyles();
    }

    private void Shell_HomeDatasetChanged(object? sender, EventArgs e)
    {
        if (!IsLoaded) return;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!IsLoaded) return;
            RenderCameraStage();
            RenderInspector();
        });
    }

    private void Vm_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!IsLoaded) return;
        UpdateToolbarStyles();
        if (e.PropertyName is nameof(CameraWallViewModel.LayoutMode) or nameof(CameraWallViewModel.SelectedCamera))
        {
            RenderCameraStage();
            RenderInspector();
        }
    }

    private void UpdateToolbarStyles()
    {
        var activeBg = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiCardActiveBrush");
        var activeFg = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiTextPrimaryBrush");
        var mutedFg = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiTextSecondaryBrush");

        StyleLayoutBtn(Layout2x2Btn, Vm.LayoutMode == CameraLayoutMode.Grid2x2, activeBg, activeFg, mutedFg);
        StyleLayoutBtn(Layout1Plus3Btn, Vm.LayoutMode == CameraLayoutMode.Focus1Plus3, activeBg, activeFg, mutedFg);
        StyleLayoutBtn(LayoutSingleBtn, Vm.LayoutMode == CameraLayoutMode.Single, activeBg, activeFg, mutedFg);

        GlobalMuteIcon.Glyph = Vm.IsAllMuted ? "\uE74F" : "\uE767";
        GlobalMuteText.Text = Vm.IsAllMuted ? "已全部静音" : "正在监听";
    }

    private static void StyleLayoutBtn(Button btn, bool active, Brush activeBg, Brush activeFg, Brush mutedFg)
    {
        btn.Background = active ? activeBg : new SolidColorBrush(Colors.Transparent);
        btn.Foreground = active ? activeFg : mutedFg;
        btn.FontWeight = active ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
    }

    private void RenderCameraStage()
    {
        CameraStageGrid.Children.Clear();
        CameraStageGrid.RowDefinitions.Clear();
        CameraStageGrid.ColumnDefinitions.Clear();
        CameraStageGrid.RowSpacing = 12;
        CameraStageGrid.ColumnSpacing = 12;

        var cams = Vm.Cameras.ToList();
        if (cams.Count == 0) return;

        if (Vm.LayoutMode == CameraLayoutMode.Single)
        {
            var active = Vm.SelectedCamera ?? cams[0];
            CameraStageGrid.Children.Add(CreateCameraControl(active));
            return;
        }

        if (Vm.LayoutMode == CameraLayoutMode.Focus1Plus3 && cams.Count >= 2)
        {
            CameraStageGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2.2, GridUnitType.Star) });
            CameraStageGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var mainCam = Vm.SelectedCamera ?? cams[0];
            var mainView = CreateCameraControl(mainCam);
            Grid.SetRow(mainView, 0);
            CameraStageGrid.Children.Add(mainView);

            var subGrid = new Grid { ColumnSpacing = 12 };
            var others = cams.Where(c => c.Id != mainCam.Id).ToList();
            for (var i = 0; i < others.Count; i++)
            {
                subGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var subView = CreateCameraControl(others[i]);
                Grid.SetColumn(subView, i);
                subGrid.Children.Add(subView);
            }
            Grid.SetRow(subGrid, 1);
            CameraStageGrid.Children.Add(subGrid);
            return;
        }

        // Default 2x2 Grid
        CameraStageGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        CameraStageGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        CameraStageGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        CameraStageGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        for (var i = 0; i < Math.Min(4, cams.Count); i++)
        {
            var view = CreateCameraControl(cams[i]);
            Grid.SetRow(view, i / 2);
            Grid.SetColumn(view, i % 2);
            CameraStageGrid.Children.Add(view);
        }
    }

    private SimulatedCameraView CreateCameraControl(CameraFeed feed)
    {
        var view = new SimulatedCameraView
        {
            Camera = feed,
            IsSelected = feed.Id == Vm.SelectedCamera?.Id
        };
        view.CameraSelected += (_, cam) => Vm.SelectedCamera = cam;
        view.SnapshotRequested += (_, cam) => Vm.TakeSnapshot(cam);
        view.ExpandRequested += (_, cam) =>
        {
            Vm.SelectedCamera = cam;
            Vm.SetLayout(Vm.LayoutMode == CameraLayoutMode.Single ? CameraLayoutMode.Grid2x2 : CameraLayoutMode.Single);
        };
        return view;
    }

    private void RenderInspector()
    {
        var cam = Vm.SelectedCamera;
        if (cam is null)
        {
            SelectedCamTitle.Text = "暂无云端摄像机设备";
            SelectedCamModel.Text = "当前家庭下未发现摄像机设备";
            CameraEventsStack.Children.Clear();
            return;
        }

        SelectedCamTitle.Text = $"{cam.Name} · {cam.RoomName}";
        SelectedCamModel.Text = $"{cam.ModelName} ({cam.ResolutionBadge})";

        CameraEventsStack.Children.Clear();
        foreach (var ev in cam.RecentEvents)
        {
            var stack = new StackPanel { Spacing = 3 };
            var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            header.Children.Add(new TextBlock
            {
                Text = ev.Time,
                FontSize = 11.5,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiBrandBrush")
            });
            header.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6, 1, 6, 1),
                Background = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiCardActiveBrush"),
                Child = new TextBlock
                {
                    Text = ev.Tag,
                    FontSize = 10.5,
                    Foreground = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiTextSecondaryBrush")
                }
            });
            stack.Children.Add(header);
            stack.Children.Add(new TextBlock
            {
                Text = ev.Description,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Foreground = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiTextPrimaryBrush")
            });

            CameraEventsStack.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 9, 12, 9),
                Background = MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiSubtleSurfaceBrush"),
                Child = stack
            });
        }
    }

    private void Layout2x2_Click(object sender, RoutedEventArgs e) => Vm.SetLayout(CameraLayoutMode.Grid2x2);
    private void Layout1Plus3_Click(object sender, RoutedEventArgs e) => Vm.SetLayout(CameraLayoutMode.Focus1Plus3);
    private void LayoutSingle_Click(object sender, RoutedEventArgs e) => Vm.SetLayout(CameraLayoutMode.Single);
    private void ToggleGlobalMute_Click(object sender, RoutedEventArgs e) => Vm.ToggleGlobalMute();
    private void PtzUp_Click(object sender, RoutedEventArgs e) => Vm.MovePtzUp();
    private void PtzDown_Click(object sender, RoutedEventArgs e) => Vm.MovePtzDown();
    private void PtzLeft_Click(object sender, RoutedEventArgs e) => Vm.MovePtzLeft();
    private void PtzRight_Click(object sender, RoutedEventArgs e) => Vm.MovePtzRight();
    private void PtzReset_Click(object sender, RoutedEventArgs e) => Vm.ResetPtz();
    private void SelectedSnapshot_Click(object sender, RoutedEventArgs e) => Vm.TakeSnapshot(Vm.SelectedCamera);
}
