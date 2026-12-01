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

public sealed partial class HeroClimateCardControl : UserControl
{
    private static readonly string[] SampleTracks =
    [
        "午后爵士钢琴 · 空间音频",
        "米家白噪音 · 林间细雨",
        "City Pop 晚风精选",
        "莫扎特晚安协奏曲"
    ];

    public static readonly DependencyProperty DeviceProperty = DependencyProperty.Register(
        nameof(Device),
        typeof(SmartDevice),
        typeof(HeroClimateCardControl),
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

    private bool _isUpdating;
    private int _trackIndex;

    public HeroClimateCardControl()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            Unsubscribe(Device);
            Subscribe(Device);
            RenderState();
        };
        ActualThemeChanged += (_, _) => { if (IsLoaded) RenderState(); };
        Unloaded += (_, _) => Unsubscribe(Device);
    }

    private static void OnDeviceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not HeroClimateCardControl control) return;
        control.Unsubscribe(e.OldValue as SmartDevice);
        control.Subscribe(e.NewValue as SmartDevice);
        control.RenderState();
    }

    private void Subscribe(SmartDevice? device)
    {
        if (device is not null) device.PropertyChanged += Device_PropertyChanged;
    }

    private void Unsubscribe(SmartDevice? device)
    {
        if (device is not null) device.PropertyChanged -= Device_PropertyChanged;
    }

    private void Device_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (DispatcherQueue.HasThreadAccess)
        {
            RenderState();
        }
        else
        {
            DispatcherQueue.TryEnqueue(RenderState);
        }
    }

    private void RenderState()
    {
        var device = Device;
        if (device is null) return;

        _isUpdating = true;
        try
        {
            var isDark = VisualAccentHelper.IsDarkTheme(this);
            var accentBrush = VisualAccentHelper.GetAccentBrush(device.AccentGroup, isDark);
            var softBrush = VisualAccentHelper.GetSoftAccentBrush(device.AccentGroup, isDark);

            DeviceNameText.Text = device.Name;
            RoomText.Text = device.RoomName;
            SubtitleText.Text = device.StatusSummary;
            DeviceIconPath.Data = VisualAccentHelper.ResolveIconGeometry(device.IconKey);

            if (device.IsOn && device.IsOnline)
            {
                IconContainer.Background = softBrush;
                DeviceIconPath.Fill = accentBrush;
                PowerButton.Background = accentBrush;
                PowerButton.Foreground = new SolidColorBrush(Colors.White);
                HeroRoot.Background = BuildHeroGradient(device.AccentGroup, isDark);
            }
            else
            {
                IconContainer.Background = VisualAccentHelper.GetThemeBrush(this, "MiSubtleSurfaceBrush");
                DeviceIconPath.Fill = VisualAccentHelper.GetThemeBrush(this, "MiTextSecondaryBrush");
                PowerButton.Background = VisualAccentHelper.GetThemeBrush(this, "MiPowerOffBgBrush");
                PowerButton.Foreground = VisualAccentHelper.GetThemeBrush(this, "MiPowerOffFgBrush");
                HeroRoot.Background = VisualAccentHelper.GetThemeBrush(this, "MiCardInactiveBrush");
            }

            var isAc = device.Type == DeviceType.AirConditioner;
            AcModeRow.Visibility = isAc ? Visibility.Visible : Visibility.Collapsed;
            AcRightPanel.Visibility = isAc ? Visibility.Visible : Visibility.Collapsed;
            SpeakerMetaRow.Visibility = !isAc ? Visibility.Visible : Visibility.Collapsed;
            SpeakerRightPanel.Visibility = !isAc ? Visibility.Visible : Visibility.Collapsed;

            if (isAc)
            {
                BigTempText.Text = device.TargetTempLabel;
                StyleModeButton(ModeCoolBtn, device.IsOn && device.AcMode == AcMode.Cool, accentBrush);
                StyleModeButton(ModeHeatBtn, device.IsOn && device.AcMode == AcMode.Heat, accentBrush);
                StyleModeButton(ModeDryBtn, device.IsOn && device.AcMode == AcMode.Dry, accentBrush);
                StyleModeButton(ModeAutoBtn, device.IsOn && device.AcMode == AcMode.Auto, accentBrush);
            }
            else
            {
                TrackNameText.Text = device.CurrentTrack;
                HeroVolumeSlider.Value = device.Volume;
                HeroVolumeText.Text = $"{device.Volume}%";
                HeroPlayIcon.Glyph = device.IsPlaying ? "\uE769" : "\uE768";
                HeroPlayBtn.Background = accentBrush;
                HeroVolumeSlider.Resources["SliderTrackValueFill"] = accentBrush;
                HeroVolumeSlider.Resources["SliderTrackValueFillPointerOver"] = accentBrush;
                HeroVolumeSlider.Resources["SliderTrackValueFillPressed"] = accentBrush;
                HeroVolumeSlider.Resources["SliderThumbBackground"] = accentBrush;
                HeroVolumeSlider.Resources["SliderThumbBackgroundPointerOver"] = accentBrush;
                HeroVolumeSlider.Resources["SliderThumbBackgroundPressed"] = accentBrush;
                HeroVolumeSlider.Foreground = accentBrush;
            }
        }
        finally
        {
            _isUpdating = false;
        }
    }

    private void StyleModeButton(Button btn, bool active, SolidColorBrush accentBrush)
    {
        if (active)
        {
            btn.Background = accentBrush;
            btn.Foreground = new SolidColorBrush(Colors.White);
        }
        else
        {
            btn.Background = VisualAccentHelper.GetThemeBrush(this, "MiSubtleSurfaceBrush");
            btn.Foreground = VisualAccentHelper.GetThemeBrush(this, "MiTextSecondaryBrush");
        }
    }

    private static Brush BuildHeroGradient(string accentGroup, bool isDark)
    {
        var baseSurface = isDark
            ? Color.FromArgb(255, 28, 33, 42)
            : Color.FromArgb(255, 255, 255, 255);
        var tint = (accentGroup, isDark) switch
        {
            ("Climate", false) => Color.FromArgb(255, 238, 247, 255),
            ("Climate", true) => Color.FromArgb(255, 20, 36, 54),
            ("Curtain", false) => Color.FromArgb(255, 242, 243, 255),
            ("Curtain", true) => Color.FromArgb(255, 29, 31, 52),
            (_, false) => Color.FromArgb(255, 238, 251, 247),
            (_, true) => Color.FromArgb(255, 20, 42, 38)
        };

        return new LinearGradientBrush
        {
            StartPoint = new Windows.Foundation.Point(0, 0),
            EndPoint = new Windows.Foundation.Point(1, 1),
            GradientStops =
            {
                new GradientStop { Color = tint, Offset = 0 },
                new GradientStop { Color = baseSurface, Offset = 0.8 }
            }
        };
    }

    private void HeroRoot_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        HeroRoot.BorderBrush = VisualAccentHelper.GetThemeBrush(this, "MiCardHoverBorderBrush");
    }

    private void HeroRoot_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        HeroRoot.BorderBrush = VisualAccentHelper.GetThemeBrush(this, "MiCardBorderBrush");
    }

    private void HeroRoot_Tapped(object sender, TappedRoutedEventArgs e)
    {
        if (Device is null) return;
        var current = e.OriginalSource as DependencyObject;
        while (current is not null && current != HeroRoot)
        {
            if (current is ButtonBase or Slider) return;
            current = VisualTreeHelper.GetParent(current);
        }
        CardClicked?.Invoke(this, Device);
    }

    private void PowerButton_Click(object sender, RoutedEventArgs e)
    {
        if (Device is not null) PowerToggled?.Invoke(this, Device);
    }

    private void TempDown_Click(object sender, RoutedEventArgs e)
    {
        if (Device is not null) TemperatureStepped?.Invoke(this, (Device, -0.5));
    }

    private void TempUp_Click(object sender, RoutedEventArgs e)
    {
        if (Device is not null) TemperatureStepped?.Invoke(this, (Device, 0.5));
    }

    private void SetAcMode(AcMode mode)
    {
        if (Device is null) return;
        Device.IsOn = true;
        Device.AcMode = mode;
        DeviceInlineUpdated?.Invoke(this, (Device, $"{Device.Name} 已切换为{Device.AcModeDisplay}模式", DeviceControlKind.AcMode, false));
    }

    private void ModeCool_Click(object sender, RoutedEventArgs e) => SetAcMode(AcMode.Cool);
    private void ModeHeat_Click(object sender, RoutedEventArgs e) => SetAcMode(AcMode.Heat);
    private void ModeDry_Click(object sender, RoutedEventArgs e) => SetAcMode(AcMode.Dry);
    private void ModeAuto_Click(object sender, RoutedEventArgs e) => SetAcMode(AcMode.Auto);

    private void SpeakerPlay_Click(object sender, RoutedEventArgs e)
    {
        if (Device is null) return;
        Device.IsPlaying = !Device.IsPlaying;
        if (Device.IsPlaying) Device.IsOn = true;
        DeviceInlineUpdated?.Invoke(this, (Device, $"{Device.Name} {(Device.IsPlaying ? "开始播放" : "已暂停")}", DeviceControlKind.SpeakerPlayPause, false));
    }

    private void SpeakerPrev_Click(object sender, RoutedEventArgs e)
    {
        if (Device is null) return;
        _trackIndex = (_trackIndex - 1 + SampleTracks.Length) % SampleTracks.Length;
        Device.CurrentTrack = SampleTracks[_trackIndex];
        Device.IsOn = true;
        Device.IsPlaying = true;
        DeviceInlineUpdated?.Invoke(this, (Device, $"切换上一曲：{Device.CurrentTrack}", DeviceControlKind.SpeakerPlayPause, false));
    }

    private void SpeakerNext_Click(object sender, RoutedEventArgs e)
    {
        if (Device is null) return;
        _trackIndex = (_trackIndex + 1) % SampleTracks.Length;
        Device.CurrentTrack = SampleTracks[_trackIndex];
        Device.IsOn = true;
        Device.IsPlaying = true;
        DeviceInlineUpdated?.Invoke(this, (Device, $"切换下一曲：{Device.CurrentTrack}", DeviceControlKind.SpeakerPlayPause, false));
    }

    private void HeroVolumeSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isUpdating || Device is null) return;
        Device.Volume = (int)Math.Round(e.NewValue);
        DeviceInlineUpdated?.Invoke(this, (Device, string.Empty, DeviceControlKind.Volume, true));
    }
}
