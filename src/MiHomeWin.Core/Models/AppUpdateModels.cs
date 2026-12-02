using System.Globalization;

namespace MiHomeWin.Core.Models;

/// <summary>
/// Semantic version parser and comparator supporting optional leading 'v',
/// build metadata (+commitsha from SourceLink), and numeric prerelease ordering.
/// </summary>
public readonly record struct AppSemanticVersion(
    int Major,
    int Minor,
    int Patch,
    string? Prerelease = null) : IComparable<AppSemanticVersion>
{
    public bool IsPrerelease => !string.IsNullOrEmpty(Prerelease);

    public string NormalizedString => IsPrerelease
        ? $"{Major}.{Minor}.{Patch}-{Prerelease}"
        : $"{Major}.{Minor}.{Patch}";

    public override string ToString() => NormalizedString;

    public static bool TryParse(string? raw, out AppSemanticVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var span = raw.Trim().AsSpan();
        if (span.Length > 0 && (span[0] == 'v' || span[0] == 'V'))
        {
            span = span[1..];
        }

        // Strip SemVer build metadata (+gitsha)
        var plusIdx = span.IndexOf('+');
        if (plusIdx >= 0)
        {
            span = span[..plusIdx];
        }

        string? prerelease = null;
        var dashIdx = span.IndexOf('-');
        if (dashIdx >= 0)
        {
            prerelease = span[(dashIdx + 1)..].ToString().Trim();
            if (string.IsNullOrEmpty(prerelease))
            {
                prerelease = null;
            }
            span = span[..dashIdx];
        }

        var parts = span.ToString().Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || parts.Length > 4)
        {
            return false;
        }

        if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major) ||
            !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minor))
        {
            return false;
        }

        var patch = 0;
        if (parts.Length >= 3 &&
            !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out patch))
        {
            return false;
        }

        if (parts.Length == 4 &&
            !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out _))
        {
            return false;
        }

        version = new AppSemanticVersion(major, minor, patch, prerelease);
        return true;
    }

    public static string NormalizeDisplayVersion(string? raw)
    {
        if (TryParse(raw, out var parsed))
        {
            return parsed.NormalizedString;
        }

        if (string.IsNullOrWhiteSpace(raw))
        {
            return "1.0.0";
        }

        var trimmed = raw.Trim();
        if (trimmed.StartsWith('v') || trimmed.StartsWith('V'))
        {
            trimmed = trimmed[1..];
        }

        var plusIdx = trimmed.IndexOf('+');
        if (plusIdx >= 0)
        {
            trimmed = trimmed[..plusIdx];
        }

        return string.IsNullOrWhiteSpace(trimmed) ? "1.0.0" : trimmed;
    }

    public int CompareTo(AppSemanticVersion other)
    {
        var cmp = Major.CompareTo(other.Major);
        if (cmp != 0) return cmp;

        cmp = Minor.CompareTo(other.Minor);
        if (cmp != 0) return cmp;

        cmp = Patch.CompareTo(other.Patch);
        if (cmp != 0) return cmp;

        // Stable release has higher precedence than prerelease of same core version.
        if (!IsPrerelease && !other.IsPrerelease) return 0;
        if (!IsPrerelease) return 1;
        if (!other.IsPrerelease) return -1;

        var leftIds = Prerelease!.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var rightIds = other.Prerelease!.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var len = Math.Min(leftIds.Length, rightIds.Length);

        for (var i = 0; i < len; i++)
        {
            var leftIsNum = int.TryParse(leftIds[i], NumberStyles.None, CultureInfo.InvariantCulture, out var leftNum);
            var rightIsNum = int.TryParse(rightIds[i], NumberStyles.None, CultureInfo.InvariantCulture, out var rightNum);

            if (leftIsNum && rightIsNum)
            {
                cmp = leftNum.CompareTo(rightNum);
            }
            else if (leftIsNum != rightIsNum)
            {
                // SemVer 2.0: numeric identifiers always have lower precedence than non-numeric.
                cmp = leftIsNum ? -1 : 1;
            }
            else
            {
                cmp = string.Compare(leftIds[i], rightIds[i], StringComparison.OrdinalIgnoreCase);
            }

            if (cmp != 0) return cmp;
        }

        return leftIds.Length.CompareTo(rightIds.Length);
    }

    public static bool operator >(AppSemanticVersion left, AppSemanticVersion right) => left.CompareTo(right) > 0;
    public static bool operator <(AppSemanticVersion left, AppSemanticVersion right) => left.CompareTo(right) < 0;
    public static bool operator >=(AppSemanticVersion left, AppSemanticVersion right) => left.CompareTo(right) >= 0;
    public static bool operator <=(AppSemanticVersion left, AppSemanticVersion right) => left.CompareTo(right) <= 0;
}

public enum AppUpdateState
{
    Idle,
    Checking,
    UpToDate,
    UpdateAvailable,
    Downloading,
    Verifying,
    ReadyToInstall,
    Error
}

public sealed record AppUpdateInfo
{
    public string Version { get; init; } = string.Empty;
    public string TagName { get; init; } = string.Empty;
    public string ReleaseName { get; init; } = string.Empty;
    public string ReleaseNotes { get; init; } = string.Empty;
    public string ReleasePageUrl { get; init; } = string.Empty;
    public string InstallerFileName { get; init; } = string.Empty;
    public string InstallerDownloadUrl { get; init; } = string.Empty;
    public long InstallerSizeBytes { get; init; }
    public string? Sha256DownloadUrl { get; init; }
    public DateTimeOffset? PublishedAt { get; init; }
    public bool IsPrerelease { get; init; }
}

public sealed record AppUpdateCheckResult(
    string CurrentVersion,
    bool HasUpdate,
    AppUpdateInfo? LatestRelease,
    string? Message = null);

public sealed record AppUpdateDownloadProgress(
    long BytesReceived,
    long? TotalBytes,
    bool IsVerifying = false)
{
    public double Percentage => TotalBytes is > 0
        ? Math.Clamp((double)BytesReceived * 100.0 / TotalBytes.Value, 0.0, 100.0)
        : 0.0;
}

public sealed record AppUpdatePreferences
{
    public bool AutoCheckOnStartup { get; init; } = true;
    public bool IncludePrereleases { get; init; }
    public string SkippedVersion { get; init; } = string.Empty;
}
