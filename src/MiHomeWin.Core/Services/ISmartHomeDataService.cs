using MiHomeWin.Core.Models;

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

/// <summary>
/// Data contract for smart home state and mock/real backend adapters.
/// Future Mi Home cloud or local MiIO integrations only need to implement this interface.
/// </summary>
public interface ISmartHomeDataService
{
    IReadOnlyList<SmartHome> GetHomes();
    HomeDataset LoadHomeDataset(string homeId);
    int ApplyActions(IEnumerable<SceneAction> actions, IEnumerable<SmartDevice> devices);
}
