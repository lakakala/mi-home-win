using CommunityToolkit.Mvvm.ComponentModel;
using MiHomeWin.Protocol.Spec;

namespace MiHomeWin.Core.Models;

public enum DeviceType
{
    CeilingLight,
    LightStrip,
    DeskLamp,
    AirConditioner,
    AirPurifier,
    Humidifier,
    Curtain,
    RobotVacuum,
    SmartLock,
    TempHumiditySensor,
    SmartPlug,
    SmartSpeaker,
    SmartTv
}

public enum DeviceCategory
{
    All,
    Lighting,
    Climate,
    Curtain,
    Security,
    Entertainment,
    Appliance
}

public enum AcMode
{
    Cool,
    Heat,
    Dry,
    Fan,
    Auto
}

public enum FanSpeed
{
    Auto,
    Low,
    Medium,
    High
}

public enum PurifierMode
{
    Auto,
    Sleep,
    Strong
}

public enum VacuumStatus
{
    Docked,
    Cleaning,
    Paused,
    Returning
}

public enum VacuumCleanMode
{
    SweepAndMop,
    SweepOnly,
    MopOnly
}

public enum VacuumSuction
{
    Quiet,
    Standard,
    Strong,
    Turbo
}

public partial class SmartDevice : ObservableObject
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..8];

    // Xiaomi Cloud protocol metadata
    public string ProtocolDid { get; init; } = string.Empty;
    public string ProtocolModel { get; init; } = string.Empty;
    public string SpecTypeUrn { get; init; } = string.Empty;
    public string ParentDid { get; init; } = string.Empty;
    public DeviceSpecBinding? SpecBinding { get; set; }
    public bool IsProtocolDevice => !string.IsNullOrEmpty(ProtocolDid);

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _roomId = string.Empty;

    [ObservableProperty]
    private string _roomName = string.Empty;

    [ObservableProperty]
    private string _modelSubtitle = string.Empty;

    public DeviceType Type { get; init; }
    public DeviceCategory Category { get; init; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusSummary))]
    [NotifyPropertyChangedFor(nameof(IsActiveVisual))]
    [NotifyPropertyChangedFor(nameof(CanTogglePower))]
    private bool _isOnline = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusSummary))]
    [NotifyPropertyChangedFor(nameof(IsActiveVisual))]
    [NotifyPropertyChangedFor(nameof(MetricBadgeText))]
    private bool _isOn;

    [ObservableProperty]
    private bool _isFavorite;

    [ObservableProperty]
    private bool _isFeaturedLargeCard;

    // Lighting
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusSummary))]
    [NotifyPropertyChangedFor(nameof(BrightnessLabel))]
    private int _brightness = 80;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusSummary))]
    [NotifyPropertyChangedFor(nameof(ColorTempLabel))]
    private int _colorTemperature = 4000;

    [ObservableProperty]
    private string _lightPreset = "日常";

    // Climate
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusSummary))]
    [NotifyPropertyChangedFor(nameof(TargetTempLabel))]
    private double _targetTemperature = 25.0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusSummary))]
    [NotifyPropertyChangedFor(nameof(MetricBadgeText))]
    private double _currentTemperature = 24.5;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusSummary))]
    [NotifyPropertyChangedFor(nameof(MetricBadgeText))]
    private int _humidity = 50;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusSummary))]
    [NotifyPropertyChangedFor(nameof(AcModeDisplay))]
    private AcMode _acMode = AcMode.Cool;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FanSpeedDisplay))]
    private FanSpeed _fanSpeed = FanSpeed.Auto;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusSummary))]
    [NotifyPropertyChangedFor(nameof(AirQualityGrade))]
    [NotifyPropertyChangedFor(nameof(MetricBadgeText))]
    private int _pm25 = 14;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusSummary))]
    [NotifyPropertyChangedFor(nameof(PurifierModeDisplay))]
    private PurifierMode _purifierMode = PurifierMode.Auto;

    // Curtain (0 = closed, 100 = open)
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusSummary))]
    [NotifyPropertyChangedFor(nameof(CurtainPositionLabel))]
    [NotifyPropertyChangedFor(nameof(IsCurtainOpen))]
    private int _curtainPosition = 80;

    // Robot Vacuum
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusSummary))]
    [NotifyPropertyChangedFor(nameof(VacuumStatusDisplay))]
    private VacuumStatus _vacuumStatus = VacuumStatus.Docked;

    [ObservableProperty]
    private VacuumCleanMode _vacuumCleanMode = VacuumCleanMode.SweepAndMop;

    [ObservableProperty]
    private VacuumSuction _vacuumSuction = VacuumSuction.Standard;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusSummary))]
    private int _batteryPercent = 96;

    [ObservableProperty]
    private double _cleanedAreaSqm = 48.5;

    // Speaker / TV
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusSummary))]
    private int _volume = 42;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusSummary))]
    private bool _isPlaying;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusSummary))]
    private string _currentTrack = "Lo-Fi 居家轻音乐 · 推荐歌单";

    // Lock / Plug / Sensor
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusSummary))]
    private string _lockStateText = "已反锁 · 安全";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusSummary))]
    private double _powerWatts = 18.4;

    [ObservableProperty]
    private string _lastEventTime = "10 分钟前";

    // Value clamping hooks
    partial void OnBrightnessChanged(int value)
    {
        var clamped = Math.Clamp(value, 1, 100);
        if (clamped != value)
        {
            _brightness = clamped;
            OnPropertyChanged(nameof(Brightness));
        }
    }

    partial void OnColorTemperatureChanged(int value)
    {
        var clamped = Math.Clamp(value, 2700, 6500);
        if (clamped != value)
        {
            _colorTemperature = clamped;
            OnPropertyChanged(nameof(ColorTemperature));
        }
    }

    partial void OnTargetTemperatureChanged(double value)
    {
        var rounded = Math.Round(Math.Clamp(value, 16.0, 30.0) * 2.0) / 2.0;
        if (Math.Abs(rounded - value) > 0.001)
        {
            _targetTemperature = rounded;
            OnPropertyChanged(nameof(TargetTemperature));
        }
    }

    partial void OnCurtainPositionChanged(int value)
    {
        var clamped = Math.Clamp(value, 0, 100);
        if (clamped != value)
        {
            _curtainPosition = clamped;
            OnPropertyChanged(nameof(CurtainPosition));
        }
    }

    partial void OnVolumeChanged(int value)
    {
        var clamped = Math.Clamp(value, 0, 100);
        if (clamped != value)
        {
            _volume = clamped;
            OnPropertyChanged(nameof(Volume));
        }
    }

    // Computed capabilities for declarative UI rendering
    public bool IsLight => Type is DeviceType.CeilingLight or DeviceType.LightStrip or DeviceType.DeskLamp;
    public bool HasPowerToggle => Type is not DeviceType.TempHumiditySensor
                                      and not DeviceType.SmartLock
                                      and not DeviceType.Curtain;
    public bool CanTogglePower => IsOnline && HasPowerToggle;
    public bool HasCurtainQuickToggle => Type == DeviceType.Curtain && IsOnline;
    public bool IsCurtainOpen => Type == DeviceType.Curtain && CurtainPosition > 0;
    public bool SupportsCurtainPause => Type == DeviceType.Curtain && IsOnline && SpecBinding?.CurtainMotorControl is not null;
    public bool HasBrightnessSlider => IsLight && IsOnline;
    public bool HasTemperatureStepper => Type == DeviceType.AirConditioner && IsOnline;
    public bool HasCurtainSlider => Type == DeviceType.Curtain && IsOnline;
    public bool HasVacuumQuickActions => Type == DeviceType.RobotVacuum && IsOnline;
    public bool HasSpeakerControls => Type == DeviceType.SmartSpeaker && IsOnline;
    public bool HasSensorMetric => Type is DeviceType.TempHumiditySensor or DeviceType.SmartLock or DeviceType.AirPurifier or DeviceType.SmartPlug;

    public bool IsActiveVisual => IsOnline && (IsOn || Type is DeviceType.TempHumiditySensor or DeviceType.SmartLock);

    public string AccentGroup => Type switch
    {
        DeviceType.CeilingLight or DeviceType.LightStrip or DeviceType.DeskLamp => "Lighting",
        DeviceType.AirConditioner or DeviceType.AirPurifier or DeviceType.Humidifier or DeviceType.TempHumiditySensor => "Climate",
        DeviceType.Curtain or DeviceType.SmartSpeaker or DeviceType.SmartTv => "Curtain",
        DeviceType.SmartLock => "Security",
        _ => "MiGreen"
    };

    public string IconKey => Type switch
    {
        DeviceType.CeilingLight => "IconCeilingLight",
        DeviceType.LightStrip => "IconLightStrip",
        DeviceType.DeskLamp => "IconDeskLamp",
        DeviceType.AirConditioner => "IconAirConditioner",
        DeviceType.AirPurifier => "IconAirPurifier",
        DeviceType.Humidifier => "IconHumidifier",
        DeviceType.Curtain => "IconCurtain",
        DeviceType.RobotVacuum => "IconRobotVacuum",
        DeviceType.SmartLock => "IconSmartLock",
        DeviceType.TempHumiditySensor => "IconSensor",
        DeviceType.SmartPlug => "IconSmartPlug",
        DeviceType.SmartSpeaker => "IconSmartSpeaker",
        DeviceType.SmartTv => "IconSmartTv",
        _ => "IconCeilingLight"
    };

    public string BrightnessLabel => $"{Brightness}%";
    public string ColorTempLabel => $"{ColorTemperature}K";
    public string TargetTempLabel => $"{TargetTemperature:0.0}°C";
    public string CurtainPositionLabel => $"{CurtainPosition}%";

    public string AcModeDisplay => AcMode switch
    {
        AcMode.Cool => "制冷",
        AcMode.Heat => "制热",
        AcMode.Dry => "除湿",
        AcMode.Fan => "送风",
        AcMode.Auto => "自动",
        _ => "制冷"
    };

    public string FanSpeedDisplay => FanSpeed switch
    {
        FanSpeed.Auto => "自动风",
        FanSpeed.Low => "低风",
        FanSpeed.Medium => "中风",
        FanSpeed.High => "强风",
        _ => "自动风"
    };

    public string PurifierModeDisplay => PurifierMode switch
    {
        PurifierMode.Auto => "自动",
        PurifierMode.Sleep => "睡眠",
        PurifierMode.Strong => "强力",
        _ => "自动"
    };

    public string AirQualityGrade => Pm25 switch
    {
        <= 35 => "优",
        <= 75 => "良",
        <= 115 => "轻度",
        _ => "较差"
    };

    public string VacuumStatusDisplay => VacuumStatus switch
    {
        VacuumStatus.Docked => "充电中",
        VacuumStatus.Cleaning => "清扫中",
        VacuumStatus.Paused => "已暂停",
        VacuumStatus.Returning => "回充中",
        _ => "待机"
    };

    public string MetricBadgeText => Type switch
    {
        DeviceType.TempHumiditySensor => $"{CurrentTemperature:0.0}°C · {Humidity}%",
        DeviceType.SmartLock => $"电量 {BatteryPercent}%",
        DeviceType.AirPurifier => $"PM2.5 {Pm25} · {AirQualityGrade}",
        DeviceType.SmartPlug => IsOn ? $"{PowerWatts:0.0} W" : "0.0 W",
        _ => string.Empty
    };

    public string StatusSummary
    {
        get
        {
            if (!IsOnline) return "设备离线";
            return Type switch
            {
                DeviceType.CeilingLight or DeviceType.LightStrip or DeviceType.DeskLamp
                    => IsOn ? $"开启 · 亮度 {Brightness}%" : "已关闭",
                DeviceType.AirConditioner
                    => IsOn ? $"{AcModeDisplay} · {TargetTemperature:0.0}°C · {FanSpeedDisplay}" : $"已关闭 · 室温 {CurrentTemperature:0.0}°C",
                DeviceType.AirPurifier
                    => IsOn ? $"{PurifierModeDisplay} · PM2.5 {Pm25} ({AirQualityGrade})" : $"待机 · PM2.5 {Pm25}",
                DeviceType.Humidifier
                    => IsOn ? $"恒湿中 · 湿度 {Humidity}%" : $"已关闭 · 湿度 {Humidity}%",
                DeviceType.Curtain
                    => CurtainPosition == 0 ? "已关闭" : CurtainPosition == 100 ? "已全开" : $"已开启 {CurtainPosition}%",
                DeviceType.RobotVacuum
                    => $"{VacuumStatusDisplay} · 电量 {BatteryPercent}%",
                DeviceType.SmartLock
                    => LockStateText,
                DeviceType.TempHumiditySensor
                    => $"{CurrentTemperature:0.0}°C · 湿度 {Humidity}%",
                DeviceType.SmartPlug
                    => IsOn ? $"已通电 · {PowerWatts:0.0}W" : "已断电",
                DeviceType.SmartSpeaker
                    => IsOn ? (IsPlaying ? $"播放中 · 音量 {Volume}%" : $"待机 · 音量 {Volume}%") : "已静音待机",
                DeviceType.SmartTv
                    => IsOn ? $"观看中 · 音量 {Volume}%" : "已待机",
                _ => IsOn ? "已开启" : "已关闭"
            };
        }
    }

    public void AdjustTemperature(double delta)
    {
        if (!IsOnline || Type != DeviceType.AirConditioner) return;
        if (!IsOn) IsOn = true;
        TargetTemperature = Math.Clamp(TargetTemperature + delta, 16.0, 30.0);
    }

    public void SetCurtainPositionAndSync(int position)
    {
        if (!IsOnline || Type != DeviceType.Curtain) return;
        CurtainPosition = Math.Clamp(position, 0, 100);
        IsOn = CurtainPosition > 0;
    }

    public void ToggleCurtainOpenClose()
    {
        if (!IsOnline || Type != DeviceType.Curtain) return;
        SetCurtainPositionAndSync(CurtainPosition > 0 ? 0 : 100);
    }

    public void TogglePowerWithSync()
    {
        if (!CanTogglePower) return;
        IsOn = !IsOn;
        if (Type == DeviceType.Curtain)
        {
            CurtainPosition = IsOn ? 100 : 0;
        }
        else if (Type == DeviceType.RobotVacuum)
        {
            VacuumStatus = IsOn ? VacuumStatus.Cleaning : VacuumStatus.Paused;
        }
        else if (Type == DeviceType.SmartSpeaker)
        {
            IsPlaying = IsOn;
        }
    }
}
