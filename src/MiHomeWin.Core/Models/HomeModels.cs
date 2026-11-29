using CommunityToolkit.Mvvm.ComponentModel;

namespace MiHomeWin.Core.Models;

public sealed class SmartHome
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string AddressHint { get; init; } = string.Empty;
    public int MemberCount { get; init; } = 3;
}

public partial class Room : ObservableObject
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string IconGlyph { get; init; } = "\uE80F";
    public bool IsSpecialFilter { get; init; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActiveCountLabel))]
    private int _activeDeviceCount;

    [ObservableProperty]
    private int _totalDeviceCount;

    public string ActiveCountLabel => ActiveDeviceCount > 0 ? $"{ActiveDeviceCount} 开启" : "全关";
}

public partial class EnvironmentSummary : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemperatureDisplay))]
    private double _averageTemperature = 24.5;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HumidityDisplay))]
    private int _averageHumidity = 50;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Pm25Display))]
    private int _pm25 = 14;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Pm25Display))]
    private string _airQualityLabel = "优";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActiveLightsDisplay))]
    private int _activeLightsCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActiveDevicesDisplay))]
    private int _activeDevicesCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActiveDevicesDisplay))]
    private int _totalOnlineDevicesCount;

    [ObservableProperty]
    private string _securityStatus = "安防已布防";

    public string TemperatureDisplay => $"{AverageTemperature:0.0}°C";
    public string HumidityDisplay => $"{AverageHumidity}%";
    public string Pm25Display => $"PM2.5 {Pm25} · {AirQualityLabel}";
    public string ActiveLightsDisplay => ActiveLightsCount > 0 ? $"{ActiveLightsCount} 盏灯开启" : "灯光已全关";
    public string ActiveDevicesDisplay => $"{ActiveDevicesCount}/{TotalOnlineDevicesCount} 运行中";
}

public enum ActivityCategory
{
    All,
    Device,
    Scene,
    Security
}

public sealed class ActivityLogEntry
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..8];
    public DateTime Timestamp { get; init; } = DateTime.Now;
    public ActivityCategory Category { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Detail { get; init; } = string.Empty;
    public string RoomName { get; init; } = "全屋";
    public string AccentKey { get; init; } = "MiGreen";

    public string TimeText => Timestamp.ToString("HH:mm:ss");
    public string DateGroupText => Timestamp.Date == DateTime.Today ? "今天" : Timestamp.ToString("MM-dd");
    public string CategoryBadge => Category switch
    {
        ActivityCategory.Device => "设备控制",
        ActivityCategory.Scene => "场景执行",
        ActivityCategory.Security => "安防动态",
        _ => "系统"
    };
}
