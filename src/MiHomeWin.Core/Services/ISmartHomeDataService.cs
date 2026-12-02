using System.Text.Json;
using System.Text.Json.Nodes;
using MiHomeWin.Core.Models;
using MiHomeWin.Protocol.Cloud;

namespace MiHomeWin.Core.Services;

public sealed class HomeDataset
{
    public required SmartHome Home { get; init; }
    public required List<Room> Rooms { get; init; }
    public required List<SmartDevice> Devices { get; init; }
    public required List<SmartScene> Scenes { get; init; }
    public required List<AutomationRule> Automations { get; init; }
    public required List<CameraFeed> Cameras { get; init; }
    public required List<ActivityLogEntry> InitialLogs { get; init; }
}

public enum DeviceControlKind
{
    Power,
    Brightness,
    ColorTemperature,
    LightPreset,
    TargetTemperature,
    AcMode,
    FanSpeed,
    PurifierMode,
    CurtainPosition,
    CurtainPause,
    VacuumStart,
    VacuumPause,
    VacuumDock,
    SpeakerPlayPause,
    Volume
}

public sealed record DeviceControlRequest(
    SmartDevice Device,
    DeviceControlKind Kind,
    object? Value = null);

/// <summary>
/// Cloud-only data and device control contract backed by the native Xiaomi Cloud protocol.
/// </summary>
public interface ISmartHomeDataService
{
    bool IsConnected { get; }
    MiCloudCredentials? CurrentCredentials { get; }

    void ConfigureCredentials(MiCloudCredentials credentials);
    void Disconnect();

    Task<IReadOnlyList<SmartHome>> GetHomesAsync(CancellationToken cancellationToken = default);
    Task<HomeDataset> LoadHomeDatasetAsync(string homeId, CancellationToken cancellationToken = default);
    Task RefreshDeviceStatesAsync(IEnumerable<SmartDevice> devices, CancellationToken cancellationToken = default);
    Task<bool> SendDeviceCommandAsync(DeviceControlRequest request, CancellationToken cancellationToken = default);
    Task<bool> ExecuteSceneAsync(SmartScene scene, CancellationToken cancellationToken = default);

    Task<JsonDocument?> ReadRawMiotPropertyAsync(
        string did,
        ushort siid,
        ushort piid,
        CancellationToken cancellationToken = default);

    Task<JsonDocument?> WriteRawMiotPropertyAsync(
        string did,
        ushort siid,
        ushort piid,
        JsonNode? value,
        CancellationToken cancellationToken = default);
}
