using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using MiHomeWin.Core.Models;
using MiHomeWin.Core.Services;

namespace MiHomeWin.App.Services;

/// <summary>
/// Persists user auto-update preferences as JSON under %LOCALAPPDATA%\MiHomeWin\.
/// </summary>
public sealed class JsonUpdatePreferencesStore : IUpdatePreferencesStore
{
    private readonly string _filePath;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public JsonUpdatePreferencesStore(string? filePath = null)
    {
        _filePath = filePath ?? Path.Combine(App.LocalAppDataDir, "update_preferences.json");
    }

    public async Task<AppUpdatePreferences> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_filePath))
        {
            return new AppUpdatePreferences();
        }

        try
        {
            var json = await File.ReadAllTextAsync(_filePath, cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Deserialize<AppUpdatePreferences>(json) ?? new AppUpdatePreferences();
        }
        catch
        {
            return new AppUpdatePreferences();
        }
    }

    public async Task SaveAsync(AppUpdatePreferences preferences, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        try
        {
            var dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var json = JsonSerializer.Serialize(preferences, JsonOptions);
            await File.WriteAllTextAsync(_filePath, json, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // Ignore transient settings disk write failures.
        }
    }
}

/// <summary>
/// Launches the verified Inno Setup installer in silent auto-restart upgrade mode.
/// </summary>
public sealed class InnoSetupUpdateLauncher : IUpdateInstallerLauncher
{
    private const int ErrorCancelledByUser = 1223;

    public bool TryLaunchInstaller(string installerPath, out string? errorMessage)
    {
        errorMessage = null;
        if (string.IsNullOrWhiteSpace(installerPath) || !File.Exists(installerPath))
        {
            errorMessage = "未找到已下载的安装程序文件。";
            return false;
        }

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = installerPath,
                Arguments = "/SILENT /CLOSEAPPLICATIONS /NORESTART /AUTORESTART",
                UseShellExecute = true
            };

            var process = Process.Start(startInfo);
            if (process is null)
            {
                errorMessage = "未能启动更新安装程序，请稍后重试。";
                return false;
            }

            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelledByUser)
        {
            errorMessage = "已取消安装升级（用户取消授权）。";
            return false;
        }
        catch (Exception ex)
        {
            errorMessage = $"启动安装程序失败：{ex.Message}";
            return false;
        }
    }
}
