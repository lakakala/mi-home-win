using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiHomeWin.Core.Models;
using MiHomeWin.Core.Services;
using MiHomeWin.Protocol;

namespace MiHomeWin.Core.ViewModels;

public sealed record CategoryFilterItem(DeviceCategory Category, string Label);

public partial class HomeViewModel : ObservableObject
{
    public const string FavoritesRoomId = "__favorites__";
    public const string AllRoomsId = "__all__";
    private const int SliderDebounceMs = 250;

    private readonly ShellViewModel _shell;
    private readonly ISmartHomeDataService _dataService;
    private readonly ConcurrentDictionary<(string DeviceId, DeviceControlKind Kind), CancellationTokenSource> _debounceTokens = new();

    public ObservableCollection<Room> RoomTabs { get; } = [];
    public ObservableCollection<SmartDevice> AllDevices { get; } = [];
    public ObservableCollection<SmartDevice> FeaturedDevices { get; } = [];
    public ObservableCollection<SmartDevice> FilteredDevices { get; } = [];
    public ObservableCollection<SmartScene> QuickScenes { get; } = [];
    public IReadOnlyList<CategoryFilterItem> CategoryFilters { get; } =
    [
        new(DeviceCategory.All, "全部"),
        new(DeviceCategory.Lighting, "灯光"),
        new(DeviceCategory.Climate, "环境"),
        new(DeviceCategory.Curtain, "窗帘"),
        new(DeviceCategory.Security, "安防"),
        new(DeviceCategory.Entertainment, "影音"),
        new(DeviceCategory.Appliance, "家电")
    ];

    public EnvironmentSummary Environment { get; } = new();

    [ObservableProperty]
    private string _selectedRoomId = FavoritesRoomId;

    [ObservableProperty]
    private DeviceCategory _selectedCategory = DeviceCategory.All;

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private bool _hasFeaturedDevices;

    [ObservableProperty]
    private bool _hasQuickScenes;

    [ObservableProperty]
    private bool _isEmptyFilteredResult;

    [ObservableProperty]
    private string _currentSectionHeading = "常用设备";

    public event EventHandler? ListsUpdated;

    public HomeViewModel(ShellViewModel shell, ISmartHomeDataService dataService)
    {
        _shell = shell;
        _dataService = dataService;
    }

    public void LoadDataset(HomeDataset dataset)
    {
        CancelAllDebounces();

        RoomTabs.Clear();
        RoomTabs.Add(new Room { Id = FavoritesRoomId, Name = "常用", IconGlyph = "\uE734", IsSpecialFilter = true });
        RoomTabs.Add(new Room { Id = AllRoomsId, Name = "全屋", IconGlyph = "\uE80F", IsSpecialFilter = true });
        foreach (var room in dataset.Rooms)
        {
            RoomTabs.Add(room);
        }

        AllDevices.Clear();
        foreach (var device in dataset.Devices)
        {
            AllDevices.Add(device);
        }

        QuickScenes.Clear();
        foreach (var scene in dataset.Scenes)
        {
            QuickScenes.Add(scene);
        }
        HasQuickScenes = QuickScenes.Count > 0;

        SelectedRoomId = FavoritesRoomId;
        SelectedCategory = DeviceCategory.All;
        SearchQuery = string.Empty;

        ApplyFilters();
        RefreshDerivedStats();
    }

    public void Clear()
    {
        CancelAllDebounces();
        RoomTabs.Clear();
        AllDevices.Clear();
        FeaturedDevices.Clear();
        FilteredDevices.Clear();
        QuickScenes.Clear();
        HasQuickScenes = false;
        HasFeaturedDevices = false;
        IsEmptyFilteredResult = true;
        CurrentSectionHeading = "常用设备 (0)";
        RefreshDerivedStats();
        ListsUpdated?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    public void SelectRoomById(string roomId)
    {
        if (string.IsNullOrEmpty(roomId)) return;
        SelectedRoomId = roomId;
    }

    [RelayCommand]
    public void SelectCategory(DeviceCategory category)
    {
        SelectedCategory = category;
    }

    [RelayCommand]
    public void ExecuteScene(SmartScene? scene)
    {
        if (scene is null) return;
        _ = ExecuteSceneAsync(scene);
    }

    public async Task<bool> ExecuteSceneAsync(SmartScene scene, CancellationToken cancellationToken = default)
    {
        if (scene is null) return false;
        try
        {
            var ok = await _dataService.ExecuteSceneAsync(scene, cancellationToken);
            if (ok)
            {
                scene.LastRunText = $"刚刚执行 ({DateTime.Now:HH:mm})";
                _shell.RecordActivity(ActivityCategory.Scene, $"已执行云端场景「{scene.Name}」", scene.Subtitle, "全屋", "MiGreen");
                _shell.ShowToast($"已触发云端场景「{scene.Name}」");
                await RefreshLiveStatesAsync(cancellationToken);
            }
            else
            {
                _shell.ShowToast($"场景「{scene.Name}」执行未成功");
            }
            return ok;
        }
        catch (MiHomeAuthException)
        {
            await _shell.HandleAuthExpiredAsync("云端凭据已过期，请重新扫码登录");
            return false;
        }
        catch (Exception ex)
        {
            _shell.ShowToast($"执行场景失败：{ex.Message}");
            return false;
        }
    }

    [RelayCommand]
    public void TurnOffAllLights()
    {
        _ = TurnOffAllLightsAsync();
    }

    public async Task<int> TurnOffAllLightsAsync(CancellationToken cancellationToken = default)
    {
        var activeLights = AllDevices.Where(d => d.IsOnline && d.IsLight && d.IsOn).ToList();
        if (activeLights.Count == 0)
        {
            _shell.ShowToast("当前所有灯光均已关闭");
            return 0;
        }

        foreach (var light in activeLights)
        {
            light.IsOn = false;
        }

        _shell.RefreshAllCounts();
        _shell.RecordActivity(ActivityCategory.Device, "一键全屋关灯", $"正在关闭 {activeLights.Count} 盏在线灯光", "全屋", "Lighting");
        _shell.ShowToast($"已下发全屋关灯指令 ({activeLights.Count} 盏灯)");

        var tasks = activeLights.Select(light =>
            SendDeviceCommandAsync(light, DeviceControlKind.Power, false, cancellationToken));
        var results = await Task.WhenAll(tasks);
        return results.Count(r => r);
    }

    public void ToggleDevicePower(SmartDevice device)
    {
        if (!device.CanTogglePower)
        {
            _shell.ShowToast(device.IsOnline ? $"「{device.Name}」不支持直接电源开关" : $"「{device.Name}」当前处于离线状态");
            return;
        }

        device.TogglePowerWithSync();
        _shell.RefreshAllCounts();
        _shell.RecordActivity(ActivityCategory.Device, $"{device.Name} {(device.IsOn ? "已开启" : "已关闭")}", device.StatusSummary, device.RoomName, device.AccentGroup);
        DispatchDeviceControl(device, DeviceControlKind.Power, device.IsOn);
    }

    public void AdjustDeviceTemperature(SmartDevice device, double delta)
    {
        if (!device.IsOnline || device.Type != DeviceType.AirConditioner) return;
        device.AdjustTemperature(delta);
        _shell.RefreshAllCounts();
        _shell.RecordActivity(ActivityCategory.Device, $"{device.Name} 调节至 {device.TargetTemperature:0.0}℃", $"{device.AcModeDisplay}模式 · {device.FanSpeedDisplay}", device.RoomName, "Climate");
        DispatchDeviceControl(device, DeviceControlKind.TargetTemperature, device.TargetTemperature);
    }

    public void NotifyDeviceModified(
        SmartDevice device,
        string? logTitle = null,
        DeviceControlKind? controlKind = null,
        bool debounce = false)
    {
        _shell.RefreshAllCounts();
        if (!string.IsNullOrWhiteSpace(logTitle))
        {
            _shell.RecordActivity(ActivityCategory.Device, logTitle, device.StatusSummary, device.RoomName, device.AccentGroup);
        }

        if (controlKind is { } kind)
        {
            DispatchDeviceControl(device, kind, debounce: debounce);
        }
    }

    /// <summary>
    /// Dispatches a control request to Xiaomi Cloud asynchronously, with optional 250ms debounce for sliders.
    /// </summary>
    public void DispatchDeviceControl(
        SmartDevice device,
        DeviceControlKind kind,
        object? value = null,
        bool debounce = false)
    {
        if (!device.IsOnline || !device.IsProtocolDevice || !_dataService.IsConnected)
        {
            return;
        }

        if (!debounce)
        {
            _ = SendDeviceCommandAsync(device, kind, value);
            return;
        }

        var key = (device.Id, kind);
        var newCts = new CancellationTokenSource();
        if (_debounceTokens.TryGetValue(key, out var prev))
        {
            prev.Cancel();
            prev.Dispose();
        }
        _debounceTokens[key] = newCts;

        _ = DispatchDebouncedAsync(key, device, kind, value, newCts);
    }

    private async Task DispatchDebouncedAsync(
        (string DeviceId, DeviceControlKind Kind) key,
        SmartDevice device,
        DeviceControlKind kind,
        object? value,
        CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(SliderDebounceMs, cts.Token);
            if (!cts.IsCancellationRequested)
            {
                await SendDeviceCommandAsync(device, kind, value, cts.Token);
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer slider value.
        }
        finally
        {
            _debounceTokens.TryRemove(new KeyValuePair<(string, DeviceControlKind), CancellationTokenSource>(key, cts));
            cts.Dispose();
        }
    }

    public async Task<bool> SendDeviceCommandAsync(
        SmartDevice device,
        DeviceControlKind kind,
        object? value = null,
        CancellationToken cancellationToken = default)
    {
        if (!device.IsOnline || !device.IsProtocolDevice || !_dataService.IsConnected)
        {
            return false;
        }

        try
        {
            var ok = await _dataService.SendDeviceCommandAsync(
                new DeviceControlRequest(device, kind, value),
                cancellationToken);
            if (!ok)
            {
                _shell.ShowToast($"「{device.Name}」云端指令未生效，请检查设备支持的能力");
            }
            return ok;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (MiHomeAuthException)
        {
            await _shell.HandleAuthExpiredAsync("云端访问令牌已过期，请重新扫码登录");
            return false;
        }
        catch (Exception ex)
        {
            _shell.RecordActivity(ActivityCategory.Device, $"控制「{device.Name}」失败", ex.Message, device.RoomName, "Security");
            _shell.ShowToast($"控制「{device.Name}」失败：{ex.Message}");
            return false;
        }
    }

    public async Task RefreshLiveStatesAsync(CancellationToken cancellationToken = default)
    {
        if (!_dataService.IsConnected || AllDevices.Count == 0) return;

        try
        {
            await _dataService.RefreshDeviceStatesAsync(AllDevices, cancellationToken);
            _shell.RefreshAllCounts();
            _shell.LastSyncText = DateTime.Now.ToString("HH:mm:ss");
        }
        catch (MiHomeAuthException)
        {
            await _shell.HandleAuthExpiredAsync("云端访问令牌已过期，请重新扫码登录");
        }
        catch (Exception ex)
        {
            _shell.ShowToast($"刷新设备状态失败：{ex.Message}");
        }
    }

    public Task<JsonDocument?> ReadRawMiotPropertyAsync(
        string did,
        ushort siid,
        ushort piid,
        CancellationToken cancellationToken = default)
        => _dataService.ReadRawMiotPropertyAsync(did, siid, piid, cancellationToken);

    public Task<JsonDocument?> WriteRawMiotPropertyAsync(
        string did,
        ushort siid,
        ushort piid,
        JsonNode? value,
        CancellationToken cancellationToken = default)
        => _dataService.WriteRawMiotPropertyAsync(did, siid, piid, value, cancellationToken);

    public void RefreshDerivedStats()
    {
        var onlineDevices = AllDevices.Where(d => d.IsOnline).ToList();

        var tempSources = onlineDevices
            .Where(d => d.Type is DeviceType.AirConditioner or DeviceType.TempHumiditySensor)
            .Select(d => d.Type == DeviceType.AirConditioner && d.IsOn ? d.TargetTemperature : d.CurrentTemperature)
            .ToList();

        var humiditySources = onlineDevices
            .Where(d => d.Type is DeviceType.TempHumiditySensor or DeviceType.Humidifier or DeviceType.AirConditioner)
            .Select(d => d.Humidity)
            .ToList();

        var pm25Sources = onlineDevices
            .Where(d => d.Type == DeviceType.AirPurifier)
            .Select(d => d.Pm25)
            .ToList();

        Environment.AverageTemperature = tempSources.Count > 0 ? Math.Round(tempSources.Average(), 1) : 24.0;
        Environment.AverageHumidity = humiditySources.Count > 0 ? (int)Math.Round(humiditySources.Average()) : 50;
        Environment.Pm25 = pm25Sources.Count > 0 ? (int)Math.Round(pm25Sources.Average()) : 12;
        Environment.AirQualityLabel = Environment.Pm25 <= 35 ? "优" : Environment.Pm25 <= 75 ? "良" : "轻度";
        Environment.ActiveLightsCount = onlineDevices.Count(d => d.IsLight && d.IsOn);
        Environment.ActiveDevicesCount = onlineDevices.Count(d => d.IsOn && d.HasPowerToggle);
        Environment.TotalOnlineDevicesCount = onlineDevices.Count(d => d.HasPowerToggle);

        var lockDevice = onlineDevices.FirstOrDefault(d => d.Type == DeviceType.SmartLock);
        Environment.SecurityStatus = lockDevice is not null ? $"门锁{lockDevice.LockStateText.Split('·')[0].Trim()}" : "云端守护中";
    }

    private void ApplyFilters()
    {
        IEnumerable<SmartDevice> query = AllDevices;

        var isSearching = !string.IsNullOrWhiteSpace(SearchQuery);

        if (isSearching)
        {
            var term = SearchQuery.Trim();
            query = query.Where(d =>
                d.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                d.RoomName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                d.ModelSubtitle.Contains(term, StringComparison.OrdinalIgnoreCase));
        }
        else if (SelectedRoomId == FavoritesRoomId)
        {
            query = query.Where(d => d.IsFavorite);
        }
        else if (SelectedRoomId != AllRoomsId)
        {
            query = query.Where(d => d.RoomId == SelectedRoomId);
        }

        if (SelectedCategory != DeviceCategory.All)
        {
            query = query.Where(d => d.Category == SelectedCategory);
        }

        var matched = query.ToList();

        FeaturedDevices.Clear();
        FilteredDevices.Clear();

        var showFeaturedSection = !isSearching && SelectedRoomId == FavoritesRoomId && SelectedCategory == DeviceCategory.All;
        if (showFeaturedSection)
        {
            foreach (var hero in matched.Where(d => d.IsFeaturedLargeCard))
            {
                FeaturedDevices.Add(hero);
            }
            foreach (var std in matched.Where(d => !d.IsFeaturedLargeCard))
            {
                FilteredDevices.Add(std);
            }
        }
        else
        {
            foreach (var item in matched)
            {
                FilteredDevices.Add(item);
            }
        }

        HasFeaturedDevices = FeaturedDevices.Count > 0;
        IsEmptyFilteredResult = FeaturedDevices.Count == 0 && FilteredDevices.Count == 0;

        if (isSearching)
        {
            CurrentSectionHeading = $"搜索“{SearchQuery.Trim()}” ({matched.Count})";
        }
        else
        {
            var roomName = RoomTabs.FirstOrDefault(r => r.Id == SelectedRoomId)?.Name ?? "全部";
            CurrentSectionHeading = SelectedRoomId == FavoritesRoomId ? $"常用设备 ({matched.Count})" : $"{roomName} ({matched.Count})";
        }

        ListsUpdated?.Invoke(this, EventArgs.Empty);
    }

    private void CancelAllDebounces()
    {
        foreach (var (_, cts) in _debounceTokens)
        {
            cts.Cancel();
            cts.Dispose();
        }
        _debounceTokens.Clear();
    }

    partial void OnSelectedRoomIdChanged(string value) => ApplyFilters();
    partial void OnSelectedCategoryChanged(DeviceCategory value) => ApplyFilters();
    partial void OnSearchQueryChanged(string value) => ApplyFilters();
}
