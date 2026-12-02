using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MiHomeWin.Core.Models;
using MiHomeWin.Core.Services;
using MiHomeWin.Core.ViewModels;
using MiHomeWin.Protocol.Cloud;
using Xunit;

namespace MiHomeWin.Core.Tests;

public sealed class AppUpdateTests : IDisposable
{
    private readonly string _tempDir;

    public AppUpdateTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"mihomewin_upd_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch
        {
            // Ignore temp cleanup races.
        }
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
        : HttpMessageHandler
    {
        public List<string> RequestedUrls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestedUrls.Add(request.RequestUri!.ToString());
            return responder(request, cancellationToken);
        }
    }

    private sealed class DummyDataService : ISmartHomeDataService
    {
        public bool IsConnected => false;
        public MiCloudCredentials? CurrentCredentials => null;
        public void ConfigureCredentials(MiCloudCredentials credentials) { }
        public void Disconnect() { }
        public Task<IReadOnlyList<SmartHome>> GetHomesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SmartHome>>([]);
        public Task<HomeDataset> LoadHomeDatasetAsync(string homeId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public Task RefreshDeviceStatesAsync(IEnumerable<SmartDevice> devices, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
        public Task<bool> SendDeviceCommandAsync(DeviceControlRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
        public Task<bool> ExecuteSceneAsync(SmartScene scene, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
        public Task<JsonDocument?> ReadRawMiotPropertyAsync(string did, ushort siid, ushort piid, CancellationToken cancellationToken = default) =>
            Task.FromResult<JsonDocument?>(null);
        public Task<JsonDocument?> WriteRawMiotPropertyAsync(string did, ushort siid, ushort piid, JsonNode? value, CancellationToken cancellationToken = default) =>
            Task.FromResult<JsonDocument?>(null);
    }

    private sealed class StubLauncher(bool shouldSucceed, string? failureMessage = null) : IUpdateInstallerLauncher
    {
        public string? LaunchedPath { get; private set; }

        public bool TryLaunchInstaller(string installerPath, out string? errorMessage)
        {
            LaunchedPath = installerPath;
            errorMessage = shouldSucceed ? null : failureMessage;
            return shouldSucceed;
        }
    }

    private sealed class StubUpdateService(AppUpdateCheckResult checkResult, string? downloadPath = null) : IAppUpdateService
    {
        public string CurrentVersion => checkResult.CurrentVersion;
        public string Repository => "lakakala/mi-home-win";
        public string ReleasesPageUrl => "https://github.com/lakakala/mi-home-win/releases";
        public int CheckCallCount { get; private set; }
        public bool LastIncludePrereleases { get; private set; }

        public Task<AppUpdateCheckResult> CheckForUpdateAsync(
            bool includePrereleases = false,
            CancellationToken cancellationToken = default)
        {
            CheckCallCount++;
            LastIncludePrereleases = includePrereleases;
            return Task.FromResult(checkResult);
        }

        public Task<string> DownloadInstallerAsync(
            AppUpdateInfo update,
            IProgress<AppUpdateDownloadProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            progress?.Report(new AppUpdateDownloadProgress(50, 100));
            progress?.Report(new AppUpdateDownloadProgress(100, 100, IsVerifying: true));
            return Task.FromResult(downloadPath ?? Path.Combine(Path.GetTempPath(), update.InstallerFileName));
        }
    }

    [Fact]
    public void AppSemanticVersion_ParsesAndOrdersStablePrereleaseAndSourceLinkMetadata()
    {
        Assert.True(AppSemanticVersion.TryParse("v1.0.0+001ac2b45678", out var v100));
        Assert.Equal("1.0.0", v100.NormalizedString);

        Assert.True(AppSemanticVersion.TryParse("1.0.0-beta.2", out var beta2));
        Assert.True(AppSemanticVersion.TryParse("v1.0.0-beta.10", out var beta10));
        Assert.True(AppSemanticVersion.TryParse("1.0.1", out var v101));

        Assert.True(beta2 < beta10);
        Assert.True(beta10 < v100);
        Assert.True(v100 < v101);
        Assert.Equal("1.2.3", AppSemanticVersion.NormalizeDisplayVersion("v1.2.3+deadbeef"));
    }

    [Fact]
    public async Task GitHubAppUpdateService_DetectsNewerStableReleaseAndMatchesInstallerAndSha256()
    {
        var handler = new StubHttpHandler((req, _) =>
        {
            Assert.Contains("/repos/lakakala/mi-home-win/releases/latest", req.RequestUri!.ToString());
            const string payload = """
            {
              "tag_name": "v1.2.0",
              "name": "MiHomeWin v1.2.0",
              "body": "- 新增自动升级\n- 修复扫码问题",
              "draft": false,
              "prerelease": false,
              "html_url": "https://github.com/lakakala/mi-home-win/releases/tag/v1.2.0",
              "published_at": "2026-12-02T12:00:00Z",
              "assets": [
                {
                  "name": "MiHomeWin-Setup-1.2.0-win-x64.exe",
                  "size": 73400320,
                  "browser_download_url": "https://github.com/lakakala/mi-home-win/releases/download/v1.2.0/MiHomeWin-Setup-1.2.0-win-x64.exe"
                },
                {
                  "name": "MiHomeWin-Setup-1.2.0-win-x64.exe.sha256",
                  "size": 98,
                  "browser_download_url": "https://github.com/lakakala/mi-home-win/releases/download/v1.2.0/MiHomeWin-Setup-1.2.0-win-x64.exe.sha256"
                }
              ]
            }
            """;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            });
        });

        using var service = new GitHubAppUpdateService("1.0.0+abc123", updatesDirectory: _tempDir, handler: handler);
        var result = await service.CheckForUpdateAsync(includePrereleases: false);

        Assert.True(result.HasUpdate);
        Assert.NotNull(result.LatestRelease);
        Assert.Equal("1.2.0", result.LatestRelease.Version);
        Assert.Equal("MiHomeWin-Setup-1.2.0-win-x64.exe", result.LatestRelease.InstallerFileName);
        Assert.NotNull(result.LatestRelease.Sha256DownloadUrl);
    }

    [Fact]
    public async Task GitHubAppUpdateService_Handles404NoReleasesAndPrereleaseChannel()
    {
        var handler404 = new StubHttpHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));

        using (var svc404 = new GitHubAppUpdateService("1.0.0", updatesDirectory: _tempDir, handler: handler404))
        {
            var res = await svc404.CheckForUpdateAsync(includePrereleases: false);
            Assert.False(res.HasUpdate);
            Assert.Null(res.LatestRelease);
        }

        var handlerPre = new StubHttpHandler((_, _) =>
        {
            const string listJson = """
            [
              {
                "tag_name": "v1.3.0-draft",
                "draft": true,
                "prerelease": true,
                "assets": [
                  { "name": "MiHomeWin-Setup-1.3.0-draft-win-x64.exe", "size": 100, "browser_download_url": "https://example.com/draft.exe" }
                ]
              },
              {
                "tag_name": "v1.1.0-beta.2",
                "name": "Beta 2",
                "draft": false,
                "prerelease": true,
                "html_url": "https://github.com/lakakala/mi-home-win/releases/tag/v1.1.0-beta.2",
                "assets": [
                  { "name": "MiHomeWin-Setup-1.1.0-beta.2-win-x64.exe", "size": 1000, "browser_download_url": "https://example.com/b2.exe" }
                ]
              },
              {
                "tag_name": "v1.1.0-beta.10",
                "name": "Beta 10",
                "draft": false,
                "prerelease": true,
                "html_url": "https://github.com/lakakala/mi-home-win/releases/tag/v1.1.0-beta.10",
                "assets": [
                  { "name": "MiHomeWin-Setup-1.1.0-beta.10-win-x64.exe", "size": 1000, "browser_download_url": "https://example.com/b10.exe" }
                ]
              }
            ]
            """;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(listJson, Encoding.UTF8, "application/json")
            });
        });

        using var svcPre = new GitHubAppUpdateService("1.0.0", updatesDirectory: _tempDir, handler: handlerPre);
        var preRes = await svcPre.CheckForUpdateAsync(includePrereleases: true);

        Assert.True(preRes.HasUpdate);
        Assert.Equal("1.1.0-beta.10", preRes.LatestRelease!.Version);
        Assert.True(preRes.LatestRelease.IsPrerelease);
    }

    [Fact]
    public async Task GitHubAppUpdateService_DownloadsVerifiesSha256AndReusesCachedFile()
    {
        var installerBytes = Encoding.UTF8.GetBytes("FAKE-INNO-SETUP-INSTALLER-PAYLOAD-FOR-SHA256-TEST");
        var validHash = Convert.ToHexString(SHA256.HashData(installerBytes)).ToLowerInvariant();
        var exeDownloadCount = 0;

        var handler = new StubHttpHandler((req, _) =>
        {
            var url = req.RequestUri!.ToString();
            if (url.EndsWith(".sha256", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($"{validHash}  MiHomeWin-Setup-1.2.0-win-x64.exe\n")
                });
            }

            exeDownloadCount++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(installerBytes)
            });
        });

        var update = new AppUpdateInfo
        {
            Version = "1.2.0",
            InstallerFileName = "MiHomeWin-Setup-1.2.0-win-x64.exe",
            InstallerDownloadUrl = "https://github.com/lakakala/mi-home-win/releases/download/v1.2.0/MiHomeWin-Setup-1.2.0-win-x64.exe",
            InstallerSizeBytes = installerBytes.Length,
            Sha256DownloadUrl = "https://github.com/lakakala/mi-home-win/releases/download/v1.2.0/MiHomeWin-Setup-1.2.0-win-x64.exe.sha256"
        };

        // Pre-create stale old installer to verify cleanup
        var oldInstaller = Path.Combine(_tempDir, "MiHomeWin-Setup-1.0.0-win-x64.exe");
        await File.WriteAllBytesAsync(oldInstaller, [1, 2, 3]);

        using var service = new GitHubAppUpdateService("1.0.0", updatesDirectory: _tempDir, handler: handler);
        var path1 = await service.DownloadInstallerAsync(update);

        Assert.True(File.Exists(path1));
        Assert.Equal(installerBytes, await File.ReadAllBytesAsync(path1));
        Assert.Equal(1, exeDownloadCount);
        Assert.False(File.Exists(oldInstaller));

        // Second call should verify existing file hash and skip re-downloading .exe
        var path2 = await service.DownloadInstallerAsync(update);
        Assert.Equal(path1, path2);
        Assert.Equal(1, exeDownloadCount);
    }

    [Fact]
    public async Task GitHubAppUpdateService_RejectsTamperedSha256AndNonHttpsUrls()
    {
        var handler = new StubHttpHandler((req, _) =>
        {
            if (req.RequestUri!.ToString().EndsWith(".sha256", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(new string('a', 64) + "  MiHomeWin-Setup-1.2.0-win-x64.exe\n")
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(Encoding.UTF8.GetBytes("corrupted-bytes"))
            });
        });

        using var service = new GitHubAppUpdateService("1.0.0", updatesDirectory: _tempDir, handler: handler);

        var tamperedUpdate = new AppUpdateInfo
        {
            Version = "1.2.0",
            InstallerFileName = "MiHomeWin-Setup-1.2.0-win-x64.exe",
            InstallerDownloadUrl = "https://example.com/setup.exe",
            Sha256DownloadUrl = "https://example.com/setup.exe.sha256"
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DownloadInstallerAsync(tamperedUpdate));
        Assert.Empty(Directory.GetFiles(_tempDir));

        var insecureUpdate = tamperedUpdate with { InstallerDownloadUrl = "http://example.com/setup.exe" };
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DownloadInstallerAsync(insecureUpdate));
    }

    [Fact]
    public async Task AppUpdateViewModel_RespectsPreferencesSkippedVersionAndHandlesUacCancellation()
    {
        var release = new AppUpdateInfo
        {
            Version = "1.1.0",
            ReleaseName = "MiHomeWin v1.1.0",
            InstallerFileName = "MiHomeWin-Setup-1.1.0-win-x64.exe",
            InstallerDownloadUrl = "https://example.com/MiHomeWin-Setup-1.1.0-win-x64.exe"
        };
        var prefsStore = new InMemoryUpdatePreferencesStore();
        await prefsStore.SaveAsync(new AppUpdatePreferences
        {
            AutoCheckOnStartup = true,
            IncludePrereleases = false,
            SkippedVersion = "1.1.0"
        });

        var stubSvc = new StubUpdateService(new AppUpdateCheckResult("1.0.0", true, release));
        var cancellingLauncher = new StubLauncher(shouldSucceed: false, failureMessage: "已取消安装升级（用户取消授权）。");
        var shell = new ShellViewModel(new DummyDataService(), updateService: stubSvc, updatePreferencesStore: prefsStore, updateLauncher: cancellingLauncher);

        // Startup check detects 1.1.0 but suppresses banner because user skipped 1.1.0
        await shell.UpdateVm.CheckOnStartupAsync();
        Assert.Equal(1, stubSvc.CheckCallCount);
        Assert.Equal(AppUpdateState.UpdateAvailable, shell.UpdateVm.State);
        Assert.False(shell.UpdateVm.HasVisibleUpdateBanner);

        // User initiates download & install, then cancels UAC -> app MUST NOT exit
        var exited = false;
        await shell.UpdateVm.DownloadAndInstallAsync(() => exited = true);
        Assert.False(exited);
        Assert.Equal(AppUpdateState.UpdateAvailable, shell.UpdateVm.State);
        Assert.Contains("取消", shell.UpdateVm.StatusMessage);

        // Now with succeeding launcher -> app exits cleanly
        var okLauncher = new StubLauncher(shouldSucceed: true);
        var shell2 = new ShellViewModel(new DummyDataService(), updateService: stubSvc, updatePreferencesStore: new InMemoryUpdatePreferencesStore(), updateLauncher: okLauncher);
        await shell2.UpdateVm.CheckForUpdatesAsync(silent: false);
        Assert.True(shell2.UpdateVm.HasVisibleUpdateBanner);

        await shell2.UpdateVm.DownloadAndInstallAsync(() => exited = true);
        Assert.True(exited);
        Assert.NotNull(okLauncher.LaunchedPath);
    }
}
