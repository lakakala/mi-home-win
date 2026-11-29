using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiHomeWin.Core.Models;
using MiHomeWin.Core.Services;

namespace MiHomeWin.Core.ViewModels;

public partial class ShellViewModel : ObservableObject
{
    private readonly ISmartHomeDataService _dataService;

    public ObservableCollection<SmartHome> Homes { get; } = [];
    public ObservableCollection<Room> SidebarRooms { get; } = [];

    public HomeViewModel HomeVm { get; }
    public SmartViewModel SmartVm { get; }
    public CameraWallViewModel CameraWallVm { get; }
    public ActivityLogViewModel ActivityLogVm { get; }
    public SettingsViewModel SettingsVm { get; }

    [ObservableProperty]
    private SmartHome? _selectedHome;

    [ObservableProperty]
    private AppSection _currentSection = AppSection.Home;

    [ObservableProperty]
    private bool _isSidebarExpanded = true;

    [ObservableProperty]
    private string _globalSearchQuery = string.Empty;

    [ObservableProperty]
    private AppThemePreference _themePreference = AppThemePreference.Light;

    [ObservableProperty]
    private BackdropPreference _backdropPreference = BackdropPreference.Mica;

    [ObservableProperty]
    private CardDensityPreference _cardDensity = CardDensityPreference.Comfortable;

    [ObservableProperty]
    private string _toastMessage = string.Empty;

    [ObservableProperty]
    private bool _isToastVisible;

    public event EventHandler<string>? ToastRequested;
    public event EventHandler? VisualPreferencesChanged;
    public event EventHandler? HomeDatasetChanged;

    public ShellViewModel(ISmartHomeDataService dataService)
    {
        _dataService = dataService;

        HomeVm = new HomeViewModel(this, _dataService);
        SmartVm = new SmartViewModel(this, _dataService);
        CameraWallVm = new CameraWallViewModel(this);
        ActivityLogVm = new ActivityLogViewModel();
        SettingsVm = new SettingsViewModel(this);

        foreach (var home in _dataService.GetHomes())
        {
            Homes.Add(home);
        }

        if (Homes.Count > 0)
        {
            LoadHome(Homes[0]);
        }
    }

    public void LoadHome(SmartHome home)
    {
        if (home is null) return;
        SelectedHome = home;
        var dataset = _dataService.LoadHomeDataset(home.Id);

        SidebarRooms.Clear();
        foreach (var room in dataset.Rooms)
        {
            SidebarRooms.Add(room);
        }

        ActivityLogVm.LoadInitialLogs(dataset.InitialLogs);
        HomeVm.LoadDataset(dataset);
        SmartVm.LoadDataset(dataset);
        CameraWallVm.LoadCameras(dataset.Cameras);

        RefreshAllCounts();
        HomeDatasetChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SwitchHomeById(string homeId)
    {
        var target = Homes.FirstOrDefault(h => h.Id == homeId);
        if (target is not null && target.Id != SelectedHome?.Id)
        {
            LoadHome(target);
            ShowToast($"已切换至「{target.Name}」");
        }
    }

    public void ResetCurrentHomeData()
    {
        if (SelectedHome is null) return;
        LoadHome(SelectedHome);
        ShowToast($"已将「{SelectedHome.Name}」全部模拟设备恢复为初始状态");
    }

    public void RefreshAllCounts()
    {
        HomeVm.RefreshDerivedStats();
        foreach (var room in SidebarRooms)
        {
            var devicesInRoom = HomeVm.AllDevices.Where(d => d.RoomId == room.Id).ToList();
            room.TotalDeviceCount = devicesInRoom.Count;
            room.ActiveDeviceCount = devicesInRoom.Count(d => d.IsOnline && d.IsOn);
        }
    }

    public void RecordActivity(ActivityCategory category, string title, string detail, string roomName = "全屋", string accentKey = "MiGreen")
    {
        ActivityLogVm.AddEntry(new ActivityLogEntry
        {
            Timestamp = DateTime.Now,
            Category = category,
            Title = title,
            Detail = detail,
            RoomName = roomName,
            AccentKey = accentKey
        });
    }

    public void ShowToast(string message)
    {
        ToastMessage = message;
        IsToastVisible = true;
        ToastRequested?.Invoke(this, message);
    }

    [RelayCommand]
    public void ToggleSidebar()
    {
        IsSidebarExpanded = !IsSidebarExpanded;
    }

    [RelayCommand]
    public void ToggleQuickTheme()
    {
        ThemePreference = ThemePreference == AppThemePreference.Dark
            ? AppThemePreference.Light
            : AppThemePreference.Dark;
        ShowToast(ThemePreference == AppThemePreference.Dark ? "已切换至深色中控主题" : "已切换至米家经典浅色主题");
    }

    [RelayCommand]
    public void NavigateToSection(AppSection section)
    {
        CurrentSection = section;
    }

    public void NavigateToRoom(string roomId)
    {
        HomeVm.SelectRoomById(roomId);
        CurrentSection = AppSection.Home;
    }

    partial void OnGlobalSearchQueryChanged(string value)
    {
        HomeVm.SearchQuery = value;
        if (!string.IsNullOrWhiteSpace(value) && CurrentSection != AppSection.Home)
        {
            CurrentSection = AppSection.Home;
        }
    }

    partial void OnThemePreferenceChanged(AppThemePreference value)
    {
        VisualPreferencesChanged?.Invoke(this, EventArgs.Empty);
    }

    partial void OnBackdropPreferenceChanged(BackdropPreference value)
    {
        VisualPreferencesChanged?.Invoke(this, EventArgs.Empty);
    }

    partial void OnCardDensityChanged(CardDensityPreference value)
    {
        VisualPreferencesChanged?.Invoke(this, EventArgs.Empty);
    }
}
