using System.ComponentModel;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using MiHomeWin.App.Helpers;
using MiHomeWin.Core.Models;
using MiHomeWin.Core.Services;
using Windows.UI;

namespace MiHomeWin.App.Controls;

public sealed partial class DeviceCardControl : UserControl
{
    public static readonly DependencyProperty DeviceProperty = DependencyProperty.Register(
        nameof(Device),
        typeof(SmartDevice),
        typeof(DeviceCardControl),
        new PropertyMetadata(null, OnDeviceChanged));

    public SmartDevice? Device
    {
        get => (SmartDevice?)GetValue(DeviceProperty);
        set => SetValue(DeviceProperty, value);
    }

    public event EventHandler<SmartDevice>? CardClicked;
    public event EventHandler<SmartDevice>? PowerToggled;
    public event EventHandler<(SmartDevice Device, double Delta)>? TemperatureStepped;
    public event EventHandler<(SmartDevice Device, string Description, DeviceControlKind Kind, bool Debounce)>? DeviceInlineUpdated;

    private bool _isUpdatingFromModel;
    private bool _isPointerOver;

    public DeviceCardControl()
    {
        InitializeComponent();
        Loaded += DeviceCardControl_Loaded;
        ActualThemeChanged += DeviceCardControl_ActualThemeChanged;
        Unloaded += DeviceCardControl_Unloaded;
    }

    private void DeviceCardControl_Loaded(object sender, RoutedEventArgs e)
    {
        UnsubscribeDevice(Device);
        SubscribeDevice(Device);
        RenderDeviceState();
    }

    private void DeviceCardControl_Unloaded(object sender, RoutedEventArgs e)
    {
        UnsubscribeDevice(Device);
    }

    private void DeviceCardControl_ActualThemeChanged(FrameworkElement sender, object args)
    {
        if (IsLoaded) RenderDeviceState();
    }

    private static void OnDeviceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not DeviceCardControl control) return;
        control.UnsubscribeDevice(e.OldValue as SmartDevice);
        control.SubscribeDevice(e.NewValue as SmartDevice);
        control.RenderDeviceState();
    }

    private void SubscribeDevice(SmartDevice? device)
    {
        if (device is not null)
        {
            device.PropertyChanged += Device_PropertyChanged;
        }
    }

    private void UnsubscribeDevice(SmartDevice? device)
    {
        if (device is not null)
        {
            device.PropertyChanged -= Device_PropertyChanged;
        }
    }

    private void Device_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (DispatcherQueue.HasThreadAccess)
        {
            RenderDeviceState();
        }
        else
        {
            DispatcherQueue.TryEnqueue(RenderDeviceState);
        }
    }

    private void RenderDeviceState()
    {
        var device = Device;
        if (device is null) return;

        _isUpdatingFromModel = true;
        try
        {
            var isDark = VisualAccentHelper.IsDarkTheme(this);
            var isActive = device.IsActiveVisual;
            var accentBrush = VisualAccentHelper.GetAccentBrush(device.AccentGroup, isDark);
            var softAccentBrush = VisualAccentHelper.GetSoftAccentBrush(device.AccentGroup, isDark);

            DeviceNameText.Text = device.Name;
            RoomTagText.Text = device.RoomName;
            StatusText.Text = device.StatusSummary;
            DeviceIconPath.Data = VisualAccentHelper.ResolveIconGeometry(device.IconKey);

            // Card surface & subtle active glow
            if (!device.IsOnline)
            {
                CardRoot.Opacity = 0.68;
                CardRoot.Background = VisualAccentHelper.GetThemeBrush(this, "MiCardInactiveBrush");
                IconContainer.Background = VisualAccentHelper.GetThemeBrush(this, "MiSubtleSurfaceBrush");
                DeviceIconPath.Fill = VisualAccentHelper.GetThemeBrush(this, "MiTextMutedBrush");
            }
            else if (isActive)
            {
                CardRoot.Opacity = 1.0;
                CardRoot.Background = BuildActiveCardBrush(device.AccentGroup, isDark);
                IconContainer.Background = softAccentBrush;
                DeviceIconPath.Fill = accentBrush;
            }
            else
            {
                CardRoot.Opacity = 0.94;
                CardRoot.Background = VisualAccentHelper.GetThemeBrush(this, "MiCardInactiveBrush");
                IconContainer.Background = VisualAccentHelper.GetThemeBrush(this, "MiSubtleSurfaceBrush");
                DeviceIconPath.Fill = VisualAccentHelper.GetThemeBrush(this, "MiTextSecondaryBrush");
            }

            UpdateBorderBrush(isActive, accentBrush);

            // Power button vs Curtain quick capsule vs Offline badge
            OfflineBadge.Visibility = device.IsOnline ? Visibility.Collapsed : Visibility.Visible;
            PowerButton.Visibility = device.IsOnline && device.HasPowerToggle ? Visibility.Visible : Visibility.Collapsed;
            CurtainToggleButton.Visibility = device.HasCurtainQuickToggle ? Visibility.Visible : Visibility.Collapsed;

            if (device.IsOnline && device.IsOn)
            {
                PowerButton.Background = accentBrush;
                PowerButton.Foreground = new SolidColorBrush(Colors.White);
            }
            else
            {
                PowerButton.Background = VisualAccentHelper.GetThemeBrush(this, "MiPowerOffBgBrush");
                PowerButton.Foreground = VisualAccentHelper.GetThemeBrush(this, "MiPowerOffFgBrush");
            }

            if (device.HasCurtainQuickToggle)
            {
                if (device.IsCurtainOpen)
                {
                    CurtainToggleLabel.Text = "全关";
                    CurtainToggleButton.Background = softAccentBrush;
                    CurtainToggleButton.Foreground = accentBrush;
                    ToolTipService.SetToolTip(CurtainToggleButton, "一键全关窗帘");
                }
                else
                {
                    CurtainToggleLabel.Text = "全开";
                    CurtainToggleButton.Background = VisualAccentHelper.GetThemeBrush(this, "MiPowerOffBgBrush");
                    CurtainToggleButton.Foreground = VisualAccentHelper.GetThemeBrush(this, "MiTextPrimaryBrush");
                    ToolTipService.SetToolTip(CurtainToggleButton, "一键全开窗帘");
                }
            }

            // Inline control slots
            BrightnessSlot.Visibility = device.HasBrightnessSlider ? Visibility.Visible : Visibility.Collapsed;
            AcStepperSlot.Visibility = device.HasTemperatureStepper ? Visibility.Visible : Visibility.Collapsed;
            CurtainSlot.Visibility = device.HasCurtainSlider ? Visibility.Visible : Visibility.Collapsed;
            VacuumSlot.Visibility = device.HasVacuumQuickActions ? Visibility.Visible : Visibility.Collapsed;
            SpeakerSlot.Visibility = device.HasSpeakerControls ? Visibility.Visible : Visibility.Collapsed;
            MetricSlot.Visibility = device.HasSensorMetric && device.IsOnline ? Visibility.Visible : Visibility.Collapsed;

            if (device.HasBrightnessSlider)
            {
                BrightnessSlider.Value = device.Brightness;
                BrightnessValueText.Text = device.BrightnessLabel;
                ApplySliderAccent(BrightnessSlider, device.IsOn ? accentBrush : VisualAccentHelper.GetThemeBrush(this, "MiTextMutedBrush"));
            }
            if (device.HasTemperatureStepper)
            {
                AcTempText.Text = device.TargetTempLabel;
            }
            if (device.HasCurtainSlider)
            {
                CurtainSlider.Value = device.CurtainPosition;
                CurtainValueText.Text = device.CurtainPositionLabel;
                ApplySliderAccent(CurtainSlider, accentBrush);
            }
            if (device.HasVacuumQuickActions)
            {
                VacuumStartButton.Content = device.VacuumStatus == VacuumStatus.Cleaning ? "暂停" : "开始清扫";
            }
            if (device.HasSpeakerControls)
            {
                SpeakerPlayIcon.Glyph = device.IsPlaying ? "\uE769" : "\uE768";
                SpeakerVolumeSlider.Value = device.Volume;
                ApplySliderAccent(SpeakerVolumeSlider, accentBrush);
            }
            if (device.HasSensorMetric)
            {
                MetricBadgeText.Text = device.MetricBadgeText;
            }
        }
        finally
        {
            _isUpdatingFromModel = false;
        }
    }

    private static void ApplySliderAccent(Slider slider, Brush brush)
    {
        slider.Resources["SliderTrackValueFill"] = brush;
        slider.Resources["SliderTrackValueFillPointerOver"] = brush;
        slider.Resources["SliderTrackValueFillPressed"] = brush;
        slider.Resources["SliderThumbBackground"] = brush;
        slider.Resources["SliderThumbBackgroundPointerOver"] = brush;
        slider.Resources["SliderThumbBackgroundPressed"] = brush;
        slider.Foreground = brush;
    }

    private Brush BuildActiveCardBrush(string accentGroup, bool isDark)
    {
        var baseSurface = isDark
            ? Color.FromArgb(255, 28, 33, 42)
            : Color.FromArgb(255, 255, 255, 255);

        var tintColor = (accentGroup, isDark) switch
        {
            ("Lighting", false) => Color.FromArgb(255, 255, 250, 240),
            ("Lighting", true) => Color.FromArgb(255, 42, 36, 26),
            ("Climate", false) => Color.FromArgb(255, 245, 250, 255),
            ("Climate", true) => Color.FromArgb(255, 24, 35, 49),
            ("Curtain", false) => Color.FromArgb(255, 247, 247, 255),
            ("Curtain", true) => Color.FromArgb(255, 30, 32, 49),
            ("Security", false) => Color.FromArgb(255, 255, 247, 247),
            ("Security", true) => Color.FromArgb(255, 43, 28, 32),
            (_, false) => Color.FromArgb(255, 244, 252, 249),
            (_, true) => Color.FromArgb(255, 23, 39, 37)
        };

        return new LinearGradientBrush
        {
            StartPoint = new Windows.Foundation.Point(0, 0),
            EndPoint = new Windows.Foundation.Point(1, 1),
            GradientStops =
            {
                new GradientStop { Color = tintColor, Offset = 0.0 },
                new GradientStop { Color = baseSurface, Offset = 0.72 }
            }
        };
    }

    private void UpdateBorderBrush(bool isActive, SolidColorBrush accentBrush)
    {
        if (_isPointerOver)
        {
            CardRoot.BorderBrush = isActive
                ? new SolidColorBrush(Color.FromArgb(140, accentBrush.Color.R, accentBrush.Color.G, accentBrush.Color.B))
                : VisualAccentHelper.GetThemeBrush(this, "MiCardHoverBorderBrush");
        }
        else
        {
            CardRoot.BorderBrush = VisualAccentHelper.GetThemeBrush(this, "MiCardBorderBrush");
        }
    }

    private void CardRoot_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _isPointerOver = true;
        if (Device is not null)
        {
            var isDark = VisualAccentHelper.IsDarkTheme(this);
            UpdateBorderBrush(Device.IsActiveVisual, VisualAccentHelper.GetAccentBrush(Device.AccentGroup, isDark));
        }
    }

    private void CardRoot_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        _isPointerOver = false;
        CardRoot.BorderBrush = VisualAccentHelper.GetThemeBrush(this, "MiCardBorderBrush");
    }

    private void CardRoot_Tapped(object sender, TappedRoutedEventArgs e)
    {
        if (Device is null) return;
        // Ignore clicks that originated inside interactive child controls (Button, Slider, ToggleSwitch)
        var current = e.OriginalSource as DependencyObject;
        while (current is not null && current != CardRoot)
        {
            if (current is ButtonBase or Slider or ToggleSwitch)
            {
                return;
            }
            current = VisualTreeHelper.GetParent(current);
        }

        CardClicked?.Invoke(this, Device);
    }

    private void PowerButton_Click(object sender, RoutedEventArgs e)
    {
        if (Device is null) return;
        PowerToggled?.Invoke(this, Device);
    }

    private void CurtainToggleButton_Click(object sender, RoutedEventArgs e)
    {
        if (Device is null || !Device.HasCurtainQuickToggle) return;
        Device.ToggleCurtainOpenClose();
        var desc = Device.IsCurtainOpen ? $"{Device.Name} 已全开" : $"{Device.Name} 已全关";
        DeviceInlineUpdated?.Invoke(this, (Device, desc, DeviceControlKind.CurtainPosition, false));
    }

    private void TempDown_Click(object sender, RoutedEventArgs e)
    {
        if (Device is null) return;
        TemperatureStepped?.Invoke(this, (Device, -0.5));
    }

    private void TempUp_Click(object sender, RoutedEventArgs e)
    {
        if (Device is null) return;
        TemperatureStepped?.Invoke(this, (Device, 0.5));
    }

    private void BrightnessSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isUpdatingFromModel || Device is null) return;
        var val = (int)Math.Round(e.NewValue);
        Device.Brightness = val;
        if (!Device.IsOn) Device.IsOn = true;
        DeviceInlineUpdated?.Invoke(this, (Device, $"{Device.Name} 亮度已调至 {val}%", DeviceControlKind.Brightness, true));
    }

    private void CurtainSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isUpdatingFromModel || Device is null) return;
        var val = (int)Math.Round(e.NewValue);
        Device.SetCurtainPositionAndSync(val);
        DeviceInlineUpdated?.Invoke(this, (Device, $"{Device.Name} 开合度已设为 {val}%", DeviceControlKind.CurtainPosition, true));
    }

    private void VacuumStart_Click(object sender, RoutedEventArgs e)
    {
        if (Device is null) return;
        if (Device.VacuumStatus == VacuumStatus.Cleaning)
        {
            Device.VacuumStatus = VacuumStatus.Paused;
            Device.IsOn = false;
            DeviceInlineUpdated?.Invoke(this, (Device, $"{Device.Name} 已暂停清扫", DeviceControlKind.VacuumPause, false));
        }
        else
        {
            Device.VacuumStatus = VacuumStatus.Cleaning;
            Device.IsOn = true;
            DeviceInlineUpdated?.Invoke(this, (Device, $"{Device.Name} 开始全屋清扫", DeviceControlKind.VacuumStart, false));
        }
    }

    private void VacuumDock_Click(object sender, RoutedEventArgs e)
    {
        if (Device is null) return;
        Device.VacuumStatus = VacuumStatus.Returning;
        Device.IsOn = false;
        DeviceInlineUpdated?.Invoke(this, (Device, $"{Device.Name} 正在返回基站充电", DeviceControlKind.VacuumDock, false));
    }

    private void SpeakerPlay_Click(object sender, RoutedEventArgs e)
    {
        if (Device is null) return;
        Device.IsPlaying = !Device.IsPlaying;
        if (Device.IsPlaying) Device.IsOn = true;
        DeviceInlineUpdated?.Invoke(this, (Device, $"{Device.Name} {(Device.IsPlaying ? "开始播放" : "已暂停")}", DeviceControlKind.SpeakerPlayPause, false));
    }

    private void SpeakerVolumeSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isUpdatingFromModel || Device is null) return;
        Device.Volume = (int)Math.Round(e.NewValue);
        DeviceInlineUpdated?.Invoke(this, (Device, string.Empty, DeviceControlKind.Volume, true));
    }
}
