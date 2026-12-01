using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace MiHomeWin.Core.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    public ShellViewModel Shell { get; }

    public SettingsViewModel(ShellViewModel shell)
    {
        Shell = shell;
    }

    [RelayCommand]
    public Task SyncCloudNowAsync() => Shell.RefreshCurrentHomeAsync();

    [RelayCommand]
    public Task SignOutAsync() => Shell.SignOutAsync();
}
