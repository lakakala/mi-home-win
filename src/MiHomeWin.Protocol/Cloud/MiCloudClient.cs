using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MiHomeWin.Protocol.Crypto;

namespace MiHomeWin.Protocol.Cloud;

/// <summary>
/// Native pure-C# Xiaomi Cloud (api.io.mi.com) client implementing the ENCRYPT-RC4 protocol
/// wire-compatible with com.xiaomi.smarthome and miio-cpp.
/// </summary>
public sealed class MiCloudClient : IDisposable
{
    private const string UserAgent = "miio-win/1.0";
    private const int MaxDeviceListPages = 50;
    private const int MaxPropertyBatchSize = 20;

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private int _nextRpcId;
    private bool _disposed;

    public MiCloudCredentials Credentials { get; }

    private MiCloudClient(MiCloudCredentials credentials, HttpClient http, bool ownsHttp)
    {
        Credentials = credentials;
        _http = http;
        _ownsHttp = ownsHttp;
    }

    /// <summary>
    /// Creates a cloud client from existing or persisted credentials.
    /// </summary>
    public static MiCloudClient FromCredentials(
        MiCloudCredentials credentials,
        HttpMessageHandler? handler = null)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        if (!credentials.IsValid)
        {
            throw new MiHomeAuthException("Invalid credentials: userId, ssecurity, and serviceToken are required.");
        }

        var actualHandler = handler ?? new SocketsHttpHandler
        {
            AllowAutoRedirect = true,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.None,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        };

        var http = new HttpClient(actualHandler, disposeHandler: handler is null)
        {
            Timeout = TimeSpan.FromSeconds(20)
        };

        return new MiCloudClient(credentials, http, ownsHttp: true);
    }

    /// <summary>
    /// Executes a raw ENCRYPT-RC4 signed Xiaomi Cloud API call and returns the decrypted JSON document.
    /// </summary>
    public async Task<JsonDocument> CallRawAsync(
        string path,
        HttpMethod method,
        IReadOnlyDictionary<string, string>? parameters = null,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!Credentials.IsValid)
        {
            throw new MiHomeAuthException("Not logged in (missing userId/ssecurity/serviceToken).");
        }

        var normalizedPath = path.StartsWith('/') ? path : "/" + path;
        var host = MiCloudRegion.GetApiHost(Credentials.Country);
        var url = $"https://{host}/app{normalizedPath}";

        var nonce = CloudSigner.GenerateNonce();
        var signedNonce = CloudSigner.ComputeSignedNonce(Credentials.Ssecurity, nonce);
        var signedForm = CloudSigner.SignAndEncryptRequest(
            url,
            method.Method,
            Credentials.Ssecurity,
            nonce,
            parameters);

        var encodedBody = CloudSigner.EncodeFormBody(signedForm);
        var requestUri = method == HttpMethod.Get && !string.IsNullOrEmpty(encodedBody)
            ? $"{url}?{encodedBody}"
            : url;

        using var request = new HttpRequestMessage(method, requestUri);
        request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
        request.Headers.TryAddWithoutValidation("Accept", "*/*");
        request.Headers.TryAddWithoutValidation("Accept-Encoding", "identity");
        request.Headers.TryAddWithoutValidation("MIOT-ENCRYPT-ALGORITHM", "ENCRYPT-RC4");
        request.Headers.TryAddWithoutValidation("x-xiaomi-protocal-flag-cli", "PROTOCAL-HTTP2");
        request.Headers.TryAddWithoutValidation("Cookie", BuildCookieHeader());

        if (method != HttpMethod.Get)
        {
            request.Content = new StringContent(encodedBody, Encoding.UTF8, "application/x-www-form-urlencoded");
        }

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new MiHomeNetworkException($"Cloud API request to {normalizedPath} failed: {ex.Message}", ex);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.Forbidden || response.StatusCode == HttpStatusCode.Unauthorized)
            {
                throw new MiHomeAuthException($"Cloud API access denied (HTTP {(int)response.StatusCode}); serviceToken may be expired.");
            }

            if (response.StatusCode != HttpStatusCode.OK)
            {
                throw new MiHomeException($"Cloud API {normalizedPath} failed: HTTP {(int)response.StatusCode}");
            }

            var rawBody = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            var miotEncoding = TryGetHeader(response, "miot-content-encoding");
            var plainBytes = DecryptResponse(rawBody, signedNonce, miotEncoding);

            if (plainBytes.Length == 0)
            {
                return JsonDocument.Parse("{}");
            }

            try
            {
                return JsonDocument.Parse(plainBytes);
            }
            catch (JsonException ex)
            {
                throw new MiHomeProtocolException($"Decrypted cloud response from {normalizedPath} is not valid JSON.", ex);
            }
        }
    }

    /// <summary>
    /// Lists all devices in the Xiaomi account (POST /v2/home/device_list_page, auto-paginated).
    /// </summary>
    public async Task<IReadOnlyList<CloudDeviceInfo>> GetDevicesAsync(CancellationToken cancellationToken = default)
    {
        var seen = new Dictionary<string, CloudDeviceInfo>(StringComparer.Ordinal);
        string? startDid = null;

        for (var page = 0; page < MaxDeviceListPages; page++)
        {
            var payloadObj = new JsonObject { ["dids"] = new JsonArray() };
            if (!string.IsNullOrEmpty(startDid))
            {
                payloadObj["start_did"] = startDid;
            }

            using var doc = await CallRawAsync(
                "/v2/home/device_list_page",
                HttpMethod.Post,
                new Dictionary<string, string> { ["data"] = payloadObj.ToJsonString() },
                cancellationToken).ConfigureAwait(false);

            if (!doc.RootElement.TryGetProperty("result", out var result) ||
                result.ValueKind != JsonValueKind.Object)
            {
                break;
            }

            if (result.TryGetProperty("list", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in list.EnumerateArray())
                {
                    var did = GetStringOrNumber(item, "did");
                    if (string.IsNullOrEmpty(did)) continue;

                    seen[did] = new CloudDeviceInfo
                    {
                        Did = did,
                        Model = GetString(item, "model"),
                        Name = GetString(item, "name"),
                        LocalIp = GetString(item, "localip"),
                        Token = GetString(item, "token"),
                        ParentId = GetStringOrNumber(item, "parent_id"),
                        IsOnline = GetBool(item, "isOnline"),
                        Mac = GetString(item, "mac"),
                        SpecType = GetString(item, "spec_type"),
                        Bssid = GetString(item, "bssid")
                    };
                }
            }

            var hasMore = GetBool(result, "has_more");
            var nextDid = GetStringOrNumber(result, "next_start_did");
            if (!hasMore || string.IsNullOrEmpty(nextDid) || nextDid == startDid)
            {
                break;
            }

            startDid = nextDid;
        }

        return seen.Values.ToList();
    }

    /// <summary>
    /// Lists homes and room assignments in the Xiaomi account (POST /v2/homeroom/gethome).
    /// </summary>
    public async Task<IReadOnlyList<CloudHomeInfo>> GetHomesAsync(CancellationToken cancellationToken = default)
    {
        const string RequestData = """{"fg":true,"fetch_share":true,"fetch_share_dev":true,"limit":300,"app_ver":7}""";

        using var doc = await CallRawAsync(
            "/v2/homeroom/gethome",
            HttpMethod.Post,
            new Dictionary<string, string> { ["data"] = RequestData },
            cancellationToken).ConfigureAwait(false);

        var homes = new List<CloudHomeInfo>();
        if (!doc.RootElement.TryGetProperty("result", out var result) ||
            result.ValueKind != JsonValueKind.Object)
        {
            return homes;
        }

        ParseHomeArray(result, "homelist", homes);
        ParseHomeArray(result, "share_homelist", homes);
        return homes;
    }

    /// <summary>
    /// Lists manual / smart scenes for a home (gracefully returns empty if endpoint unavailable).
    /// </summary>
    public async Task<IReadOnlyList<CloudSceneInfo>> GetScenesAsync(
        string homeId,
        CancellationToken cancellationToken = default)
    {
        var scenes = new List<CloudSceneInfo>();
        if (string.IsNullOrWhiteSpace(homeId)) return scenes;

        try
        {
            var payload = new JsonObject { ["home_id"] = homeId };
            using var doc = await CallRawAsync(
                "/appgateway/miot/appsceneservice/AppSceneService/GetSceneList",
                HttpMethod.Post,
                new Dictionary<string, string> { ["data"] = payload.ToJsonString() },
                cancellationToken).ConfigureAwait(false);

            if (doc.RootElement.TryGetProperty("result", out var result) &&
                result.ValueKind == JsonValueKind.Object &&
                result.TryGetProperty("scene_info_list", out var list) &&
                list.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in list.EnumerateArray())
                {
                    var id = GetStringOrNumber(item, "scene_id");
                    var name = GetString(item, "name");
                    if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(name)) continue;

                    var sceneType = GetInt(item, "type", 1);
                    scenes.Add(new CloudSceneInfo
                    {
                        SceneId = id,
                        Name = name,
                        HomeId = homeId,
                        IsEnabled = GetBool(item, "enable", defaultValue: true),
                        IsManual = sceneType == 1 || sceneType == 0
                    });
                }
            }
        }
        catch (MiHomeAuthException)
        {
            throw;
        }
        catch
        {
            // Scene gateway endpoint varies across regions/accounts; degrade gracefully.
        }

        return scenes;
    }

    /// <summary>
    /// Triggers a manual cloud scene by scene ID.
    /// </summary>
    public async Task<bool> RunSceneAsync(string sceneId, CancellationToken cancellationToken = default)
    {
        var payload = new JsonObject
        {
            ["scene_id"] = sceneId,
            ["trigger_key"] = "user.click"
        };

        using var doc = await CallRawAsync(
            "/appgateway/miot/appsceneservice/AppSceneService/RunScene",
            HttpMethod.Post,
            new Dictionary<string, string> { ["data"] = payload.ToJsonString() },
            cancellationToken).ConfigureAwait(false);

        return GetInt(doc.RootElement, "code", -1) == 0;
    }

    /// <summary>
    /// Relays an arbitrary JSON-RPC call to a device via the cloud (POST /home/rpc/&lt;did&gt;).
    /// </summary>
    public Task<JsonDocument> DeviceRpcAsync(
        string did,
        string method,
        JsonNode? parameters = null,
        CancellationToken cancellationToken = default)
    {
        var id = Interlocked.Increment(ref _nextRpcId);
        var payload = new JsonObject
        {
            ["id"] = id,
            ["method"] = method,
            ["params"] = parameters?.DeepClone() ?? new JsonArray()
        };

        return CallRawAsync(
            $"/home/rpc/{did}",
            HttpMethod.Post,
            new Dictionary<string, string> { ["data"] = payload.ToJsonString() },
            cancellationToken);
    }

    /// <summary>
    /// Reads MIoT-Spec properties for a single device (POST /miotspec/prop/get).
    /// </summary>
    public Task<JsonDocument> GetPropertiesRawAsync(
        string did,
        IReadOnlyList<SpecProperty> properties,
        CancellationToken cancellationToken = default)
    {
        var arr = new JsonArray();
        foreach (var p in properties)
        {
            arr.Add(new JsonObject
            {
                ["did"] = did,
                ["siid"] = p.Siid,
                ["piid"] = p.Piid
            });
        }

        var data = new JsonObject { ["params"] = arr }.ToJsonString();
        return CallRawAsync(
            "/miotspec/prop/get",
            HttpMethod.Post,
            new Dictionary<string, string> { ["data"] = data },
            cancellationToken);
    }

    /// <summary>
    /// Reads MIoT-Spec properties across multiple devices in automatic chunks of up to 20 items.
    /// </summary>
    public async Task<IReadOnlyList<SpecPropertyResult>> GetPropertiesBatchAsync(
        IReadOnlyList<SpecPropertyReadItem> items,
        CancellationToken cancellationToken = default)
    {
        var results = new List<SpecPropertyResult>(items.Count);
        for (var offset = 0; offset < items.Count; offset += MaxPropertyBatchSize)
        {
            var count = Math.Min(MaxPropertyBatchSize, items.Count - offset);
            var arr = new JsonArray();
            for (var i = 0; i < count; i++)
            {
                var item = items[offset + i];
                arr.Add(new JsonObject
                {
                    ["did"] = item.Did,
                    ["siid"] = item.Siid,
                    ["piid"] = item.Piid
                });
            }

            var data = new JsonObject { ["params"] = arr }.ToJsonString();
            using var doc = await CallRawAsync(
                "/miotspec/prop/get",
                HttpMethod.Post,
                new Dictionary<string, string> { ["data"] = data },
                cancellationToken).ConfigureAwait(false);

            ParseSpecResultArray(doc.RootElement, results);
        }

        return results;
    }

    /// <summary>
    /// Writes MIoT-Spec properties for a single device (POST /miotspec/prop/set).
    /// </summary>
    public Task<JsonDocument> SetPropertiesRawAsync(
        string did,
        IReadOnlyList<SpecPropertyValue> properties,
        CancellationToken cancellationToken = default)
    {
        var arr = new JsonArray();
        foreach (var p in properties)
        {
            arr.Add(new JsonObject
            {
                ["did"] = did,
                ["siid"] = p.Siid,
                ["piid"] = p.Piid,
                ["value"] = p.Value?.DeepClone()
            });
        }

        var data = new JsonObject { ["params"] = arr }.ToJsonString();
        return CallRawAsync(
            "/miotspec/prop/set",
            HttpMethod.Post,
            new Dictionary<string, string> { ["data"] = data },
            cancellationToken);
    }

    /// <summary>
    /// Writes MIoT-Spec properties across one or more devices and parses per-property results.
    /// </summary>
    public async Task<IReadOnlyList<SpecPropertyResult>> SetPropertiesBatchAsync(
        IReadOnlyList<SpecPropertyWriteItem> items,
        CancellationToken cancellationToken = default)
    {
        var results = new List<SpecPropertyResult>(items.Count);
        for (var offset = 0; offset < items.Count; offset += MaxPropertyBatchSize)
        {
            var count = Math.Min(MaxPropertyBatchSize, items.Count - offset);
            var arr = new JsonArray();
            for (var i = 0; i < count; i++)
            {
                var item = items[offset + i];
                arr.Add(new JsonObject
                {
                    ["did"] = item.Did,
                    ["siid"] = item.Siid,
                    ["piid"] = item.Piid,
                    ["value"] = item.Value?.DeepClone()
                });
            }

            var data = new JsonObject { ["params"] = arr }.ToJsonString();
            using var doc = await CallRawAsync(
                "/miotspec/prop/set",
                HttpMethod.Post,
                new Dictionary<string, string> { ["data"] = data },
                cancellationToken).ConfigureAwait(false);

            ParseSpecResultArray(doc.RootElement, results);
        }

        return results;
    }

    /// <summary>
    /// Invokes a MIoT-Spec action on a device (POST /miotspec/action).
    /// </summary>
    public Task<JsonDocument> InvokeActionAsync(
        string did,
        ushort siid,
        ushort aiid,
        JsonArray? inputs = null,
        CancellationToken cancellationToken = default)
    {
        var paramsObj = new JsonObject
        {
            ["did"] = did,
            ["siid"] = siid,
            ["aiid"] = aiid,
            ["in"] = inputs?.DeepClone() ?? new JsonArray()
        };

        var data = new JsonObject { ["params"] = paramsObj }.ToJsonString();
        return CallRawAsync(
            "/miotspec/action",
            HttpMethod.Post,
            new Dictionary<string, string> { ["data"] = data },
            cancellationToken);
    }

    /// <summary>
    /// Decrypts a Base64+RC4 Xiaomi Cloud response body, transparently gunzipping if
    /// MIOT-CONTENT-ENCODING specifies GZIP.
    /// </summary>
    internal static byte[] DecryptResponse(byte[] body, string signedNonce, string? miotContentEncoding)
    {
        if (body.Length == 0)
        {
            return [];
        }

        byte[] decoded;
        try
        {
            var b64 = Encoding.ASCII.GetString(body).Trim();
            decoded = Convert.FromBase64String(b64);
        }
        catch (FormatException ex)
        {
            throw new MiHomeProtocolException("Cloud response is not valid Base64.", ex);
        }

        var plain = CloudSigner.Rc4Decrypt(signedNonce, decoded);

        if (!string.IsNullOrEmpty(miotContentEncoding) &&
            miotContentEncoding.Contains("GZIP", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                using var input = new MemoryStream(plain);
                using var gzip = new GZipStream(input, CompressionMode.Decompress);
                using var output = new MemoryStream();
                gzip.CopyTo(output);
                return output.ToArray();
            }
            catch (Exception ex)
            {
                throw new MiHomeProtocolException("Failed to gunzip decrypted cloud response.", ex);
            }
        }

        return plain;
    }

    private string BuildCookieHeader()
    {
        return string.Join("; ",
            "sdkVersion=3.8.6",
            "deviceId=aaaaaa",
            "channel=MI_APP_STORE",
            $"userId={Credentials.UserId}",
            $"yetAnotherServiceToken={Credentials.ServiceToken}",
            $"serviceToken={Credentials.ServiceToken}");
    }

    private static string? TryGetHeader(HttpResponseMessage response, string headerName)
    {
        if (response.Headers.TryGetValues(headerName, out var headerValues))
        {
            return string.Join(",", headerValues);
        }

        if (response.Content.Headers.TryGetValues(headerName, out var contentValues))
        {
            return string.Join(",", contentValues);
        }

        return null;
    }

    private static void ParseHomeArray(JsonElement result, string propertyName, List<CloudHomeInfo> target)
    {
        if (!result.TryGetProperty(propertyName, out var array) || array.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var homeEl in array.EnumerateArray())
        {
            var homeId = GetStringOrNumber(homeEl, "id");
            if (string.IsNullOrEmpty(homeId)) continue;

            var rooms = new List<CloudRoomInfo>();
            if (homeEl.TryGetProperty("roomlist", out var roomArr) && roomArr.ValueKind == JsonValueKind.Array)
            {
                foreach (var roomEl in roomArr.EnumerateArray())
                {
                    var roomId = GetStringOrNumber(roomEl, "id");
                    var roomName = GetString(roomEl, "name");
                    if (string.IsNullOrEmpty(roomId)) continue;

                    rooms.Add(new CloudRoomInfo
                    {
                        RoomId = roomId,
                        Name = string.IsNullOrWhiteSpace(roomName) ? "未命名房间" : roomName,
                        Dids = GetStringArray(roomEl, "dids")
                    });
                }
            }

            var homeName = GetString(homeEl, "name");
            target.Add(new CloudHomeInfo
            {
                HomeId = homeId,
                Name = string.IsNullOrWhiteSpace(homeName) ? "我的家" : homeName,
                Address = GetString(homeEl, "address"),
                Dids = GetStringArray(homeEl, "dids"),
                Rooms = rooms
            });
        }
    }

    private static void ParseSpecResultArray(JsonElement root, List<SpecPropertyResult> target)
    {
        if (!root.TryGetProperty("result", out var resultEl) || resultEl.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var item in resultEl.EnumerateArray())
        {
            var did = GetStringOrNumber(item, "did");
            var siid = (ushort)GetInt(item, "siid", 0);
            var piid = (ushort)GetInt(item, "piid", 0);
            var code = GetInt(item, "code", -1);
            JsonElement? val = item.TryGetProperty("value", out var v) ? v.Clone() : null;
            target.Add(new SpecPropertyResult(did, siid, piid, code, val));
        }
    }

    private static IReadOnlyList<string> GetStringArray(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var list = new List<string>();
        foreach (var el in arr.EnumerateArray())
        {
            var s = el.ValueKind switch
            {
                JsonValueKind.String => el.GetString(),
                JsonValueKind.Number => el.GetRawText(),
                _ => null
            };
            if (!string.IsNullOrEmpty(s)) list.Add(s);
        }

        return list;
    }

    private static string GetString(JsonElement obj, string name)
    {
        return obj.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString() ?? string.Empty
            : string.Empty;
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

    private static int GetInt(JsonElement obj, string name, int defaultValue)
    {
        if (!obj.TryGetProperty(name, out var prop)) return defaultValue;
        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out var iv)) return iv;
        if (prop.ValueKind == JsonValueKind.String && int.TryParse(prop.GetString(), out iv)) return iv;
        return defaultValue;
    }

    private static bool GetBool(JsonElement obj, string name, bool defaultValue = false)
    {
        if (!obj.TryGetProperty(name, out var prop)) return defaultValue;
        return prop.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Number when prop.TryGetInt32(out var iv) => iv != 0,
            JsonValueKind.String when bool.TryParse(prop.GetString(), out var bv) => bv,
            _ => defaultValue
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
