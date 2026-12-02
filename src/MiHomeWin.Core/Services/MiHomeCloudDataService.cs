using System.Text.Json;
using System.Text.Json.Nodes;
using MiHomeWin.Core.Models;
using MiHomeWin.Protocol;
using MiHomeWin.Protocol.Cloud;
using MiHomeWin.Protocol.Spec;

namespace MiHomeWin.Core.Services;

/// <summary>
/// Sole production <see cref="ISmartHomeDataService"/> backed directly by native Xiaomi Cloud protocol.
/// </summary>
public sealed class MiHomeCloudDataService : ISmartHomeDataService, IDisposable
{
    private const string DefaultHomeId = "cloud_default_home";
    private const string UnassignedRoomId = "cloud_room_unassigned";

    private readonly Func<MiCloudCredentials, MiCloudClient> _clientFactory;
    private readonly MiotSpecResolver _specResolver;
    private readonly object _clientLock = new();

    private MiCloudClient? _client;
    private IReadOnlyList<CloudHomeInfo> _cachedHomes = [];
    private IReadOnlyList<CloudDeviceInfo> _cachedDevices = [];

    public bool IsConnected
    {
        get
        {
            lock (_clientLock) return _client is not null;
        }
    }

    public MiCloudCredentials? CurrentCredentials
    {
        get
        {
            lock (_clientLock) return _client?.Credentials;
        }
    }

    public MiHomeCloudDataService(
        string? specCacheDirectory = null,
        Func<MiCloudCredentials, MiCloudClient>? clientFactory = null,
        MiotSpecResolver? specResolver = null)
    {
        _clientFactory = clientFactory ?? (creds => MiCloudClient.FromCredentials(creds));
        _specResolver = specResolver ?? new MiotSpecResolver(specCacheDirectory);
    }

    public void ConfigureCredentials(MiCloudCredentials credentials)
    {
        var newClient = _clientFactory(credentials);
        MiCloudClient? oldClient;
        lock (_clientLock)
        {
            oldClient = _client;
            _client = newClient;
            _cachedHomes = [];
            _cachedDevices = [];
        }
        oldClient?.Dispose();
    }

    public void Disconnect()
    {
        MiCloudClient? oldClient;
        lock (_clientLock)
        {
            oldClient = _client;
            _client = null;
            _cachedHomes = [];
            _cachedDevices = [];
        }
        oldClient?.Dispose();
    }

    public async Task<IReadOnlyList<SmartHome>> GetHomesAsync(CancellationToken cancellationToken = default)
    {
        var client = RequireClient();

        var devicesTask = client.GetDevicesAsync(cancellationToken);
        IReadOnlyList<CloudHomeInfo> cloudHomes;
        try
        {
            cloudHomes = await client.GetHomesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (MiHomeAuthException)
        {
            throw;
        }
        catch
        {
            cloudHomes = [];
        }

        var devices = await devicesTask.ConfigureAwait(false);
        _cachedHomes = cloudHomes;
        _cachedDevices = devices;

        if (cloudHomes.Count == 0)
        {
            return
            [
                new SmartHome
                {
                    Id = DefaultHomeId,
                    Name = "我的米家",
                    AddressHint = $"米家云端 ({client.Credentials.Country.ToUpperInvariant()}) · {devices.Count} 台设备",
                    MemberCount = 1
                }
            ];
        }

        var result = new List<SmartHome>(cloudHomes.Count);
        foreach (var h in cloudHomes)
        {
            var devCount = CountHomeDevices(h, devices);
            var hintParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(h.Address)) hintParts.Add(h.Address);
            hintParts.Add($"米家云端 · {devCount} 台设备");

            result.Add(new SmartHome
            {
                Id = h.HomeId,
                Name = h.Name,
                AddressHint = string.Join(" · ", hintParts),
                MemberCount = 1
            });
        }

        return result;
    }

    public async Task<HomeDataset> LoadHomeDatasetAsync(
        string homeId,
        CancellationToken cancellationToken = default)
    {
        var client = RequireClient();

        if (_cachedDevices.Count == 0)
        {
            await GetHomesAsync(cancellationToken).ConfigureAwait(false);
        }

        var cloudHome = _cachedHomes.FirstOrDefault(h => h.HomeId == homeId);
        var deviceByDid = _cachedDevices.ToDictionary(d => d.Did, StringComparer.Ordinal);

        var rooms = new List<Room>();
        var didToRoom = new Dictionary<string, (string RoomId, string RoomName)>(StringComparer.Ordinal);
        var targetDevices = new List<CloudDeviceInfo>();

        if (cloudHome is not null)
        {
            foreach (var r in cloudHome.Rooms)
            {
                var roomModel = new Room
                {
                    Id = r.RoomId,
                    Name = r.Name,
                    IconGlyph = XiaomiDeviceMapper.InferRoomIconGlyph(r.Name)
                };
                rooms.Add(roomModel);

                foreach (var did in r.Dids)
                {
                    didToRoom[did] = (r.RoomId, r.Name);
                }
            }

            var homeDidSet = new HashSet<string>(cloudHome.Dids, StringComparer.Ordinal);
            foreach (var r in cloudHome.Rooms)
            {
                foreach (var did in r.Dids) homeDidSet.Add(did);
            }

            if (homeDidSet.Count > 0)
            {
                foreach (var did in homeDidSet)
                {
                    if (deviceByDid.TryGetValue(did, out var dev))
                    {
                        targetDevices.Add(dev);
                    }
                }
            }
            else if (_cachedHomes.Count == 1)
            {
                targetDevices.AddRange(_cachedDevices);
            }
        }
        else
        {
            targetDevices.AddRange(_cachedDevices);
        }

        var hasUnassigned = targetDevices.Any(d => !didToRoom.ContainsKey(d.Did));
        if (hasUnassigned || rooms.Count == 0)
        {
            rooms.Add(new Room
            {
                Id = UnassignedRoomId,
                Name = rooms.Count == 0 ? "默认房间" : "未分配房间",
                IconGlyph = "\uE80F"
            });
        }

        var unassignedRoomName = rooms.Last().Name;

        // Resolve MIoT-Spec bindings concurrently (with concurrency limit to avoid flooding miot-spec.org)
        using var throttle = new SemaphoreSlim(6, 6);
        var bindingTasks = targetDevices.Select(async raw =>
        {
            await throttle.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return (raw, binding: await _specResolver.ResolveAsync(raw.SpecType, raw.Model, cancellationToken).ConfigureAwait(false));
            }
            finally
            {
                throttle.Release();
            }
        }).ToList();

        var resolvedPairs = await Task.WhenAll(bindingTasks).ConfigureAwait(false);

        var smartDevices = new List<SmartDevice>();
        var cameras = new List<CameraFeed>();

        foreach (var (raw, binding) in resolvedPairs)
        {
            var (roomId, roomName) = didToRoom.TryGetValue(raw.Did, out var mapped)
                ? mapped
                : (UnassignedRoomId, unassignedRoomName);

            if (XiaomiDeviceMapper.IsCameraDevice(raw))
            {
                cameras.Add(XiaomiDeviceMapper.ToCameraFeed(raw, roomName));
            }

            smartDevices.Add(XiaomiDeviceMapper.ToSmartDevice(raw, roomId, roomName, binding, isFavorite: true));
        }

        // Hydrate real-time property states in batched cloud calls
        await RefreshDeviceStatesAsync(smartDevices, cancellationToken).ConfigureAwait(false);

        // Fetch cloud manual scenes & automations
        var cloudScenes = cloudHome is not null
            ? await client.GetScenesAsync(cloudHome.HomeId, cancellationToken).ConfigureAwait(false)
            : [];

        var scenes = new List<SmartScene>();
        var automations = new List<AutomationRule>();
        foreach (var sc in cloudScenes)
        {
            if (sc.IsManual)
            {
                scenes.Add(new SmartScene
                {
                    Id = sc.SceneId,
                    Name = sc.Name,
                    Subtitle = "米家云端手动场景",
                    IconGlyph = "\uE945",
                    AccentHex = "#28C4A0"
                });
            }
            else
            {
                automations.Add(new AutomationRule
                {
                    Id = sc.SceneId,
                    Name = sc.Name,
                    Summary = "米家云端智能自动化规则",
                    IconGlyph = "\uE945",
                    AccentHex = "#3B82F6",
                    ScheduleWindow = "云端托管生效",
                    IsEnabled = sc.IsEnabled,
                    LastTriggeredText = sc.IsEnabled ? "云端监控中" : "已停用"
                });
            }
        }

        var homeModel = new SmartHome
        {
            Id = cloudHome?.HomeId ?? DefaultHomeId,
            Name = cloudHome?.Name ?? "我的米家",
            AddressHint = $"米家云端 ({client.Credentials.Country.ToUpperInvariant()}) · {smartDevices.Count} 台设备",
            MemberCount = 1
        };

        var logs = new List<ActivityLogEntry>
        {
            new()
            {
                Timestamp = DateTime.Now,
                Category = ActivityCategory.Device,
                Title = $"已连接米家云端「{homeModel.Name}」",
                Detail = $"同步 {smartDevices.Count} 台设备（在线 {smartDevices.Count(d => d.IsOnline)} 台）· UID {client.Credentials.UserId}",
                RoomName = "全屋",
                AccentKey = "MiGreen"
            }
        };

        return new HomeDataset
        {
            Home = homeModel,
            Rooms = rooms,
            Devices = smartDevices,
            Scenes = scenes,
            Automations = automations,
            Cameras = cameras,
            InitialLogs = logs
        };
    }

    public async Task RefreshDeviceStatesAsync(
        IEnumerable<SmartDevice> devices,
        CancellationToken cancellationToken = default)
    {
        var client = RequireClient();
        var onlineList = devices.Where(d => d.IsOnline && d.IsProtocolDevice && d.SpecBinding is not null).ToList();
        if (onlineList.Count == 0) return;

        var readItems = new List<SpecPropertyReadItem>();
        foreach (var dev in onlineList)
        {
            foreach (var sp in dev.SpecBinding!.GetReadableProperties())
            {
                readItems.Add(new SpecPropertyReadItem(dev.ProtocolDid, sp.Siid, sp.Piid));
            }
        }

        if (readItems.Count == 0) return;

        var allResults = new List<SpecPropertyResult>(readItems.Count);
        const int batchSize = MiCloudClient.MaxPropertyBatchSize;

        for (var offset = 0; offset < readItems.Count; offset += batchSize)
        {
            var chunk = readItems.GetRange(offset, Math.Min(batchSize, readItems.Count - offset));
            try
            {
                var chunkResults = await client.GetPropertiesBatchAsync(chunk, cancellationToken).ConfigureAwait(false);
                allResults.AddRange(chunkResults);
            }
            catch (MiHomeAuthException)
            {
                throw;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                // One sluggish/unreachable device in a batch should not discard states of other devices in the chunk.
                foreach (var devGroup in chunk.GroupBy(x => x.Did, StringComparer.Ordinal))
                {
                    try
                    {
                        var singleResults = await client.GetPropertiesBatchAsync(devGroup.ToList(), cancellationToken)
                            .ConfigureAwait(false);
                        allResults.AddRange(singleResults);
                    }
                    catch (MiHomeAuthException)
                    {
                        throw;
                    }
                    catch
                    {
                        // Skip only the failing device.
                    }
                }
            }
        }

        if (allResults.Count == 0) return;

        var byDid = allResults.GroupBy(r => r.Did, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        foreach (var dev in onlineList)
        {
            if (byDid.TryGetValue(dev.ProtocolDid, out var devResults))
            {
                XiaomiDeviceMapper.ApplyPropertyResults(dev, devResults);
            }
        }
    }

    public async Task<bool> SendDeviceCommandAsync(
        DeviceControlRequest request,
        CancellationToken cancellationToken = default)
    {
        var client = RequireClient();
        var device = request.Device;
        if (!device.IsProtocolDevice || !device.IsOnline)
        {
            return false;
        }

        var (props, action) = XiaomiDeviceMapper.BuildCloudCommand(request);
        var anySent = false;

        if (props.Count > 0)
        {
            var items = props.Select(p => new SpecPropertyWriteItem(device.ProtocolDid, p.Siid, p.Piid, p.Value)).ToList();
            var results = await client.SetPropertiesBatchAsync(items, cancellationToken).ConfigureAwait(false);
            anySent = results.Count == 0 || results.Any(r => r.IsSuccess);
        }

        if (action is { } act)
        {
            using var doc = await client.InvokeActionAsync(device.ProtocolDid, act.Siid, act.Aiid, null, cancellationToken)
                .ConfigureAwait(false);
            anySent = true;
        }

        return anySent;
    }

    public async Task<bool> ExecuteSceneAsync(SmartScene scene, CancellationToken cancellationToken = default)
    {
        var client = RequireClient();
        if (string.IsNullOrWhiteSpace(scene.Id)) return false;
        return await client.RunSceneAsync(scene.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<JsonDocument?> ReadRawMiotPropertyAsync(
        string did,
        ushort siid,
        ushort piid,
        CancellationToken cancellationToken = default)
    {
        var client = RequireClient();
        return await client.GetPropertiesRawAsync(did, [new SpecProperty(siid, piid)], cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<JsonDocument?> WriteRawMiotPropertyAsync(
        string did,
        ushort siid,
        ushort piid,
        JsonNode? value,
        CancellationToken cancellationToken = default)
    {
        var client = RequireClient();
        return await client.SetPropertiesRawAsync(did, [new SpecPropertyValue(siid, piid, value)], cancellationToken)
            .ConfigureAwait(false);
    }

    private MiCloudClient RequireClient()
    {
        lock (_clientLock)
        {
            return _client ?? throw new MiHomeAuthException("尚未登录小米账号。");
        }
    }

    private static int CountHomeDevices(CloudHomeInfo home, IReadOnlyList<CloudDeviceInfo> allDevices)
    {
        var dids = new HashSet<string>(home.Dids, StringComparer.Ordinal);
        foreach (var r in home.Rooms)
        {
            foreach (var d in r.Dids) dids.Add(d);
        }

        if (dids.Count == 0) return allDevices.Count;
        return allDevices.Count(d => dids.Contains(d.Did));
    }

    public void Dispose()
    {
        Disconnect();
        _specResolver.Dispose();
    }
}
