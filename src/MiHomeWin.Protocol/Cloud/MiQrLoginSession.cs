using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MiHomeWin.Protocol.Cloud;

/// <summary>
/// Xiaomi Account QR code login session matching com.xiaomi.accountsdk XMPassport
/// (getQRLoginUrl / loginByLongPolling) and miio-cpp QrLogin:
///   1. GET https://account.xiaomi.com/longPolling/loginUrl?sid=xiaomiio -> {qr, lp, loginUrl, timeout}
///   2. GET &lt;lp&gt; (server holds up to 300s until phone scans &amp; confirms) -> {userId, ssecurity, location, ...}
///   3. GET &lt;location&gt; (sts.api.io.mi.com) -> Set-Cookie: serviceToken
/// </summary>
public sealed class MiQrLoginSession : IDisposable
{
    private const string LoginUrlEndpoint = "https://account.xiaomi.com/longPolling/loginUrl?sid=xiaomiio";
    private const string JsonWrapperPrefix = "&&&START&&&";
    private const string UserAgent = "miio-win/1.0";

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly Dictionary<string, string> _cookies = new(StringComparer.Ordinal);
    private bool _disposed;

    public string QrContent { get; private set; } = string.Empty;
    public string LoginUrl { get; private set; } = string.Empty;
    public string LongPollUrl { get; private set; } = string.Empty;
    public int TimeoutSeconds { get; private set; } = 300;
    public MiCloudCredentials Credentials { get; private set; } = new();

    private MiQrLoginSession(HttpClient http, bool ownsHttp, string country)
    {
        _http = http;
        _ownsHttp = ownsHttp;
        Credentials = new MiCloudCredentials { Country = MiCloudRegion.Normalize(country) };
    }

    /// <summary>
    /// Initiates a new QR code login session with Xiaomi Account servers.
    /// </summary>
    public static async Task<MiQrLoginSession> BeginAsync(
        string country = MiCloudRegion.China,
        HttpMessageHandler? handler = null,
        CancellationToken cancellationToken = default)
    {
        var ownsHttp = true;
        var actualHandler = handler ?? new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.None
        };

        var http = new HttpClient(actualHandler, disposeHandler: handler is null)
        {
            Timeout = Timeout.InfiniteTimeSpan
        };

        var session = new MiQrLoginSession(http, ownsHttp, country);
        session._cookies["deviceId"] = GenerateDeviceId();

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(15));

            var (status, body) = await session.SendGetWithRedirectsAsync(LoginUrlEndpoint, timeoutCts.Token)
                .ConfigureAwait(false);

            if (status != HttpStatusCode.OK)
            {
                throw new MiHomeException($"QR login URL request failed: HTTP {(int)status}");
            }

            var unwrapped = UnwrapJsonBody(body);
            using var doc = JsonDocument.Parse(unwrapped);
            var root = doc.RootElement;

            if (!TryGetInt(root, "code", out var code) || code != 0)
            {
                throw new MiHomeException($"QR login URL request failed: {unwrapped}");
            }

            session.LongPollUrl = GetString(root, "lp");
            session.QrContent = GetString(root, "qr");
            session.LoginUrl = GetString(root, "loginUrl");
            if (TryGetInt(root, "timeout", out var timeoutSec) && timeoutSec > 0)
            {
                session.TimeoutSeconds = timeoutSec;
            }

            if (string.IsNullOrEmpty(session.LongPollUrl) || string.IsNullOrEmpty(session.QrContent))
            {
                throw new MiHomeException($"QR login URL response missing lp/qr: {unwrapped}");
            }

            return session;
        }
        catch (Exception ex) when (ex is not MiHomeException and not OperationCanceledException)
        {
            session.Dispose();
            throw new MiHomeNetworkException($"Failed to start QR login session: {ex.Message}", ex);
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Long-polls the server until confirmed, expired, cancelled, or timed out.
    /// </summary>
    public async Task<QrLoginStatus> PollAsync(
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (string.IsNullOrEmpty(LongPollUrl))
        {
            throw new MiHomeException("PollAsync called before BeginAsync.");
        }

        var effectiveTimeout = timeout ?? TimeSpan.FromSeconds(Math.Max(30, TimeoutSeconds));
        using var pollCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        pollCts.CancelAfter(effectiveTimeout);

        HttpStatusCode status;
        byte[] body;
        try
        {
            (status, body) = await SendGetWithRedirectsAsync(LongPollUrl, pollCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return QrLoginStatus.Cancelled;
        }
        catch (OperationCanceledException)
        {
            // Server-side long poll timed out cleanly before scan confirmation.
            return QrLoginStatus.Waiting;
        }
        catch (HttpRequestException)
        {
            // Transient disconnect during long poll -> caller can re-poll.
            return QrLoginStatus.Waiting;
        }
        catch (IOException)
        {
            return QrLoginStatus.Waiting;
        }

        if (status != HttpStatusCode.OK)
        {
            return QrLoginStatus.Error;
        }

        var text = UnwrapJsonBody(body);
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(text);
        }
        catch (JsonException)
        {
            // Non-JSON keepalive payload -> keep polling.
            return QrLoginStatus.Waiting;
        }

        using (doc)
        {
            var parsed = ParseQrLoginResult(doc.RootElement);
            if (parsed is null)
            {
                return QrLoginStatus.Expired;
            }

            var location = GetString(doc.RootElement, "location");
            if (string.IsNullOrWhiteSpace(location))
            {
                throw new MiHomeAuthException("QR login response missing sts location URL.");
            }

            parsed.Country = Credentials.Country;
            parsed.ServiceToken = await ExchangeServiceTokenAsync(location, cancellationToken).ConfigureAwait(false);
            Credentials = parsed;
            return QrLoginStatus.Confirmed;
        }
    }

    /// <summary>
    /// Creates a ready-to-use <see cref="MiCloudClient"/> from confirmed credentials.
    /// </summary>
    public MiCloudClient CreateCloudClient(HttpMessageHandler? handler = null)
    {
        if (!Credentials.IsValid)
        {
            throw new MiHomeAuthException("Cannot create MiCloudClient before QR login is confirmed.");
        }

        return MiCloudClient.FromCredentials(Credentials, handler);
    }

    /// <summary>
    /// Parses the QR long-poll confirmation payload into partial credentials (before sts exchange).
    /// Returns null if code != 0 or required fields (userId, ssecurity) are absent.
    /// </summary>
    public static MiCloudCredentials? ParseQrLoginResult(JsonElement response)
    {
        if (response.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (!TryGetInt(response, "code", out var code) || code != 0)
        {
            return null;
        }

        var userId = GetStringOrNumber(response, "userId");
        var ssecurity = GetString(response, "ssecurity");
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(ssecurity))
        {
            return null;
        }

        return new MiCloudCredentials
        {
            UserId = userId,
            Ssecurity = ssecurity,
            CUserId = GetString(response, "cUserId"),
            PassToken = GetString(response, "passToken")
        };
    }

    internal static string UnwrapJsonBody(byte[] body)
    {
        var text = Encoding.UTF8.GetString(body);
        if (text.StartsWith(JsonWrapperPrefix, StringComparison.Ordinal))
        {
            return text[JsonWrapperPrefix.Length..];
        }

        return text;
    }

    private async Task<string> ExchangeServiceTokenAsync(string location, CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(15));

        var (status, _) = await SendGetWithRedirectsAsync(location, timeoutCts.Token).ConfigureAwait(false);

        if (_cookies.TryGetValue("serviceToken", out var st) && !string.IsNullOrEmpty(st))
        {
            return st;
        }

        if (_cookies.TryGetValue("yetAnotherServiceToken", out var yst) && !string.IsNullOrEmpty(yst))
        {
            return yst;
        }

        throw new MiHomeAuthException($"No serviceToken cookie returned by sts exchange (HTTP {(int)status}).");
    }

    private async Task<(HttpStatusCode Status, byte[] Body)> SendGetWithRedirectsAsync(
        string url,
        CancellationToken cancellationToken)
    {
        var current = url;
        for (var hop = 0; hop < 5; hop++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            request.Headers.TryAddWithoutValidation("Accept", "*/*");
            request.Headers.TryAddWithoutValidation("Accept-Encoding", "identity");

            if (_cookies.Count > 0)
            {
                var cookieHeader = string.Join("; ", _cookies.Select(kv => $"{kv.Key}={kv.Value}"));
                request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
            }

            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken)
                .ConfigureAwait(false);

            CaptureSetCookies(response);

            var statusCode = (int)response.StatusCode;
            if (statusCode is >= 300 and < 400 && response.Headers.Location is not null)
            {
                var nextUri = response.Headers.Location.IsAbsoluteUri
                    ? response.Headers.Location
                    : new Uri(new Uri(current), response.Headers.Location);
                current = nextUri.ToString();
                continue;
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            return (response.StatusCode, bytes);
        }

        throw new MiHomeNetworkException("Too many redirects during Xiaomi account request.");
    }

    private void CaptureSetCookies(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var values))
        {
            return;
        }

        foreach (var raw in values)
        {
            var semi = raw.IndexOf(';');
            var pair = semi >= 0 ? raw[..semi] : raw;
            var eq = pair.IndexOf('=');
            if (eq <= 0) continue;

            var name = pair[..eq].Trim();
            var value = pair[(eq + 1)..].Trim();
            if (!string.IsNullOrEmpty(name))
            {
                _cookies[name] = value;
            }
        }
    }

    private static string GenerateDeviceId()
    {
        Span<byte> buf = stackalloc byte[8];
        RandomNumberGenerator.Fill(buf);
        return Convert.ToHexString(buf).ToLowerInvariant();
    }

    private static bool TryGetInt(JsonElement obj, string name, out int value)
    {
        value = 0;
        if (!obj.TryGetProperty(name, out var prop)) return false;
        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out value)) return true;
        if (prop.ValueKind == JsonValueKind.String && int.TryParse(prop.GetString(), out value)) return true;
        return false;
    }

    private static string GetString(JsonElement obj, string name)
    {
        if (obj.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String)
        {
            return prop.GetString() ?? string.Empty;
        }
        return string.Empty;
    }

    private static string GetStringOrNumber(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var prop)) return string.Empty;
        return prop.ValueKind switch
        {
            JsonValueKind.String => prop.GetString() ?? string.Empty,
            JsonValueKind.Number => prop.GetRawText(),
            _ => string.Empty
        };
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_ownsHttp)
        {
            _http.Dispose();
        }
    }
}
