using System.Reflection;
using Microsoft.UI.Xaml;
using MiHomeWin.App.Services;
using MiHomeWin.Core.Models;
using MiHomeWin.Core.Services;
using MiHomeWin.Core.ViewModels;

namespace MiHomeWin.App;

public partial class App : Application
{
    public static string LocalAppDataDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MiHomeWin");

    public static ShellViewModel ShellVm { get; private set; } = null!;
    public static MainWindow? MainAppWindow { get; private set; }

    public App()
    {
        InitializeComponent();
        UnhandledException += App_UnhandledException;

        var specCacheDir = Path.Combine(LocalAppDataDir, "spec_cache");
        var updatesDir = Path.Combine(LocalAppDataDir, "updates");

        ISmartHomeDataService dataService = new MiHomeCloudDataService(specCacheDir);
        ICredentialStore credentialStore = new DpapiCredentialStore();
        IAppUpdateService updateService = new GitHubAppUpdateService(
            currentVersion: ResolveAppVersion(),
            repository: ResolveGitHubRepository(),
            updatesDirectory: updatesDir);
        IUpdatePreferencesStore updatePreferencesStore = new JsonUpdatePreferencesStore();
        IUpdateInstallerLauncher updateLauncher = new InnoSetupUpdateLauncher();

        ShellVm = new ShellViewModel(
            dataService,
            credentialStore,
            updateService,
            updatePreferencesStore,
            updateLauncher);
    }

    public static void RequestGracefulExit()
    {
        var dq = MainAppWindow?.DispatcherQueue;
        if (dq is not null && !dq.HasThreadAccess)
        {
            dq.TryEnqueue(() => Current.Exit());
        }
        else
        {
            Current.Exit();
        }
    }

    private static string ResolveAppVersion()
    {
        var asm = typeof(App).Assembly;
        var infoVer = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(infoVer))
        {
            return AppSemanticVersion.NormalizeDisplayVersion(infoVer);
        }

        var asmVer = asm.GetName().Version;
        return asmVer is not null ? $"{asmVer.Major}.{asmVer.Minor}.{asmVer.Build}" : "1.0.0";
    }

    private static string ResolveGitHubRepository()
    {
        var repo = typeof(App).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => string.Equals(a.Key, "GitHubRepository", StringComparison.OrdinalIgnoreCase))
            ?.Value;

        return string.IsNullOrWhiteSpace(repo) ? GitHubAppUpdateService.DefaultRepository : repo.Trim();
    }

    private void App_UnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(LocalAppDataDir);
            var logPath = Path.Combine(LocalAppDataDir, "mihome_crash.log");
            File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {e.Message}\n{e.Exception}\n---\n");
        }
        catch
        {
            // Ignore logging failures
        }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        ApplyCommandLineOptions();
        MainAppWindow = new MainWindow();
        MainAppWindow.Activate();
    }

    private static void ApplyCommandLineOptions()
    {
        foreach (var raw in Environment.GetCommandLineArgs().Skip(1))
        {
            if (raw.StartsWith("--theme=", StringComparison.OrdinalIgnoreCase))
            {
                var val = raw["--theme=".Length..].Trim().ToLowerInvariant();
                ShellVm.ThemePreference = val switch
                {
                    "dark" => AppThemePreference.Dark,
                    "light" => AppThemePreference.Light,
                    "system" => AppThemePreference.System,
                    _ => ShellVm.ThemePreference
                };
            }
            else if (raw.StartsWith("--page=", StringComparison.OrdinalIgnoreCase))
            {
                var val = raw["--page=".Length..].Trim().ToLowerInvariant();
                ShellVm.CurrentSection = val switch
                {
                    "smart" => AppSection.Smart,
                    "cameras" => AppSection.Cameras,
                    "activity" => AppSection.Activity,
                    "settings" => AppSection.Settings,
                    _ => AppSection.Home
                };
            }
        }
    }
}
