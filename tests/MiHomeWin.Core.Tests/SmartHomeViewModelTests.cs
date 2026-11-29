using MiHomeWin.Core.Models;
using MiHomeWin.Core.Services;
using MiHomeWin.Core.ViewModels;
using Xunit;

namespace MiHomeWin.Core.Tests;

public sealed class SmartHomeViewModelTests
{
    private static ShellViewModel CreateShell() => new(new MockSmartHomeDataService());

    [Fact]
    public void InitialLoad_PopulatesDefaultMainHomeAndDerivedEnvironmentStats()
    {
        var shell = CreateShell();

        Assert.NotNull(shell.SelectedHome);
        Assert.Equal("我的家", shell.SelectedHome!.Name);
        Assert.Equal(5, shell.SidebarRooms.Count);
        Assert.True(shell.HomeVm.AllDevices.Count >= 16);
        Assert.Equal("24.6°C", shell.HomeVm.Environment.TemperatureDisplay);
        Assert.Equal("25.1°C · 湿度 56%", shell.HomeVm.AllDevices.Single(d => d.Id == "dev_kitchen_sensor").StatusSummary);
        Assert.Equal("142.6 W", shell.HomeVm.AllDevices.Single(d => d.Id == "dev_study_plug").MetricBadgeText);
        Assert.True(shell.HomeVm.Environment.ActiveLightsCount > 0);
        Assert.Equal(4, shell.CameraWallVm.Cameras.Count);
        Assert.True(shell.HomeVm.HasFeaturedDevices);
    }

    [Fact]
    public void ExecuteMovieScene_UpdatesLightsCurtainTvAndSpeakerAndLogsActivity()
    {
        var shell = CreateShell();
        var movieScene = shell.HomeVm.QuickScenes.Single(s => s.Id == "scene_movie");
        var initialLogs = shell.ActivityLogVm.TotalCount;

        shell.HomeVm.ExecuteScene(movieScene);

        var livingLight = shell.HomeVm.AllDevices.Single(d => d.Id == "dev_living_light");
        var livingCurtain = shell.HomeVm.AllDevices.Single(d => d.Id == "dev_living_curtain");
        var tv = shell.HomeVm.AllDevices.Single(d => d.Id == "dev_living_tv");
        var speaker = shell.HomeVm.AllDevices.Single(d => d.Id == "dev_living_speaker");

        Assert.True(livingLight.IsOn);
        Assert.Equal(15, livingLight.Brightness);
        Assert.Equal(2800, livingLight.ColorTemperature);
        Assert.Equal(0, livingCurtain.CurtainPosition);
        Assert.False(livingCurtain.IsOn);
        Assert.True(tv.IsOn);
        Assert.Equal(48, tv.Volume);
        Assert.True(speaker.IsOn);
        Assert.True(speaker.IsPlaying);
        Assert.Equal(55, speaker.Volume);
        Assert.Equal(initialLogs + 1, shell.ActivityLogVm.TotalCount);
    }

    [Fact]
    public void ExecuteAwayScene_TurnsOffAllLightsAndStartsVacuum()
    {
        var shell = CreateShell();
        var awayScene = shell.HomeVm.QuickScenes.Single(s => s.Id == "scene_away");

        shell.HomeVm.ExecuteScene(awayScene);

        Assert.Equal(0, shell.HomeVm.Environment.ActiveLightsCount);
        var vacuum = shell.HomeVm.AllDevices.Single(d => d.Id == "dev_balcony_vacuum");
        Assert.Equal(VacuumStatus.Cleaning, vacuum.VacuumStatus);
        Assert.True(vacuum.IsOn);
    }

    [Fact]
    public void TurnOffAllLights_ExtinguishesOnlineLightsOnlyAndUpdatesCounter()
    {
        var shell = CreateShell();
        Assert.True(shell.HomeVm.Environment.ActiveLightsCount >= 3);

        shell.HomeVm.TurnOffAllLights();

        Assert.Equal(0, shell.HomeVm.Environment.ActiveLightsCount);
        Assert.All(shell.HomeVm.AllDevices.Where(d => d.IsLight), d => Assert.False(d.IsOn));
    }

    [Fact]
    public void RoomCategoryAndSearchFilters_WorkAccurately()
    {
        var shell = CreateShell();

        shell.HomeVm.SelectRoomById("study");
        Assert.All(shell.HomeVm.FilteredDevices, d => Assert.Equal("study", d.RoomId));
        Assert.Equal(3, shell.HomeVm.FilteredDevices.Count);

        shell.HomeVm.SelectCategory(DeviceCategory.Lighting);
        Assert.Equal(2, shell.HomeVm.FilteredDevices.Count);
        Assert.All(shell.HomeVm.FilteredDevices, d => Assert.Equal(DeviceCategory.Lighting, d.Category));

        shell.HomeVm.SelectCategory(DeviceCategory.All);
        shell.GlobalSearchQuery = "空调";
        Assert.Equal(2, shell.HomeVm.FilteredDevices.Count);
        Assert.All(shell.HomeVm.FilteredDevices, d => Assert.Contains("空调", d.Name));
    }

    [Fact]
    public void SwitchHome_LoadsStudioDatasetAndResetsCleanly()
    {
        var shell = CreateShell();

        shell.SwitchHomeById("home_studio");

        Assert.Equal("工作室", shell.SelectedHome!.Name);
        Assert.Equal(3, shell.SidebarRooms.Count);
        Assert.Equal(8, shell.HomeVm.AllDevices.Count);
        Assert.Equal(2, shell.CameraWallVm.Cameras.Count);

        // Modify a device then reset
        var studioAc = shell.HomeVm.AllDevices.Single(d => d.Id == "st_ac");
        studioAc.TargetTemperature = 19.0;
        shell.ResetCurrentHomeData();

        var resetAc = shell.HomeVm.AllDevices.Single(d => d.Id == "st_ac");
        Assert.Equal(23.5, resetAc.TargetTemperature);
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
    public void AddMockDevice_AddsDeviceToRoomAndUpdatesSidebarCount()
    {
        var shell = CreateShell();
        var kitchenRoom = shell.SidebarRooms.Single(r => r.Id == "kitchen");
        var beforeTotal = kitchenRoom.TotalDeviceCount;

        var added = shell.HomeVm.AddMockDevice("厨房吸顶灯", "kitchen", DeviceType.CeilingLight, isFavorite: true);

        Assert.Equal("厨房", added.RoomName);
        Assert.Equal(beforeTotal + 1, kitchenRoom.TotalDeviceCount);
        Assert.Contains(shell.HomeVm.AllDevices, d => d.Id == added.Id);
    }

    [Fact]
    public void SimulateAutomationAndCameraPtz_UpdateStateAndStayInRange()
    {
        var shell = CreateShell();
        var focusRule = shell.SmartVm.Automations.Single(a => a.Id == "auto_study_focus");
        shell.SmartVm.SelectedAutomation = focusRule;
        shell.SmartVm.SimulateSelectedAutomation();

        var studyLamp = shell.HomeVm.AllDevices.Single(d => d.Id == "dev_study_lamp");
        Assert.True(studyLamp.IsOn);
        Assert.Equal(90, studyLamp.Brightness);

        var cam = shell.CameraWallVm.SelectedCamera!;
        for (var i = 0; i < 10; i++) shell.CameraWallVm.MovePtzRight();
        Assert.Equal(120, cam.PanAngle);
        shell.CameraWallVm.ResetPtz();
        Assert.Equal(0, cam.PanAngle);
        Assert.Equal(0, cam.TiltAngle);
    }
}
