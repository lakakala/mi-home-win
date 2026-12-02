using System.Text.Json;
using System.Text.Json.Nodes;
using MiHomeWin.Core.Models;
using MiHomeWin.Core.Services;
using MiHomeWin.Core.ViewModels;
using MiHomeWin.Protocol;
using MiHomeWin.Protocol.Cloud;
using Xunit;

namespace MiHomeWin.Core.Tests;

public sealed class SmartHomeViewModelTests
{
    private sealed class FakeCloudDataService : ISmartHomeDataService
    {
        public bool IsConnected => CurrentCredentials is not null;
        public MiCloudCredentials? CurrentCredentials { get; private set; }
        public List<DeviceControlRequest> SentCommands { get; } = [];
        public List<string> ExecutedScenes { get; } = [];
        public bool ThrowAuthExpiredOnCommand { get; set; }

        public void ConfigureCredentials(MiCloudCredentials credentials) => CurrentCredentials = credentials;
        public void Disconnect() => CurrentCredentials = null;

        public Task<IReadOnlyList<SmartHome>> GetHomesAsync(CancellationToken cancellationToken = default)
        {
            IReadOnlyList<SmartHome> homes =
            [
                new SmartHome { Id = "home_main", Name = "我的家", AddressHint = "米家云端 · 5 台设备" },
                new SmartHome { Id = "home_studio", Name = "工作室", AddressHint = "米家云端 · 2 台设备" }
            ];
            return Task.FromResult(homes);
        }

        public Task<HomeDataset> LoadHomeDatasetAsync(string homeId, CancellationToken cancellationToken = default)
        {
            if (homeId == "home_studio")
            {
                return Task.FromResult(new HomeDataset
                {
                    Home = new SmartHome { Id = "home_studio", Name = "工作室", AddressHint = "米家云端 · 2 台设备" },
                    Rooms = [new Room { Id = "office", Name = "办公区" }],
                    Devices =
                    [
                        new SmartDevice { Id = "st_ac", ProtocolDid = "st_ac", Name = "工作室空调", RoomId = "office", RoomName = "办公区", Type = DeviceType.AirConditioner, Category = DeviceCategory.Climate, IsOnline = true, IsOn = true, IsFavorite = true, TargetTemperature = 23.5 },
                        new SmartDevice { Id = "st_light", ProtocolDid = "st_light", Name = "工作室顶灯", RoomId = "office", RoomName = "办公区", Type = DeviceType.CeilingLight, Category = DeviceCategory.Lighting, IsOnline = true, IsOn = true, IsFavorite = true }
                    ],
                    Scenes = [],
                    Automations = [],
                    Cameras = [],
                    InitialLogs = []
                });
            }

            return Task.FromResult(new HomeDataset
            {
                Home = new SmartHome { Id = "home_main", Name = "我的家", AddressHint = "米家云端 · 5 台设备" },
                Rooms =
                [
                    new Room { Id = "living", Name = "客厅" },
                    new Room { Id = "study", Name = "书房" }
                ],
                Devices =
                [
                    new SmartDevice { Id = "d_light1", ProtocolDid = "d_light1", Name = "客厅吸顶灯", RoomId = "living", RoomName = "客厅", Type = DeviceType.CeilingLight, Category = DeviceCategory.Lighting, IsOnline = true, IsOn = true, IsFavorite = true, Brightness = 80 },
                    new SmartDevice { Id = "d_ac1", ProtocolDid = "d_ac1", Name = "客厅空调", RoomId = "living", RoomName = "客厅", Type = DeviceType.AirConditioner, Category = DeviceCategory.Climate, IsOnline = true, IsOn = true, IsFavorite = true, IsFeaturedLargeCard = true, TargetTemperature = 25.0, CurrentTemperature = 24.0, Humidity = 52 },
                    new SmartDevice { Id = "d_lamp1", ProtocolDid = "d_lamp1", Name = "书房台灯", RoomId = "study", RoomName = "书房", Type = DeviceType.DeskLamp, Category = DeviceCategory.Lighting, IsOnline = true, IsOn = true, IsFavorite = true, Brightness = 65 },
                    new SmartDevice { Id = "d_plug1", ProtocolDid = "d_plug1", Name = "书房插座", RoomId = "study", RoomName = "书房", Type = DeviceType.SmartPlug, Category = DeviceCategory.Appliance, IsOnline = true, IsOn = true, IsFavorite = true, PowerWatts = 142.6 },
                    new SmartDevice { Id = "d_sensor1", ProtocolDid = "d_sensor1", Name = "书房温湿度计", RoomId = "study", RoomName = "书房", Type = DeviceType.TempHumiditySensor, Category = DeviceCategory.Climate, IsOnline = true, IsFavorite = true, CurrentTemperature = 25.1, Humidity = 56 }
                ],
                Scenes =
                [
                    new SmartScene { Id = "sc_movie", Name = "影院模式", Subtitle = "米家云端手动场景" }
                ],
                Automations = [],
                Cameras = [],
                InitialLogs =
                [
                    new ActivityLogEntry { Title = "已连接米家云端", Category = ActivityCategory.Device }
                ]
            });
        }

        public Task RefreshDeviceStatesAsync(IEnumerable<SmartDevice> devices, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<bool> SendDeviceCommandAsync(DeviceControlRequest request, CancellationToken cancellationToken = default)
        {
            if (ThrowAuthExpiredOnCommand)
            {
                throw new MiHomeAuthException("Token expired");
            }
            SentCommands.Add(request);
            return Task.FromResult(true);
        }

        public Task<bool> ExecuteSceneAsync(SmartScene scene, CancellationToken cancellationToken = default)
        {
            ExecutedScenes.Add(scene.Id);
            return Task.FromResult(true);
        }

        public Task<JsonDocument?> ReadRawMiotPropertyAsync(string did, ushort siid, ushort piid, CancellationToken cancellationToken = default)
            => Task.FromResult<JsonDocument?>(JsonDocument.Parse("""{"code":0,"result":[]}"""));

        public Task<JsonDocument?> WriteRawMiotPropertyAsync(string did, ushort siid, ushort piid, JsonNode? value, CancellationToken cancellationToken = default)
            => Task.FromResult<JsonDocument?>(JsonDocument.Parse("""{"code":0,"result":[]}"""));
    }

    private static MiCloudCredentials ValidCreds() => new()
    {
        UserId = "12345678",
        Ssecurity = "c3NlY3VyaXR5LXJlZmVyZW5jZS12YWx1ZS0wMTIzNDU2Nzg5YWJjZGVm",
        ServiceToken = "svc_token_valid",
        Country = "cn"
    };

    [Fact]
    public async Task ColdStartWithoutSavedCredentials_RemainsUnauthenticatedWithEmptyHome()
    {
        var service = new FakeCloudDataService();
        var store = new InMemoryCredentialStore();
        var shell = new ShellViewModel(service, store);

        await shell.InitializeSessionAsync();

        Assert.False(shell.IsAuthenticated);
        Assert.Empty(shell.Homes);
        Assert.Empty(shell.HomeVm.AllDevices);
    }

    [Fact]
    public async Task CompleteCloudLogin_PersistsCredentialsAndLoadsHomesAndDevices()
    {
        var service = new FakeCloudDataService();
        var store = new InMemoryCredentialStore();
        var shell = new ShellViewModel(service, store);

        await shell.CompleteCloudLoginAsync(ValidCreds());

        Assert.True(shell.IsAuthenticated);
        Assert.Equal("12345678", shell.CloudUserId);
        Assert.Equal(2, shell.Homes.Count);
        Assert.Equal("我的家", shell.SelectedHome!.Name);
        Assert.Equal(2, shell.SidebarRooms.Count);
        Assert.Equal(5, shell.HomeVm.AllDevices.Count);
        Assert.True(shell.HomeVm.HasFeaturedDevices);
        Assert.Equal("142.6 W", shell.HomeVm.AllDevices.Single(d => d.Id == "d_plug1").MetricBadgeText);
        Assert.NotNull(await store.LoadAsync());
    }

    [Fact]
    public async Task RoomCategoryAndSearchFilters_WorkAccurately()
    {
        var service = new FakeCloudDataService();
        var shell = new ShellViewModel(service, new InMemoryCredentialStore());
        await shell.CompleteCloudLoginAsync(ValidCreds());

        shell.HomeVm.SelectRoomById("study");
        Assert.Equal(3, shell.HomeVm.FilteredDevices.Count);
        Assert.All(shell.HomeVm.FilteredDevices, d => Assert.Equal("study", d.RoomId));

        shell.HomeVm.SelectCategory(DeviceCategory.Lighting);
        Assert.Single(shell.HomeVm.FilteredDevices);
        Assert.Equal("d_lamp1", shell.HomeVm.FilteredDevices[0].Id);

        shell.HomeVm.SelectCategory(DeviceCategory.All);
        shell.GlobalSearchQuery = "空调";
        Assert.Single(shell.HomeVm.FilteredDevices);
        Assert.Equal("d_ac1", shell.HomeVm.FilteredDevices[0].Id);
    }

    [Fact]
    public async Task TurnOffAllLightsAndExecuteScene_DispatchToCloudService()
    {
        var service = new FakeCloudDataService();
        var shell = new ShellViewModel(service, new InMemoryCredentialStore());
        await shell.CompleteCloudLoginAsync(ValidCreds());

        var turnedOff = await shell.HomeVm.TurnOffAllLightsAsync();
        Assert.Equal(2, turnedOff);
        Assert.Equal(0, shell.HomeVm.Environment.ActiveLightsCount);
        Assert.Equal(2, service.SentCommands.Count(c => c.Kind == DeviceControlKind.Power));

        var scene = shell.HomeVm.QuickScenes.Single();
        var ran = await shell.HomeVm.ExecuteSceneAsync(scene);
        Assert.True(ran);
        Assert.Contains("sc_movie", service.ExecutedScenes);
    }

    [Fact]
    public async Task SwitchHomeAndSignOut_UpdateAndClearStateCleanly()
    {
        var service = new FakeCloudDataService();
        var store = new InMemoryCredentialStore();
        var shell = new ShellViewModel(service, store);
        await shell.CompleteCloudLoginAsync(ValidCreds());

        await shell.SwitchHomeByIdAsync("home_studio");
        Assert.Equal("工作室", shell.SelectedHome!.Name);
        Assert.Equal(2, shell.HomeVm.AllDevices.Count);

        await shell.SignOutAsync();
        Assert.False(shell.IsAuthenticated);
        Assert.Empty(shell.Homes);
        Assert.Empty(shell.HomeVm.AllDevices);
        Assert.Null(await store.LoadAsync());
    }

    [Fact]
    public async Task AuthExpiredDuringCommand_ClearsCredentialsAndSignsOut()
    {
        var service = new FakeCloudDataService();
        var store = new InMemoryCredentialStore();
        var shell = new ShellViewModel(service, store);
        await shell.CompleteCloudLoginAsync(ValidCreds());

        service.ThrowAuthExpiredOnCommand = true;
        var light = shell.HomeVm.AllDevices.Single(d => d.Id == "d_light1");
        var ok = await shell.HomeVm.SendDeviceCommandAsync(light, DeviceControlKind.Power, false);

        Assert.False(ok);
        Assert.False(shell.IsAuthenticated);
        Assert.Null(await store.LoadAsync());
        Assert.NotEmpty(shell.AuthErrorMessage);
    }

    [Fact]
    public void DeviceControlBounds_ClampHardwareValuesSafely()
    {
        var device = new SmartDevice { Type = DeviceType.AirConditioner, IsOnline = true, IsOn = true };
        device.TargetTemperature = 10.0;
        Assert.Equal(16.0, device.TargetTemperature);

        device.TargetTemperature = 42.0;
        Assert.Equal(30.0, device.TargetTemperature);

        device.Brightness = -10;
        Assert.Equal(1, device.Brightness);
        device.Brightness = 150;
        Assert.Equal(100, device.Brightness);

        device.ColorTemperature = 1000;
        Assert.Equal(2700, device.ColorTemperature);
        device.ColorTemperature = 9999;
        Assert.Equal(6500, device.ColorTemperature);

        device.CurtainPosition = -5;
        Assert.Equal(0, device.CurtainPosition);
        device.CurtainPosition = 200;
        Assert.Equal(100, device.CurtainPosition);
    }

    [Fact]
    public async Task OpenCurtains_AreExcludedFromRoomAndGlobalActiveCounts()
    {
        var service = new FakeCloudDataService();
        var shell = new ShellViewModel(service, new InMemoryCredentialStore());
        await shell.CompleteCloudLoginAsync(ValidCreds());

        var livingRoom = shell.SidebarRooms.Single(r => r.Id == "living");
        var baseRoomActive = livingRoom.ActiveDeviceCount;
        var baseGlobalActive = shell.HomeVm.Environment.ActiveDevicesCount;
        var baseGlobalTotal = shell.HomeVm.Environment.TotalOnlineDevicesCount;

        var openCurtain = new SmartDevice
        {
            Id = "d_curtain1",
            ProtocolDid = "d_curtain1",
            Name = "客厅窗帘",
            RoomId = "living",
            RoomName = "客厅",
            Type = DeviceType.Curtain,
            Category = DeviceCategory.Curtain,
            IsOnline = true,
            IsOn = true,
            CurtainPosition = 100
        };

        shell.HomeVm.AllDevices.Add(openCurtain);
        shell.RefreshAllCounts();

        Assert.Equal(baseRoomActive, livingRoom.ActiveDeviceCount);
        Assert.Equal(baseGlobalActive, shell.HomeVm.Environment.ActiveDevicesCount);
        Assert.Equal(baseGlobalTotal, shell.HomeVm.Environment.TotalOnlineDevicesCount);
    }
}
