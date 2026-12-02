using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using MiHomeWin.Core.Models;

namespace MiHomeWin.Core.Services;

/// <summary>
/// Checks GitHub Releases for newer MiHomeWin x64 Inno Setup installers,
/// streams downloads with progress, and enforces SHA256 integrity verification.
/// </summary>
public sealed class GitHubAppUpdateService : IAppUpdateService, IDisposable
{
    public const string DefaultRepository = "lakakala/mi-home-win";

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly string _updatesDirectory;

    public string CurrentVersion { get; }
    public string Repository { get; }
    public string ReleasesPageUrl => $"https://github.com/{Repository}/releases";

    public GitHubAppUpdateService(
        string currentVersion,
        string repository = DefaultRepository,
        string? updatesDirectory = null,
        HttpMessageHandler? handler = null)
    {
        CurrentVersion = AppSemanticVersion.NormalizeDisplayVersion(currentVersion);
        Repository = string.IsNullOrWhiteSpace(repository) ? DefaultRepository : repository.Trim();
        _updatesDirectory = updatesDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MiHomeWin",
            "updates");

        _ownsHttp = true;
        var actualHandler = handler ?? new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        };
        _http = new HttpClient(actualHandler, disposeHandler: handler is null)
        {
            // Large installer downloads can exceed 100s on slower links; API calls use per-request timeouts.
            Timeout = Timeout.InfiniteTimeSpan
        };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", $"MiHomeWin/{CurrentVersion}");
        _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/vnd.github+json");
        _http.DefaultRequestHeaders.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
    }

    public async Task<AppUpdateCheckResult> CheckForUpdateAsync(
        bool includePrereleases = false,
        CancellationToken cancellationToken = default)
    {
        using var apiCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        apiCts.CancelAfter(TimeSpan.FromSeconds(15));

        var endpoint = includePrereleases
            ? $"https://api.github.com/repos/{Repository}/releases?per_page=10"
            : $"https://api.github.com/repos/{Repository}/releases/latest";

        HttpResponseMessage response;
        try
        {
            response = await _http.GetAsync(endpoint, HttpCompletionOption.ResponseContentRead, apiCts.Token)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("连接 GitHub Releases 检查更新超时，请检查网络连接。", ex);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return new AppUpdateCheckResult(CurrentVersion, false, null, "暂无已发布的更新版本");
            }

            if (response.StatusCode == HttpStatusCode.Forbidden &&
                response.Headers.TryGetValues("X-RateLimit-Remaining", out var rem) &&
                rem.Any(v => v.Trim() == "0"))
            {
                throw new InvalidOperationException("GitHub API 请求频率受限，请稍后重试或前往发布页手动下载。");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"检查更新失败：GitHub 返回 HTTP {(int)response.StatusCode}");
            }

            var json = await response.Content.ReadAsStringAsync(apiCts.Token).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);

            AppUpdateInfo? latest = null;
            if (includePrereleases && doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                AppSemanticVersion? bestVersion = null;
                foreach (var item in doc.RootElement.EnumerateArray())
                {
                    var candidate = ParseReleaseElement(item);
                    if (candidate is null) continue;
                    if (!AppSemanticVersion.TryParse(candidate.Version, out var candidateVer)) continue;

                    if (bestVersion is null || candidateVer > bestVersion.Value)
                    {
                        bestVersion = candidateVer;
                        latest = candidate;
                    }
                }
            }
            else if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                latest = ParseReleaseElement(doc.RootElement);
            }

            if (latest is null)
            {
                return new AppUpdateCheckResult(CurrentVersion, false, null, "未找到可用的 Windows x64 安装包发布");
            }

            var hasUpdate = IsNewerVersion(CurrentVersion, latest.Version);
            return new AppUpdateCheckResult(
                CurrentVersion,
                hasUpdate,
                latest,
                hasUpdate ? $"发现新版本 v{latest.Version}" : $"当前已是最新版本 (v{CurrentVersion})");
        }
    }

    public async Task<string> DownloadInstallerAsync(
        AppUpdateInfo update,
        IProgress<AppUpdateDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);
        EnsureHttpsUrl(update.InstallerDownloadUrl, "安装包下载地址");

        var safeFileName = Path.GetFileName(update.InstallerFileName);
        if (string.IsNullOrWhiteSpace(safeFileName) ||
            !safeFileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("无效的安装包文件名。");
        }

        Directory.CreateDirectory(_updatesDirectory);
        var targetPath = Path.Combine(_updatesDirectory, safeFileName);
        var partPath = targetPath + ".part";

        string? expectedSha256 = null;
        if (!string.IsNullOrWhiteSpace(update.Sha256DownloadUrl))
        {
            EnsureHttpsUrl(update.Sha256DownloadUrl, "SHA256 校验文件地址");
            expectedSha256 = await FetchExpectedSha256Async(update.Sha256DownloadUrl, cancellationToken)
                .ConfigureAwait(false);
        }

        // Reuse an already-downloaded verified installer if present on disk.
        if (File.Exists(targetPath) && !string.IsNullOrEmpty(expectedSha256))
        {
            progress?.Report(new AppUpdateDownloadProgress(update.InstallerSizeBytes, update.InstallerSizeBytes, IsVerifying: true));
            var existingHash = await ComputeFileSha256Async(targetPath, cancellationToken).ConfigureAwait(false);
            if (string.Equals(existingHash, expectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                return targetPath;
            }
        }

        TryDeleteFile(partPath);

        try
        {
            using var response = await _http.GetAsync(
                update.InstallerDownloadUrl,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"下载安装包失败：HTTP {(int)response.StatusCode}");
            }

            var totalBytes = response.Content.Headers.ContentLength ??
                (update.InstallerSizeBytes > 0 ? update.InstallerSizeBytes : (long?)null);

            await using (var remoteStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var fileStream = new FileStream(
                partPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 65536,
                useAsync: true))
            {
                var buffer = new byte[65536];
                long received = 0;
                long lastReported = 0;
                progress?.Report(new AppUpdateDownloadProgress(0, totalBytes));

                while (true)
                {
                    var read = await remoteStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                    if (read == 0) break;

                    await fileStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    received += read;

                    if (received - lastReported >= 131072 || (totalBytes is > 0 && received >= totalBytes))
                    {
                        lastReported = received;
                        progress?.Report(new AppUpdateDownloadProgress(received, totalBytes));
                    }
                }

                await fileStream.FlushAsync(cancellationToken).ConfigureAwait(false);
                progress?.Report(new AppUpdateDownloadProgress(received, totalBytes ?? received, IsVerifying: expectedSha256 is not null));
            }

            if (!string.IsNullOrEmpty(expectedSha256))
            {
                var actualHash = await ComputeFileSha256Async(partPath, cancellationToken).ConfigureAwait(false);
                if (!string.Equals(actualHash, expectedSha256, StringComparison.OrdinalIgnoreCase))
                {
                    TryDeleteFile(partPath);
                    throw new InvalidOperationException("安装包 SHA256 完整性校验失败，文件可能已损坏，已中止升级。");
                }
            }

            File.Move(partPath, targetPath, overwrite: true);
            CleanupOldInstallers(targetPath);
            return targetPath;
        }
        catch
        {
            TryDeleteFile(partPath);
            throw;
        }
    }

    internal static bool IsNewerVersion(string currentVersion, string candidateVersion)
    {
        if (AppSemanticVersion.TryParse(currentVersion, out var current) &&
            AppSemanticVersion.TryParse(candidateVersion, out var candidate))
        {
            return candidate > current;
        }

        return false;
    }

    internal static string? ParseSha256Text(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        var firstLine = content.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
        if (string.IsNullOrEmpty(firstLine))
        {
            return null;
        }

        var token = firstLine.Split([' ', '\t', '*'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
        if (token is null || token.Length != 64)
        {
            return null;
        }

        foreach (var ch in token)
        {
            var isHex = (ch >= '0' && ch <= '9') ||
                        (ch >= 'a' && ch <= 'f') ||
                        (ch >= 'A' && ch <= 'F');
            if (!isHex)
            {
                return null;
            }
        }

        return token.ToLowerInvariant();
    }

    private async Task<string> FetchExpectedSha256Async(string sha256Url, CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(15));

        using var response = await _http.GetAsync(sha256Url, HttpCompletionOption.ResponseContentRead, timeoutCts.Token)
            .ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"获取安装包 SHA256 校验文件失败：HTTP {(int)response.StatusCode}");
        }

        var text = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
        var hash = ParseSha256Text(text);
        if (string.IsNullOrEmpty(hash))
        {
            throw new InvalidOperationException("SHA256 校验文件格式无效，无法验证安装包完整性。");
        }

        return hash;
    }

    private static async Task<string> ComputeFileSha256Async(string filePath, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 65536,
            useAsync: true);
        var hashBytes = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }

    private static AppUpdateInfo? ParseReleaseElement(JsonElement release)
    {
        if (release.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (GetBool(release, "draft"))
        {
            return null;
        }

        var tagName = GetString(release, "tag_name");
        if (!AppSemanticVersion.TryParse(tagName, out var parsedVersion))
        {
            return null;
        }

        if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        JsonElement? installerAsset = null;
        var assetList = new List<(string Name, string DownloadUrl, long Size)>();
        foreach (var asset in assets.EnumerateArray())
        {
            var name = GetString(asset, "name");
            var url = GetString(asset, "browser_download_url");
            var size = GetLong(asset, "size");
            if (string.IsNullOrWhiteSpace(name) || !IsHttpsUrl(url))
            {
                continue;
            }

            assetList.Add((name, url, size));
            if (installerAsset is null &&
                name.StartsWith("MiHomeWin-Setup-", StringComparison.OrdinalIgnoreCase) &&
                name.EndsWith("-win-x64.exe", StringComparison.OrdinalIgnoreCase))
            {
                installerAsset = asset;
            }
        }

        var matchedInstaller = installerAsset is not null
            ? assetList.FirstOrDefault(a => string.Equals(a.Name, GetString(installerAsset.Value, "name"), StringComparison.OrdinalIgnoreCase))
            : assetList.FirstOrDefault(a =>
                a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                a.Name.Contains("x64", StringComparison.OrdinalIgnoreCase));

        if (string.IsNullOrEmpty(matchedInstaller.Name))
        {
            return null;
        }

        var shaAsset = assetList.FirstOrDefault(a =>
            string.Equals(a.Name, $"{matchedInstaller.Name}.sha256", StringComparison.OrdinalIgnoreCase));

        var releaseName = GetString(release, "name");
        if (string.IsNullOrWhiteSpace(releaseName))
        {
            releaseName = $"MiHomeWin v{parsedVersion.NormalizedString}";
        }

        DateTimeOffset? publishedAt = null;
        var pubStr = GetString(release, "published_at");
        if (DateTimeOffset.TryParse(pubStr, out var parsedDate))
        {
            publishedAt = parsedDate;
        }

        return new AppUpdateInfo
        {
            Version = parsedVersion.NormalizedString,
            TagName = tagName,
            ReleaseName = releaseName,
            ReleaseNotes = GetString(release, "body").Trim(),
            ReleasePageUrl = GetString(release, "html_url"),
            InstallerFileName = matchedInstaller.Name,
            InstallerDownloadUrl = matchedInstaller.DownloadUrl,
            InstallerSizeBytes = matchedInstaller.Size,
            Sha256DownloadUrl = string.IsNullOrEmpty(shaAsset.DownloadUrl) ? null : shaAsset.DownloadUrl,
            PublishedAt = publishedAt,
            IsPrerelease = GetBool(release, "prerelease") || parsedVersion.IsPrerelease
        };
    }

    private void CleanupOldInstallers(string keepFilePath)
    {
        try
        {
            var keepFull = Path.GetFullPath(keepFilePath);
            foreach (var file in Directory.EnumerateFiles(_updatesDirectory))
            {
                if (string.Equals(Path.GetFullPath(file), keepFull, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                    file.EndsWith(".part", StringComparison.OrdinalIgnoreCase))
                {
                    TryDeleteFile(file);
                }
            }
        }
        catch
        {
            // Non-critical housekeeping failure.
        }
    }

    private static bool IsHttpsUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);

    private static void EnsureHttpsUrl(string url, string fieldName)
    {
        if (!IsHttpsUrl(url))
        {
            throw new InvalidOperationException($"{fieldName}必须使用安全的 HTTPS 协议。");
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Ignore cleanup failure.
        }
    }

    private static string GetString(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString() ?? string.Empty
            : string.Empty;

    private static bool GetBool(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.True;

    private static long GetLong(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.Number && prop.TryGetInt64(out var val)
            ? val
            : 0;

    public void Dispose()
    {
        if (_ownsHttp)
        {
            _http.Dispose();
        }
    }
}
