using System.Text.Json.Serialization;

namespace MiHomeWin.Protocol.Cloud;

/// <summary>
/// Supported Xiaomi Cloud server regions and host mapping.
/// </summary>
public static class MiCloudRegion
{
    public const string China = "cn";
    public const string Singapore = "sg";
    public const string Germany = "de";
    public const string UnitedStates = "us";
    public const string Russia = "ru";
    public const string Taiwan = "tw";
    public const string India = "in";
    public const string EuropeI2 = "i2";

    public static IReadOnlyList<(string Code, string DisplayName)> SupportedRegions { get; } =
    [
        (China, "中国大陆 (cn)"),
        (Singapore, "新加坡 (sg)"),
        (Germany, "德国 / 欧洲 (de)"),
        (UnitedStates, "美国 (us)"),
        (Russia, "俄罗斯 (ru)"),
        (Taiwan, "中国台湾 (tw)"),
        (India, "印度 (in)")
    ];

    /// <summary>
    /// Resolves the API host: CN -> api.io.mi.com, otherwise &lt;country&gt;.api.io.mi.com.
    /// </summary>
    public static string GetApiHost(string? country)
    {
        if (string.IsNullOrWhiteSpace(country) ||
            country.Equals("cn", StringComparison.OrdinalIgnoreCase))
        {
            return "api.io.mi.com";
        }

        return $"{country.Trim().ToLowerInvariant()}.api.io.mi.com";
    }

    public static string Normalize(string? country)
    {
        return string.IsNullOrWhiteSpace(country) ? China : country.Trim().ToLowerInvariant();
    }
}

/// <summary>
/// Persisted Xiaomi Cloud login credentials obtained from QR code login.
/// </summary>
public sealed class MiCloudCredentials
{
    [JsonPropertyName("userId")]
    public string UserId { get; set; } = string.Empty;

    [JsonPropertyName("ssecurity")]
    public string Ssecurity { get; set; } = string.Empty;

    [JsonPropertyName("cUserId")]
    public string CUserId { get; set; } = string.Empty;

    [JsonPropertyName("passToken")]
    public string PassToken { get; set; } = string.Empty;

    [JsonPropertyName("serviceToken")]
    public string ServiceToken { get; set; } = string.Empty;

    [JsonPropertyName("country")]
    public string Country { get; set; } = MiCloudRegion.China;

    [JsonIgnore]
    public bool IsValid =>
        !string.IsNullOrWhiteSpace(UserId) &&
        !string.IsNullOrWhiteSpace(Ssecurity) &&
        !string.IsNullOrWhiteSpace(ServiceToken);
}

/// <summary>
/// Status returned by <see cref="MiQrLoginSession.PollAsync"/>.
/// </summary>
public enum QrLoginStatus
{
    /// <summary>QR code scanned and confirmed; Credentials are populated and ready.</summary>
    Confirmed,
    /// <summary>Still waiting for scan/confirmation (timeout or keepalive); poll again.</summary>
    Waiting,
    /// <summary>QR code expired or cancelled on phone; begin a new session.</summary>
    Expired,
    /// <summary>Polling cancelled locally via CancellationToken.</summary>
    Cancelled,
    /// <summary>Unexpected HTTP or protocol error.</summary>
    Error
}

/// <summary>
/// Device entry returned by POST /v2/home/device_list_page.
/// </summary>
public sealed class CloudDeviceInfo
{
    public string Did { get; init; } = string.Empty;
    public string Model { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string LocalIp { get; init; } = string.Empty;
    public string Token { get; init; } = string.Empty;
    public string ParentId { get; init; } = string.Empty;
    public bool IsOnline { get; init; }
    public string Mac { get; init; } = string.Empty;
    public string SpecType { get; init; } = string.Empty;
    public string Bssid { get; init; } = string.Empty;
}

/// <summary>
/// Room entry inside a Xiaomi Cloud home (/v2/homeroom/gethome).
/// </summary>
public sealed class CloudRoomInfo
{
    public string RoomId { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public IReadOnlyList<string> Dids { get; init; } = [];
}

/// <summary>
/// Home entry returned by POST /v2/homeroom/gethome.
/// </summary>
public sealed class CloudHomeInfo
{
    public string HomeId { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Address { get; init; } = string.Empty;
    public IReadOnlyList<string> Dids { get; init; } = [];
    public IReadOnlyList<CloudRoomInfo> Rooms { get; init; } = [];
}

/// <summary>
/// Scene or automation entry returned by Xiaomi Cloud scene endpoints.
/// </summary>
public sealed class CloudSceneInfo
{
    public string SceneId { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string HomeId { get; init; } = string.Empty;
    public bool IsEnabled { get; init; } = true;
    public bool IsManual { get; init; } = true;
}
