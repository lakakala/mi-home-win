using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiHomeWin.Core.Models;
using MiHomeWin.Core.Services;
using MiHomeWin.Protocol;
using MiHomeWin.Protocol.Cloud;

namespace MiHomeWin.Core.ViewModels;

public partial class ShellViewModel : ObservableObject
{
    private readonly ISmartHomeDataService _dataService;
    private readonly ICredentialStore _credentialStore;

    public ObservableCollection<SmartHome> Homes { get; } = [];
    public ObservableCollection<Room> SidebarRooms { get; } = [];

    public HomeViewModel HomeVm { get; }
    public SmartViewModel SmartVm { get; }
    public CameraWallViewModel CameraWallVm { get; }
    public ActivityLogViewModel ActivityLogVm { get; }
    public SettingsViewModel SettingsVm { get; }
    public AppUpdateViewModel UpdateVm { get; }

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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConnectionStatusTitle))]
    private bool _isAuthenticated;

    [ObservableProperty]
    private bool _isInitializingSession;

    [ObservableProperty]
    private bool _isBusySyncing;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConnectionStatusTitle))]
    private string _cloudUserId = string.Empty;

    [ObservableProperty]
    private string _cloudCountry = MiCloudRegion.China;

    [ObservableProperty]
    private string _lastSyncText = "尚未同步";

    [ObservableProperty]
    private string _authErrorMessage = string.Empty;

    public string ConnectionStatusTitle => IsAuthenticated
        ? $"米家云端已连接 · UID {CloudUserId}"
        : "未登录小米账号";

    public event EventHandler<string>? ToastRequested;
    public event EventHandler? VisualPreferencesChanged;
    public event EventHandler? HomeDatasetChanged;
    public event EventHandler? AuthenticationChanged;

    public ShellViewModel(
        ISmartHomeDataService dataService,
        ICredentialStore? credentialStore = null,
        IAppUpdateService? updateService = null,
        IUpdatePreferencesStore? updatePreferencesStore = null,
        IUpdateInstallerLauncher? updateLauncher = null)
    {
        _dataService = dataService;
        _credentialStore = credentialStore ?? new InMemoryCredentialStore();

        HomeVm = new HomeViewModel(this, _dataService);
        SmartVm = new SmartViewModel(this, _dataService);
        CameraWallVm = new CameraWallViewModel(this);
        ActivityLogVm = new ActivityLogViewModel();
        SettingsVm = new SettingsViewModel(this);
        UpdateVm = new AppUpdateViewModel(
            this,
            updateService ?? new NullAppUpdateService(),
            updatePreferencesStore ?? new InMemoryUpdatePreferencesStore(),
            updateLauncher ?? new NullUpdateInstallerLauncher());
    }

    /// <summary>
    /// Attempts to restore persisted Xiaomi Cloud credentials on application startup.
    /// </summary>
    public async Task InitializeSessionAsync(CancellationToken cancellationToken = default)
    {
        IsInitializingSession = true;
        AuthErrorMessage = string.Empty;
        try
        {
            var saved = await _credentialStore.LoadAsync(cancellationToken);
            if (saved is null || !saved.IsValid)
            {
                IsAuthenticated = false;
                AuthenticationChanged?.Invoke(this, EventArgs.Empty);
                return;
            }

            await ConnectAndLoadAccountAsync(saved, saveCredentials: false, cancellationToken);
        }
        catch (MiHomeAuthException)
        {
            await _credentialStore.ClearAsync(cancellationToken);
            ClearSessionState();
            AuthErrorMessage = "上次登录凭据已过期，请使用米家 App 重新扫码登录。";
            AuthenticationChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            ClearSessionState();
            AuthErrorMessage = $"自动连接米家云端失败：{ex.Message}";
            AuthenticationChanged?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            IsInitializingSession = false;
        }
    }

    /// <summary>
    /// Completes QR login, persists credentials securely, and loads cloud homes and devices.
    /// </summary>
    public async Task CompleteCloudLoginAsync(
        MiCloudCredentials credentials,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        if (!credentials.IsValid)
        {
            throw new MiHomeAuthException("扫码登录凭据不完整。");
        }

        AuthErrorMessage = string.Empty;
        await ConnectAndLoadAccountAsync(credentials, saveCredentials: true, cancellationToken);
        ShowToast($"已登录小米账号 ({credentials.UserId})，正在同步云端设备");
    }

    private async Task ConnectAndLoadAccountAsync(
        MiCloudCredentials credentials,
        bool saveCredentials,
        CancellationToken cancellationToken)
    {
        IsBusySyncing = true;
        try
        {
            _dataService.ConfigureCredentials(credentials);
            var homes = await _dataService.GetHomesAsync(cancellationToken);

            if (saveCredentials)
            {
                await _credentialStore.SaveAsync(credentials, cancellationToken);
            }

            CloudUserId = credentials.UserId;
            CloudCountry = MiCloudRegion.Normalize(credentials.Country);

            Homes.Clear();
            foreach (var home in homes)
            {
                Homes.Add(home);
            }

            IsAuthenticated = true;
            AuthenticationChanged?.Invoke(this, EventArgs.Empty);

            if (Homes.Count > 0)
            {
                await LoadHomeAsync(Homes[0], cancellationToken);
            }
            else
            {
                HomeDatasetChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        finally
        {
            IsBusySyncing = false;
        }
    }

    public async Task LoadHomeAsync(SmartHome home, CancellationToken cancellationToken = default)
    {
        if (home is null || !IsAuthenticated) return;

        IsBusySyncing = true;
        try
        {
            SelectedHome = home;
            var dataset = await _dataService.LoadHomeDatasetAsync(home.Id, cancellationToken);

            SidebarRooms.Clear();
            foreach (var room in dataset.Rooms)
            {
                SidebarRooms.Add(room);
            }

            ActivityLogVm.LoadInitialLogs(dataset.InitialLogs);
            HomeVm.LoadDataset(dataset);
            SmartVm.LoadDataset(dataset);
            CameraWallVm.LoadCameras(dataset.Cameras);

            LastSyncText = DateTime.Now.ToString("HH:mm:ss");
            RefreshAllCounts();
            HomeDatasetChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (MiHomeAuthException)
        {
            await HandleAuthExpiredAsync("云端访问令牌已过期，请重新扫码登录");
        }
        finally
        {
            IsBusySyncing = false;
        }
    }

    public async Task SwitchHomeByIdAsync(string homeId, CancellationToken cancellationToken = default)
    {
        var target = Homes.FirstOrDefault(h => h.Id == homeId);
        if (target is not null && target.Id != SelectedHome?.Id)
        {
            await LoadHomeAsync(target, cancellationToken);
            if (IsAuthenticated)
            {
                ShowToast($"已切换至「{target.Name}」");
            }
        }
    }

    public async Task RefreshCurrentHomeAsync(CancellationToken cancellationToken = default)
    {
        if (!IsAuthenticated) return;

        IsBusySyncing = true;
        try
        {
            var currentId = SelectedHome?.Id;
            var homes = await _dataService.GetHomesAsync(cancellationToken);

            Homes.Clear();
            foreach (var home in homes)
            {
                Homes.Add(home);
            }

            var target = Homes.FirstOrDefault(h => h.Id == currentId) ?? Homes.FirstOrDefault();
            if (target is not null)
            {
                await LoadHomeAsync(target, cancellationToken);
                ShowToast($"已从米家云端同步「{target.Name}」({HomeVm.AllDevices.Count} 台设备)");
            }
        }
        catch (MiHomeAuthException)
        {
            await HandleAuthExpiredAsync("登录凭据已失效，请重新扫码登录");
        }
        catch (Exception ex)
        {
            ShowToast($"同步云端设备失败：{ex.Message}");
        }
        finally
        {
            IsBusySyncing = false;
        }
    }

    public async Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        await _credentialStore.ClearAsync(cancellationToken);
        ClearSessionState();
        CurrentSection = AppSection.Home;
        AuthenticationChanged?.Invoke(this, EventArgs.Empty);
        HomeDatasetChanged?.Invoke(this, EventArgs.Empty);
        ShowToast("已退出小米账号");
    }

    internal async Task HandleAuthExpiredAsync(string reason)
    {
        await _credentialStore.ClearAsync();
        ClearSessionState();
        AuthErrorMessage = reason;
        CurrentSection = AppSection.Home;
        AuthenticationChanged?.Invoke(this, EventArgs.Empty);
        HomeDatasetChanged?.Invoke(this, EventArgs.Empty);
        ShowToast(reason);
    }

    private void ClearSessionState()
    {
        _dataService.Disconnect();
        IsAuthenticated = false;
        CloudUserId = string.Empty;
        SelectedHome = null;
        LastSyncText = "尚未同步";
        Homes.Clear();
        SidebarRooms.Clear();
        HomeVm.Clear();
        SmartVm.Clear();
        CameraWallVm.Clear();
        ActivityLogVm.ClearLogs();
    }

    public void RefreshAllCounts()
    {
        HomeVm.RefreshDerivedStats();
        foreach (var room in SidebarRooms)
        {
            var devicesInRoom = HomeVm.AllDevices.Where(d => d.RoomId == room.Id).ToList();
            room.TotalDeviceCount = devicesInRoom.Count;
            room.ActiveDeviceCount = devicesInRoom.Count(d => d.IsOnline && d.HasPowerToggle && d.IsOn);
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
