using CommunityToolkit.Mvvm.ComponentModel;

namespace MiHomeWin.Core.Models;

public sealed class SceneAction
{
    public string? TargetDeviceId { get; init; }
    public DeviceCategory? TargetCategory { get; init; }
    public string? TargetRoomId { get; init; }
    public string DisplayTitle { get; init; } = string.Empty;
    public string DisplayDetail { get; init; } = string.Empty;
    public bool? SetPower { get; init; }
    public int? SetBrightness { get; init; }
    public int? SetColorTemp { get; init; }
    public double? SetTargetTemp { get; init; }
    public AcMode? SetAcMode { get; init; }
    public PurifierMode? SetPurifierMode { get; init; }
    public int? SetCurtainPosition { get; init; }
    public VacuumStatus? SetVacuumStatus { get; init; }
    public bool? SetSpeakerPlaying { get; init; }
    public int? SetVolume { get; init; }
}

public partial class SmartScene : ObservableObject
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public string IconGlyph { get; init; } = "\uE80F";
    public string AccentHex { get; init; } = "#28C4A0";
    public List<SceneAction> Actions { get; init; } = [];

    [ObservableProperty]
    private string _lastRunText = "随时可执行";

    public int ActionCount => Actions.Count;
    public string ActionCountLabel => $"包含 {Actions.Count} 项联动动作";
}

public partial class AutomationRule : ObservableObject
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Summary { get; init; } = string.Empty;
    public string IconGlyph { get; init; } = "\uE945";
    public string AccentHex { get; init; } = "#3B82F6";
    public string ScheduleWindow { get; init; } = "全天生效";
    public List<string> Triggers { get; init; } = [];
    public List<SceneAction> Actions { get; init; } = [];

    [ObservableProperty]
    private bool _isEnabled = true;

    [ObservableProperty]
    private string _lastTriggeredText = "今天 08:15 已触发";

    public string StatusBadge => IsEnabled ? "运行中" : "已停用";

    partial void OnIsEnabledChanged(bool value)
    {
        OnPropertyChanged(nameof(StatusBadge));
    }
}
