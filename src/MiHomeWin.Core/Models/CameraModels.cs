using CommunityToolkit.Mvvm.ComponentModel;

namespace MiHomeWin.Core.Models;

public enum CameraLayoutMode
{
    Grid2x2,
    Focus1Plus3,
    Single
}

public sealed class CameraMotionEvent
{
    public string Time { get; init; } = string.Empty;
    public string Tag { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
}

public partial class CameraFeed : ObservableObject
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string RoomName { get; init; } = string.Empty;
    public string ModelName { get; init; } = string.Empty;
    public string ResolutionBadge { get; init; } = "2.5K HDR";
    public string SceneThemeKey { get; init; } = "LivingRoom";
    public bool SupportsPtz { get; init; } = true;
    public List<CameraMotionEvent> RecentEvents { get; init; } = [];

    [ObservableProperty]
    private bool _isOnline = true;

    [ObservableProperty]
    private bool _isMuted = true;

    [ObservableProperty]
    private bool _isRecording = true;

    [ObservableProperty]
    private int _bitrateKbps = 264;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PtzAngleLabel))]
    private int _panAngle;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PtzAngleLabel))]
    private int _tiltAngle;

    public string BitrateLabel => $"{BitrateKbps} KB/s";
    public string PtzAngleLabel => $"水平 {PanAngle:+#;-#;0}° · 垂直 {TiltAngle:+#;-#;0}°";

    public void MovePtz(int deltaPan, int deltaTilt)
    {
        if (!SupportsPtz) return;
        PanAngle = Math.Clamp(PanAngle + deltaPan, -120, 120);
        TiltAngle = Math.Clamp(TiltAngle + deltaTilt, -45, 45);
    }

    public void ResetPtz()
    {
        PanAngle = 0;
        TiltAngle = 0;
    }
}
