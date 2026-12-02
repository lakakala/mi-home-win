using MiHomeWin.Core.Models;

namespace MiHomeWin.Core.Services;

/// <summary>
/// Checks for application updates and downloads integrity-verified installers.
/// </summary>
public interface IAppUpdateService
{
    string CurrentVersion { get; }
    string Repository { get; }
    string ReleasesPageUrl { get; }

    Task<AppUpdateCheckResult> CheckForUpdateAsync(
        bool includePrereleases = false,
        CancellationToken cancellationToken = default);

    Task<string> DownloadInstallerAsync(
        AppUpdateInfo update,
        IProgress<AppUpdateDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Persists user auto-update preferences (auto-check toggle, prerelease channel, skipped version).
/// </summary>
public interface IUpdatePreferencesStore
{
    Task<AppUpdatePreferences> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(AppUpdatePreferences preferences, CancellationToken cancellationToken = default);
}

/// <summary>
/// Launches a downloaded installer package to perform in-place upgrade.
/// </summary>
public interface IUpdateInstallerLauncher
{
    bool TryLaunchInstaller(string installerPath, out string? errorMessage);
}

public sealed class InMemoryUpdatePreferencesStore : IUpdatePreferencesStore
{
    private AppUpdatePreferences _preferences = new();

    public Task<AppUpdatePreferences> LoadAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(_preferences);

    public Task SaveAsync(AppUpdatePreferences preferences, CancellationToken cancellationToken = default)
    {
        _preferences = preferences;
        return Task.CompletedTask;
    }
}

public sealed class NullAppUpdateService : IAppUpdateService
{
    public string CurrentVersion { get; }
    public string Repository { get; }
    public string ReleasesPageUrl => $"https://github.com/{Repository}/releases";

    public NullAppUpdateService(string currentVersion = "1.0.0", string repository = "lakakala/mi-home-win")
    {
        CurrentVersion = AppSemanticVersion.NormalizeDisplayVersion(currentVersion);
        Repository = repository;
    }

    public Task<AppUpdateCheckResult> CheckForUpdateAsync(
        bool includePrereleases = false,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new AppUpdateCheckResult(CurrentVersion, false, null, "当前已是最新版本"));

    public Task<string> DownloadInstallerAsync(
        AppUpdateInfo update,
        IProgress<AppUpdateDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Update download service is not configured.");
}

public sealed class NullUpdateInstallerLauncher : IUpdateInstallerLauncher
{
    public bool TryLaunchInstaller(string installerPath, out string? errorMessage)
    {
        errorMessage = "当前环境未配置安装器启动服务。";
        return false;
    }
}
