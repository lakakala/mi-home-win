using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiHomeWin.Core.Models;

namespace MiHomeWin.Core.ViewModels;

public partial class CameraWallViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;

    public ObservableCollection<CameraFeed> Cameras { get; } = [];

    [ObservableProperty]
    private CameraFeed? _selectedCamera;

    [ObservableProperty]
    private CameraLayoutMode _layoutMode = CameraLayoutMode.Grid2x2;

    [ObservableProperty]
    private bool _isAllMuted = true;

    [ObservableProperty]
    private string _onlineCountLabel = "4/4 在线";

    public CameraWallViewModel(ShellViewModel shell)
    {
        _shell = shell;
    }

    public void LoadCameras(IEnumerable<CameraFeed> feeds)
    {
        Cameras.Clear();
        foreach (var cam in feeds)
        {
            Cameras.Add(cam);
        }

        SelectedCamera = Cameras.FirstOrDefault();
        var online = Cameras.Count(c => c.IsOnline);
        OnlineCountLabel = $"{online}/{Cameras.Count} 路在线";
    }

    [RelayCommand]
    public void SetLayout(CameraLayoutMode mode)
    {
        LayoutMode = mode;
    }

    [RelayCommand]
    public void ToggleGlobalMute()
    {
        IsAllMuted = !IsAllMuted;
        foreach (var cam in Cameras)
        {
            cam.IsMuted = IsAllMuted;
        }
        _shell.ShowToast(IsAllMuted ? "监控墙已全部静音" : "监控墙已开启监听声音（模拟）");
    }

    [RelayCommand]
    public void TakeSnapshot(CameraFeed? camera)
    {
        var target = camera ?? SelectedCamera;
        if (target is null) return;
        _shell.RecordActivity(ActivityCategory.Security, $"摄像机抓拍「{target.Name}」", $"{target.ResolutionBadge} · 模拟画面已保存", target.RoomName, "Security");
        _shell.ShowToast($"已保存「{target.Name}」模拟抓拍截图");
    }

    [RelayCommand]
    public void MovePtzUp() => MoveSelectedPtz(0, 15, "向上转动");

    [RelayCommand]
    public void MovePtzDown() => MoveSelectedPtz(0, -15, "向下转动");

    [RelayCommand]
    public void MovePtzLeft() => MoveSelectedPtz(-20, 0, "向左转动");

    [RelayCommand]
    public void MovePtzRight() => MoveSelectedPtz(20, 0, "向右转动");

    [RelayCommand]
    public void ResetPtz()
    {
        if (SelectedCamera is null) return;
        SelectedCamera.ResetPtz();
        _shell.ShowToast($"「{SelectedCamera.Name}」云台已归中复位");
    }

    private void MoveSelectedPtz(int dPan, int dTilt, string directionLabel)
    {
        if (SelectedCamera is null) return;
        SelectedCamera.MovePtz(dPan, dTilt);
        _shell.ShowToast($"「{SelectedCamera.Name}」云台{directionLabel} ({SelectedCamera.PtzAngleLabel})");
    }
}
