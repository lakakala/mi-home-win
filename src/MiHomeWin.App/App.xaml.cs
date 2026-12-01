using Microsoft.UI.Xaml;
using MiHomeWin.App.Services;
using MiHomeWin.Core.Services;
using MiHomeWin.Core.ViewModels;

namespace MiHomeWin.App;

public partial class App : Application
{
    public static ShellViewModel ShellVm { get; private set; } = null!;
    public static MainWindow? MainAppWindow { get; private set; }

    public App()
    {
        InitializeComponent();
        UnhandledException += App_UnhandledException;

        var localAppDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MiHomeWin");
        var specCacheDir = Path.Combine(localAppDir, "spec_cache");

        ISmartHomeDataService dataService = new MiHomeCloudDataService(specCacheDir);
        ICredentialStore credentialStore = new DpapiCredentialStore();
        ShellVm = new ShellViewModel(dataService, credentialStore);
    }

    private void App_UnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        try
        {
            var logPath = Path.Combine(AppContext.BaseDirectory, "mihome_crash.log");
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
