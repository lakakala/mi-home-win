using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiHomeWin.Core.Models;
using MiHomeWin.Core.Services;

namespace MiHomeWin.Core.ViewModels;

public sealed record CategoryFilterItem(DeviceCategory Category, string Label);

public partial class HomeViewModel : ObservableObject
{
    public const string FavoritesRoomId = "__favorites__";
    public const string AllRoomsId = "__all__";

    private readonly ShellViewModel _shell;
    private readonly ISmartHomeDataService _dataService;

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

        SelectedRoomId = FavoritesRoomId;
        SelectedCategory = DeviceCategory.All;
        SearchQuery = string.Empty;

        ApplyFilters();
        RefreshDerivedStats();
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
        var count = _dataService.ApplyActions(scene.Actions, AllDevices);
        scene.LastRunText = $"刚刚执行 ({DateTime.Now:HH:mm})";
        _shell.RefreshAllCounts();
        _shell.RecordActivity(ActivityCategory.Scene, $"已执行「{scene.Name}」", $"联动更新 {count} 台设备 · {scene.Subtitle}", "全屋", "MiGreen");
        _shell.ShowToast($"已执行「{scene.Name}」({count} 台设备已同步)");
    }

    [RelayCommand]
    public void TurnOffAllLights()
    {
        var activeLights = AllDevices.Where(d => d.IsOnline && d.IsLight && d.IsOn).ToList();
        if (activeLights.Count == 0)
        {
            _shell.ShowToast("当前所有灯光均已关闭");
            return;
        }

        foreach (var light in activeLights)
        {
            light.IsOn = false;
        }

        _shell.RefreshAllCounts();
        _shell.RecordActivity(ActivityCategory.Device, "一键全屋关灯", $"已关闭 {activeLights.Count} 盏在线灯光", "全屋", "Lighting");
        _shell.ShowToast($"已一键关闭 {activeLights.Count} 盏灯光");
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
    }

    public void AdjustDeviceTemperature(SmartDevice device, double delta)
    {
        if (!device.IsOnline || device.Type != DeviceType.AirConditioner) return;
        device.AdjustTemperature(delta);
        _shell.RefreshAllCounts();
        _shell.RecordActivity(ActivityCategory.Device, $"{device.Name} 调节至 {device.TargetTemperature:0.0}℃", $"{device.AcModeDisplay}模式 · {device.FanSpeedDisplay}", device.RoomName, "Climate");
    }

    public void NotifyDeviceModified(SmartDevice device, string? logTitle = null)
    {
        _shell.RefreshAllCounts();
        if (!string.IsNullOrWhiteSpace(logTitle))
        {
            _shell.RecordActivity(ActivityCategory.Device, logTitle, device.StatusSummary, device.RoomName, device.AccentGroup);
        }
    }

    public SmartDevice AddMockDevice(string name, string roomId, DeviceType type, bool isFavorite = true)
    {
        var room = RoomTabs.FirstOrDefault(r => r.Id == roomId && !r.IsSpecialFilter)
                   ?? RoomTabs.FirstOrDefault(r => !r.IsSpecialFilter);

        var category = type switch
        {
            DeviceType.CeilingLight or DeviceType.LightStrip or DeviceType.DeskLamp => DeviceCategory.Lighting,
            DeviceType.AirConditioner or DeviceType.AirPurifier or DeviceType.Humidifier or DeviceType.TempHumiditySensor => DeviceCategory.Climate,
            DeviceType.Curtain => DeviceCategory.Curtain,
            DeviceType.SmartLock => DeviceCategory.Security,
            DeviceType.SmartSpeaker or DeviceType.SmartTv => DeviceCategory.Entertainment,
            _ => DeviceCategory.Appliance
        };

        var device = new SmartDevice
        {
            Name = string.IsNullOrWhiteSpace(name) ? "新智能设备" : name.Trim(),
            RoomId = room?.Id ?? "living",
            RoomName = room?.Name ?? "客厅",
            ModelSubtitle = "米家模拟设备 · 本地添加",
            Type = type,
            Category = category,
            IsOnline = true,
            IsOn = true,
            IsFavorite = isFavorite,
            Brightness = 80,
            ColorTemperature = 4000,
            TargetTemperature = 25.0,
            CurrentTemperature = 24.5,
            Humidity = 50,
            Pm25 = 15,
            CurtainPosition = 100,
            BatteryPercent = 100,
            Volume = 40
        };

        AllDevices.Add(device);
        ApplyFilters();
        _shell.RefreshAllCounts();
        _shell.RecordActivity(ActivityCategory.Device, $"新增模拟设备「{device.Name}」", $"已分配至 {device.RoomName}", device.RoomName, device.AccentGroup);
        _shell.ShowToast($"已添加模拟设备「{device.Name}」到 {device.RoomName}");
        return device;
    }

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

        Environment.AverageTemperature = tempSources.Count > 0 ? Math.Round(tempSources.Average(), 1) : 24.5;
        Environment.AverageHumidity = humiditySources.Count > 0 ? (int)Math.Round(humiditySources.Average()) : 50;
        Environment.Pm25 = pm25Sources.Count > 0 ? (int)Math.Round(pm25Sources.Average()) : 14;
        Environment.AirQualityLabel = Environment.Pm25 <= 35 ? "优" : Environment.Pm25 <= 75 ? "良" : "轻度";
        Environment.ActiveLightsCount = onlineDevices.Count(d => d.IsLight && d.IsOn);
        Environment.ActiveDevicesCount = onlineDevices.Count(d => d.IsOn && d.HasPowerToggle);
        Environment.TotalOnlineDevicesCount = onlineDevices.Count(d => d.HasPowerToggle);

        var lockDevice = onlineDevices.FirstOrDefault(d => d.Type == DeviceType.SmartLock);
        Environment.SecurityStatus = lockDevice is not null ? $"门锁{lockDevice.LockStateText.Split('·')[0].Trim()}" : "安防守护中";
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

    partial void OnSelectedRoomIdChanged(string value) => ApplyFilters();
    partial void OnSelectedCategoryChanged(DeviceCategory value) => ApplyFilters();
    partial void OnSearchQueryChanged(string value) => ApplyFilters();
}
