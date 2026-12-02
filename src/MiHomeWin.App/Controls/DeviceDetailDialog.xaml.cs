using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using MiHomeWin.App.Helpers;
using MiHomeWin.Core.Models;
using MiHomeWin.Core.Services;
using MiHomeWin.Core.ViewModels;

namespace MiHomeWin.App.Controls;

public sealed partial class DeviceDetailDialog : ContentDialog
{
    private readonly SmartDevice _device;
    private readonly HomeViewModel _homeVm;
    private bool _isSyncing = true;

    public DeviceDetailDialog(SmartDevice device, HomeViewModel homeVm)
    {
        _device = device;
        _homeVm = homeVm;
        _isSyncing = true;
        InitializeComponent();
        Loaded += (_, _) => RenderAll();
        ActualThemeChanged += (_, _) => RenderAll();
        RenderAll();
    }

    private void RenderAll()
    {
        _isSyncing = true;
        try
        {
            var isDark = VisualAccentHelper.IsDarkTheme(this);
            var accentBrush = VisualAccentHelper.GetAccentBrush(_device.AccentGroup, isDark);
            var softBrush = VisualAccentHelper.GetSoftAccentBrush(_device.AccentGroup, isDark);

            TitleText.Text = _device.Name;
            SubTitleText.Text = $"{_device.RoomName} · {_device.StatusSummary}";
            FooterModelText.Text = _device.ModelSubtitle;

            HeaderIconPath.Data = VisualAccentHelper.ResolveIconGeometry(_device.IconKey);
            HeaderIconBox.Background = _device.IsActiveVisual ? softBrush : VisualAccentHelper.GetThemeBrush(this, "MiSubtleSurfaceBrush");
            HeaderIconPath.Fill = _device.IsActiveVisual ? accentBrush : VisualAccentHelper.GetThemeBrush(this, "MiTextSecondaryBrush");

            FavoriteIcon.Glyph = _device.IsFavorite ? "\uE735" : "\uE734";
            FavoriteIcon.Foreground = _device.IsFavorite
                ? new SolidColorBrush(VisualAccentHelper.ParseHexColor("#F59E0B", Colors.Gold))
                : VisualAccentHelper.GetThemeBrush(this, "MiTextSecondaryBrush");

            HeaderPowerBtn.Visibility = _device.HasPowerToggle && _device.IsOnline ? Visibility.Visible : Visibility.Collapsed;
            HeaderPowerBtn.Background = _device.IsOn ? accentBrush : VisualAccentHelper.GetThemeBrush(this, "MiPowerOffBgBrush");
            HeaderPowerBtn.Foreground = _device.IsOn
                ? new SolidColorBrush(Colors.White)
                : VisualAccentHelper.GetThemeBrush(this, "MiPowerOffFgBrush");

            // Hide all panels first
            LightingPanel.Visibility = Visibility.Collapsed;
            AcPanel.Visibility = Visibility.Collapsed;
            CurtainPanel.Visibility = Visibility.Collapsed;
            PurifierPanel.Visibility = Visibility.Collapsed;
            VacuumPanel.Visibility = Visibility.Collapsed;
            MediaPanel.Visibility = Visibility.Collapsed;
            GenericInfoPanel.Visibility = Visibility.Collapsed;

            if (_device.IsLight)
            {
                LightingPanel.Visibility = Visibility.Visible;
                RenderLightPanel();
            }
            else if (_device.Type == DeviceType.AirConditioner)
            {
                AcPanel.Visibility = Visibility.Visible;
                RenderAcPanel(accentBrush);
            }
            else if (_device.Type == DeviceType.Curtain)
            {
                CurtainPanel.Visibility = Visibility.Visible;
                RenderCurtainPanel();
            }
            else if (_device.Type == DeviceType.AirPurifier)
            {
                PurifierPanel.Visibility = Visibility.Visible;
                RenderPurifierPanel(accentBrush);
            }
            else if (_device.Type == DeviceType.RobotVacuum)
            {
                VacuumPanel.Visibility = Visibility.Visible;
                RenderVacuumPanel();
            }
            else if (_device.Type is DeviceType.SmartSpeaker or DeviceType.SmartTv)
            {
                MediaPanel.Visibility = Visibility.Visible;
                RenderMediaPanel();
            }
            else
            {
                GenericInfoPanel.Visibility = Visibility.Visible;
                GenericPrimaryMetric.Text = _device.IsOnline ? _device.StatusSummary : "设备当前离线";
                GenericSecondaryMetric.Text = _device.Type == DeviceType.SmartLock
                    ? $"电池电量 {_device.BatteryPercent}% · 最近记录：{_device.LastEventTime}"
                    : _device.Type == DeviceType.TempHumiditySensor
                        ? $"实时温度 {_device.CurrentTemperature:0.0}°C · 相对湿度 {_device.Humidity}% · 电量 {_device.BatteryPercent}%"
                        : _device.ModelSubtitle;
            }
        }
        finally
        {
            _isSyncing = false;
        }
    }

    private void RenderLightPanel()
    {
        DialogBrightnessSlider.Value = _device.Brightness;
        DialogKelvinSlider.Value = _device.ColorTemperature;
        LightBrightnessReadout.Text = $"{_device.Brightness}%";
        LightKelvinReadout.Text = $"{_device.ColorTemperature}K";
        LightBigPercentText.Text = _device.IsOn ? $"{_device.Brightness}%" : "已关闭";
        LightBigKelvinText.Text = _device.IsOn ? $"{_device.ColorTemperature}K" : "点击开关点亮";

        var previewColor = _device.IsOn
            ? VisualAccentHelper.KelvinToPreviewColor(_device.ColorTemperature)
            : Windows.UI.Color.FromArgb(255, 196, 204, 218);

        var intensity = _device.IsOn ? 0.35 + (_device.Brightness / 100.0) * 0.65 : 0.3;
        LightHaloInner.Fill = new SolidColorBrush(previewColor);
        LightHaloInner.Opacity = intensity;
        LightHaloOuter.Fill = new SolidColorBrush(previewColor);
        LightHaloOuter.Opacity = _device.IsOn ? intensity * 0.4 : 0.1;
    }

    private void RenderAcPanel(SolidColorBrush accentBrush)
    {
        AcDialogTempText.Text = _device.TargetTempLabel;
        AcDialogRoomMeta.Text = $"当前室温 {_device.CurrentTemperature:0.0}°C · 湿度 {_device.Humidity}% · {_device.AcModeDisplay} · {_device.FanSpeedDisplay}";

        StyleOptionButton(AcModeCoolBtn, _device.AcMode == AcMode.Cool, accentBrush);
        StyleOptionButton(AcModeHeatBtn, _device.AcMode == AcMode.Heat, accentBrush);
        StyleOptionButton(AcModeDryBtn, _device.AcMode == AcMode.Dry, accentBrush);
        StyleOptionButton(AcModeFanBtn, _device.AcMode == AcMode.Fan, accentBrush);
        StyleOptionButton(AcModeAutoBtn, _device.AcMode == AcMode.Auto, accentBrush);

        StyleOptionButton(FanAutoBtn, _device.FanSpeed == FanSpeed.Auto, accentBrush);
        StyleOptionButton(FanLowBtn, _device.FanSpeed == FanSpeed.Low, accentBrush);
        StyleOptionButton(FanMedBtn, _device.FanSpeed == FanSpeed.Medium, accentBrush);
        StyleOptionButton(FanHighBtn, _device.FanSpeed == FanSpeed.High, accentBrush);
    }

    private void RenderCurtainPanel()
    {
        DialogCurtainSlider.Value = _device.CurtainPosition;
        CurtainDialogReadout.Text = $"{_device.CurtainPosition}%";
        CurtainCenterLabel.Text = _device.CurtainPosition == 0
            ? "窗帘已完全闭合"
            : _device.CurtainPosition == 100
                ? "窗帘已完全拉开"
                : $"已开启 {_device.CurtainPosition}%";

        // 0% open => each drape covers half (~196px); 100% open => each drape shrinks to 24px
        double closedHalfWidth = 198.0;
        double minDrapeWidth = 24.0;
        double drapeWidth = minDrapeWidth + (closedHalfWidth - minDrapeWidth) * ((100.0 - _device.CurtainPosition) / 100.0);
        LeftDrape.Width = drapeWidth;
        RightDrape.Width = drapeWidth;
        CurtainPauseBtn.IsEnabled = _device.SupportsCurtainPause;
    }

    private void RenderPurifierPanel(SolidColorBrush accentBrush)
    {
        PurifierPmText.Text = _device.Pm25.ToString();
        PurifierGradeText.Text = $"空气质量 {_device.AirQualityGrade} · 当前模式：{_device.PurifierModeDisplay}";
        StyleOptionButton(PurifierAutoBtn, _device.PurifierMode == PurifierMode.Auto, accentBrush);
        StyleOptionButton(PurifierSleepBtn, _device.PurifierMode == PurifierMode.Sleep, accentBrush);
        StyleOptionButton(PurifierStrongBtn, _device.PurifierMode == PurifierMode.Strong, accentBrush);
    }

    private void RenderVacuumPanel()
    {
        VacuumStatusText.Text = _device.VacuumStatusDisplay;
        VacuumAreaText.Text = $"{_device.CleanedAreaSqm:0.0} m²";
        VacuumBatteryText.Text = $"{_device.BatteryPercent}%";
        VacuumDialogCleanBtn.Content = _device.VacuumStatus == VacuumStatus.Cleaning ? "暂停清扫" : "开始全屋清扫";
    }

    private void RenderMediaPanel()
    {
        MediaTrackTitle.Text = _device.Type == DeviceType.SmartSpeaker ? _device.CurrentTrack : (_device.IsOn ? "HDMI 1 · 4K HDR 信号" : "电视已待机");
        MediaPlayIcon.Glyph = _device.IsPlaying ? "\uE769" : "\uE768";
        DialogVolumeSlider.Value = _device.Volume;
        MediaVolumeReadout.Text = $"{_device.Volume}%";
    }

    private void StyleOptionButton(Button btn, bool active, SolidColorBrush accentBrush)
    {
        if (active)
        {
            btn.Background = accentBrush;
            btn.Foreground = new SolidColorBrush(Colors.White);
            btn.BorderThickness = new Thickness(0);
        }
        else
        {
            btn.Background = VisualAccentHelper.GetThemeBrush(this, "MiSubtleSurfaceBrush");
            btn.Foreground = VisualAccentHelper.GetThemeBrush(this, "MiTextPrimaryBrush");
            btn.BorderThickness = new Thickness(0);
        }
    }

    private void HeaderPowerBtn_Click(object sender, RoutedEventArgs e)
    {
        _homeVm.ToggleDevicePower(_device);
        RenderAll();
    }

    private void FavoriteBtn_Click(object sender, RoutedEventArgs e)
    {
        _device.IsFavorite = !_device.IsFavorite;
        _homeVm.NotifyDeviceModified(_device, _device.IsFavorite ? $"已将「{_device.Name}」设为常用设备" : $"已取消「{_device.Name}」常用置顶");
        RenderAll();
    }

    private void DialogBrightnessSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isSyncing || _device is null) return;
        _device.Brightness = (int)Math.Round(e.NewValue);
        if (!_device.IsOn) _device.IsOn = true;
        _homeVm.NotifyDeviceModified(_device, controlKind: DeviceControlKind.Brightness, debounce: true);
        RenderAll();
    }

    private void DialogKelvinSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isSyncing || _device is null) return;
        _device.ColorTemperature = (int)Math.Round(e.NewValue);
        if (!_device.IsOn) _device.IsOn = true;
        _homeVm.NotifyDeviceModified(_device, controlKind: DeviceControlKind.ColorTemperature, debounce: true);
        RenderAll();
    }

    private void ApplyLightPreset(string name, int brightness, int kelvin)
    {
        _device.IsOn = true;
        _device.LightPreset = name;
        _device.Brightness = brightness;
        _device.ColorTemperature = kelvin;
        _homeVm.NotifyDeviceModified(_device, $"{_device.Name} 切换至「{name}」灯光预设", DeviceControlKind.LightPreset);
        RenderAll();
    }

    private void PresetRead_Click(object sender, RoutedEventArgs e) => ApplyLightPreset("阅读", 92, 5000);
    private void PresetWarm_Click(object sender, RoutedEventArgs e) => ApplyLightPreset("温馨", 65, 3300);
    private void PresetMovie_Click(object sender, RoutedEventArgs e) => ApplyLightPreset("影院", 18, 2800);
    private void PresetNight_Click(object sender, RoutedEventArgs e) => ApplyLightPreset("夜灯", 8, 2700);

    private void AcTempDown_Click(object sender, RoutedEventArgs e)
    {
        _homeVm.AdjustDeviceTemperature(_device, -0.5);
        RenderAll();
    }

    private void AcTempUp_Click(object sender, RoutedEventArgs e)
    {
        _homeVm.AdjustDeviceTemperature(_device, 0.5);
        RenderAll();
    }

    private void AcModeBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag && Enum.TryParse<AcMode>(tag, out var mode))
        {
            _device.IsOn = true;
            _device.AcMode = mode;
            _homeVm.NotifyDeviceModified(_device, $"{_device.Name} 切换为{_device.AcModeDisplay}模式", DeviceControlKind.AcMode);
            RenderAll();
        }
    }

    private void AcFanBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag && Enum.TryParse<FanSpeed>(tag, out var fan))
        {
            _device.IsOn = true;
            _device.FanSpeed = fan;
            _homeVm.NotifyDeviceModified(_device, $"{_device.Name} 风速调整为{_device.FanSpeedDisplay}", DeviceControlKind.FanSpeed);
            RenderAll();
        }
    }

    private void DialogCurtainSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isSyncing || _device is null) return;
        _device.SetCurtainPositionAndSync((int)Math.Round(e.NewValue));
        _homeVm.NotifyDeviceModified(_device, controlKind: DeviceControlKind.CurtainPosition, debounce: true);
        RenderAll();
    }

    private void CurtainFullOpen_Click(object sender, RoutedEventArgs e)
    {
        _device.SetCurtainPositionAndSync(100);
        _homeVm.NotifyDeviceModified(_device, $"{_device.Name} 已全开", DeviceControlKind.CurtainPosition);
        RenderAll();
    }

    private void CurtainPause_Click(object sender, RoutedEventArgs e)
    {
        if (!_device.SupportsCurtainPause) return;
        _homeVm.NotifyDeviceModified(_device, $"{_device.Name} 已暂停", DeviceControlKind.CurtainPause);
    }

    private void CurtainHalf_Click(object sender, RoutedEventArgs e)
    {
        _device.SetCurtainPositionAndSync(50);
        _homeVm.NotifyDeviceModified(_device, $"{_device.Name} 已开至 50%", DeviceControlKind.CurtainPosition);
        RenderAll();
    }

    private void CurtainClose_Click(object sender, RoutedEventArgs e)
    {
        _device.SetCurtainPositionAndSync(0);
        _homeVm.NotifyDeviceModified(_device, $"{_device.Name} 已关闭", DeviceControlKind.CurtainPosition);
        RenderAll();
    }

    private void PurifierMode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag && Enum.TryParse<PurifierMode>(tag, out var mode))
        {
            _device.IsOn = true;
            _device.PurifierMode = mode;
            _homeVm.NotifyDeviceModified(_device, $"{_device.Name} 切换为{_device.PurifierModeDisplay}净化", DeviceControlKind.PurifierMode);
            RenderAll();
        }
    }

    private void VacuumDialogClean_Click(object sender, RoutedEventArgs e)
    {
        if (_device.VacuumStatus == VacuumStatus.Cleaning)
        {
            _device.VacuumStatus = VacuumStatus.Paused;
            _device.IsOn = false;
            _homeVm.NotifyDeviceModified(_device, $"{_device.Name} 已暂停清扫", DeviceControlKind.VacuumPause);
        }
        else
        {
            _device.VacuumStatus = VacuumStatus.Cleaning;
            _device.IsOn = true;
            _homeVm.NotifyDeviceModified(_device, $"{_device.Name} 开始全屋清扫", DeviceControlKind.VacuumStart);
        }
        RenderAll();
    }

    private void VacuumDialogDock_Click(object sender, RoutedEventArgs e)
    {
        _device.VacuumStatus = VacuumStatus.Returning;
        _device.IsOn = false;
        _homeVm.NotifyDeviceModified(_device, $"{_device.Name} 正在返回基站充电", DeviceControlKind.VacuumDock);
        RenderAll();
    }

    private void MediaPlayToggle_Click(object sender, RoutedEventArgs e)
    {
        _device.IsPlaying = !_device.IsPlaying;
        if (_device.IsPlaying) _device.IsOn = true;
        _homeVm.NotifyDeviceModified(_device, $"{_device.Name} {(_device.IsPlaying ? "开始播放" : "已暂停")}", DeviceControlKind.SpeakerPlayPause);
        RenderAll();
    }

    private void DialogVolumeSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isSyncing || _device is null) return;
        _device.Volume = (int)Math.Round(e.NewValue);
        _homeVm.NotifyDeviceModified(_device, controlKind: DeviceControlKind.Volume, debounce: true);
        RenderAll();
    }

    private async void MiotDebugRead_Click(object sender, RoutedEventArgs e)
    {
        if (!_device.IsProtocolDevice)
        {
            DebugOutputText.Text = "当前设备缺少协议 DID。";
            return;
        }

        if (!ushort.TryParse(DebugSiidBox.Text.Trim(), out var siid) ||
            !ushort.TryParse(DebugPiidBox.Text.Trim(), out var piid))
        {
            DebugOutputText.Text = "siid 和 piid 必须为正整数。";
            return;
        }

        DebugOutputText.Text = "正在经米家云端读取属性...";
        try
        {
            using var doc = await _homeVm.ReadRawMiotPropertyAsync(_device.ProtocolDid, siid, piid);
            DebugOutputText.Text = doc is not null
                ? JsonSerializer.Serialize(doc.RootElement, new JsonSerializerOptions { WriteIndented = true })
                : "无响应";
        }
        catch (Exception ex)
        {
            DebugOutputText.Text = $"读取失败：{ex.Message}";
        }
    }

    private async void MiotDebugWrite_Click(object sender, RoutedEventArgs e)
    {
        if (!_device.IsProtocolDevice)
        {
            DebugOutputText.Text = "当前设备缺少协议 DID。";
            return;
        }

        if (!ushort.TryParse(DebugSiidBox.Text.Trim(), out var siid) ||
            !ushort.TryParse(DebugPiidBox.Text.Trim(), out var piid))
        {
            DebugOutputText.Text = "siid 和 piid 必须为正整数。";
            return;
        }

        JsonNode? parsedValue;
        try
        {
            parsedValue = JsonNode.Parse(DebugValueBox.Text.Trim());
        }
        catch (Exception ex)
        {
            DebugOutputText.Text = $"JSON 值解析失败：{ex.Message}";
            return;
        }

        DebugOutputText.Text = "正在经米家云端写入属性...";
        try
        {
            using var doc = await _homeVm.WriteRawMiotPropertyAsync(_device.ProtocolDid, siid, piid, parsedValue);
            DebugOutputText.Text = doc is not null
                ? JsonSerializer.Serialize(doc.RootElement, new JsonSerializerOptions { WriteIndented = true })
                : "无响应";
        }
        catch (Exception ex)
        {
            DebugOutputText.Text = $"写入失败：{ex.Message}";
        }
    }
}
