using System.ComponentModel;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using MiHomeWin.Core.Models;
using Windows.UI;

namespace MiHomeWin.App.Controls;

public sealed partial class SimulatedCameraView : UserControl
{
    public static readonly DependencyProperty CameraProperty = DependencyProperty.Register(
        nameof(Camera),
        typeof(CameraFeed),
        typeof(SimulatedCameraView),
        new PropertyMetadata(null, OnCameraChanged));

    public static readonly DependencyProperty IsSelectedProperty = DependencyProperty.Register(
        nameof(IsSelected),
        typeof(bool),
        typeof(SimulatedCameraView),
        new PropertyMetadata(false, OnSelectionChanged));

    public CameraFeed? Camera
    {
        get => (CameraFeed?)GetValue(CameraProperty);
        set => SetValue(CameraProperty, value);
    }

    public bool IsSelected
    {
        get => (bool)GetValue(IsSelectedProperty);
        set => SetValue(IsSelectedProperty, value);
    }

    public event EventHandler<CameraFeed>? CameraSelected;
    public event EventHandler<CameraFeed>? SnapshotRequested;
    public event EventHandler<CameraFeed>? ExpandRequested;

    private readonly DispatcherTimer _clockTimer;
    private bool _pulseBright = true;

    public SimulatedCameraView()
    {
        InitializeComponent();
        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += ClockTimer_Tick;
        Loaded += (_, _) =>
        {
            UpdateClock();
            _clockTimer.Start();
        };
        Unloaded += (_, _) =>
        {
            _clockTimer.Stop();
            Unsubscribe(Camera);
        };
    }

    private static void OnCameraChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not SimulatedCameraView view) return;
        view.Unsubscribe(e.OldValue as CameraFeed);
        view.Subscribe(e.NewValue as CameraFeed);
        view.RenderCamera();
    }

    private static void OnSelectionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SimulatedCameraView view) view.UpdateSelectionBorder();
    }

    private void Subscribe(CameraFeed? feed)
    {
        if (feed is not null) feed.PropertyChanged += Feed_PropertyChanged;
    }

    private void Unsubscribe(CameraFeed? feed)
    {
        if (feed is not null) feed.PropertyChanged -= Feed_PropertyChanged;
    }

    private void Feed_PropertyChanged(object? sender, PropertyChangedEventArgs e) => RenderCamera();

    private void ClockTimer_Tick(object? sender, object e)
    {
        UpdateClock();
        _pulseBright = !_pulseBright;
        LiveDot.Opacity = _pulseBright ? 1.0 : 0.4;
    }

    private void UpdateClock()
    {
        ClockText.Text = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
    }

    private void RenderCamera()
    {
        var cam = Camera;
        if (cam is null) return;

        CamNameText.Text = cam.Name;
        ResBadgeText.Text = cam.ResolutionBadge;
        BitrateText.Text = cam.BitrateLabel;
        ModelText.Text = cam.ModelName;
        PtzAngleText.Text = cam.SupportsPtz ? $"云台视角：{cam.PtzAngleLabel}" : "固定广角镜头";
        MuteIcon.Glyph = cam.IsMuted ? "\uE74F" : "\uE767";
        LiveDot.Fill = new SolidColorBrush(cam.IsRecording
            ? Color.FromArgb(255, 239, 68, 68)
            : Color.FromArgb(255, 52, 212, 174));

        // Shift simulated scene offset smoothly with PTZ pan/tilt
        PtzTransform.X = -cam.PanAngle * 0.25;
        PtzTransform.Y = cam.TiltAngle * 0.35;

        SceneBackdrop.Background = BuildCameraSceneBrush(cam.SceneThemeKey);
        UpdateSelectionBorder();
    }

    private void UpdateSelectionBorder()
    {
        CameraFrame.BorderBrush = IsSelected
            ? MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiBrandBrush")
            : MiHomeWin.App.Helpers.VisualAccentHelper.GetThemeBrush(this, "MiCardBorderBrush");
    }

    private static Brush BuildCameraSceneBrush(string themeKey)
    {
        var (top, bottom) = themeKey switch
        {
            "Entryway" => (Color.FromArgb(255, 19, 28, 43), Color.FromArgb(255, 11, 16, 25)),
            "Balcony" => (Color.FromArgb(255, 22, 42, 54), Color.FromArgb(255, 13, 24, 34)),
            "Study" => (Color.FromArgb(255, 27, 24, 48), Color.FromArgb(255, 15, 14, 28)),
            _ => (Color.FromArgb(255, 18, 36, 44), Color.FromArgb(255, 12, 20, 29))
        };

        return new LinearGradientBrush
        {
            StartPoint = new Windows.Foundation.Point(0, 0),
            EndPoint = new Windows.Foundation.Point(1, 1),
            GradientStops =
            {
                new GradientStop { Color = top, Offset = 0 },
                new GradientStop { Color = bottom, Offset = 1 }
            }
        };
    }

    private void CameraFrame_Tapped(object sender, TappedRoutedEventArgs e)
    {
        if (Camera is null) return;
        var current = e.OriginalSource as DependencyObject;
        while (current is not null && current != CameraFrame)
        {
            if (current is ButtonBase) return;
            current = VisualTreeHelper.GetParent(current);
        }
        CameraSelected?.Invoke(this, Camera);
    }

    private void MuteBtn_Click(object sender, RoutedEventArgs e)
    {
        if (Camera is null) return;
        Camera.IsMuted = !Camera.IsMuted;
    }

    private void SnapshotBtn_Click(object sender, RoutedEventArgs e)
    {
        if (Camera is not null) SnapshotRequested?.Invoke(this, Camera);
    }

    private void FocusBtn_Click(object sender, RoutedEventArgs e)
    {
        if (Camera is not null) ExpandRequested?.Invoke(this, Camera);
    }
}
