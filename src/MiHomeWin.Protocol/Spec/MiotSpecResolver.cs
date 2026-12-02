using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MiHomeWin.Protocol.Spec;

/// <summary>
/// Resolves MIoT-Spec v2 device URNs via https://miot-spec.org/miot-spec-v2/instance?type=...
/// with in-memory and optional disk caching, falling back to canonical MIoT defaults offline.
/// </summary>
public sealed class MiotSpecResolver : IDisposable
{
    private const string SpecEndpointBase = "https://miot-spec.org/miot-spec-v2/instance?type=";

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly string? _cacheDirectory;
    private readonly ConcurrentDictionary<string, DeviceSpecBinding> _memoryCache = new(StringComparer.Ordinal);
    private bool _disposed;

    public MiotSpecResolver(string? cacheDirectory = null, HttpMessageHandler? handler = null)
    {
        _cacheDirectory = cacheDirectory;
        _http = handler is not null
            ? new HttpClient(handler, disposeHandler: false)
            : new HttpClient();
        _http.Timeout = TimeSpan.FromSeconds(5);
        _ownsHttp = true;
    }

    /// <summary>
    /// Resolves a <see cref="DeviceSpecBinding"/> for the given spec URN and/or model.
    /// Never throws on network failures; falls back cleanly to canonical defaults.
    /// </summary>
    public async Task<DeviceSpecBinding> ResolveAsync(
        string? specTypeUrn,
        string? model,
        CancellationToken cancellationToken = default)
    {
        var cacheKey = !string.IsNullOrWhiteSpace(specTypeUrn)
            ? specTypeUrn.Trim()
            : $"model:{model ?? string.Empty}";

        if (_memoryCache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        if (!string.IsNullOrWhiteSpace(specTypeUrn))
        {
            var json = await TryLoadOrFetchSpecJsonAsync(specTypeUrn.Trim(), cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(json))
            {
                try
                {
                    var parsed = ParseSpecJson(specTypeUrn.Trim(), json);
                    _memoryCache[cacheKey] = parsed;
                    return parsed;
                }
                catch
                {
                    // Fall through to canonical default profile.
                }
            }
        }

        var fallback = CreateDefaultBinding(specTypeUrn, model);
        _memoryCache[cacheKey] = fallback;
        return fallback;
    }

    /// <summary>
    /// Parses a MIoT-Spec v2 instance JSON document directly into a <see cref="DeviceSpecBinding"/>.
    /// </summary>
    public static DeviceSpecBinding ParseSpecJson(string specTypeUrn, string specJson)
    {
        using var doc = JsonDocument.Parse(specJson);
        var root = doc.RootElement;

        var binding = new DeviceSpecBinding
        {
            SpecTypeUrn = specTypeUrn,
            DeviceServiceType = ExtractUrnTypeName(specTypeUrn),
            IsResolvedFromSpec = true
        };

        if (!root.TryGetProperty("services", out var services) || services.ValueKind != JsonValueKind.Array)
        {
            return binding;
        }

        foreach (var service in services.EnumerateArray())
        {
            if (!TryGetUShort(service, "iid", out var siid)) continue;
            var svcType = GetString(service, "type");
            var svcName = ExtractUrnTypeName(svcType);

            // Skip device-information metadata service (siid=1)
            if (svcName.Equals("device-information", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (service.TryGetProperty("properties", out var props) && props.ValueKind == JsonValueKind.Array)
            {
                foreach (var prop in props.EnumerateArray())
                {
                    if (!TryGetUShort(prop, "iid", out var piid)) continue;
                    var propName = ExtractUrnTypeName(GetString(prop, "type"));
                    var sp = new SpecProperty(siid, piid);
                    var range = TryParseValueRange(prop);
                    var valueList = TryParseValueList(prop);
                    var isReadable = IsPropertyReadable(prop);
                    if (!isReadable)
                    {
                        binding.NonReadableProperties.Add(sp);
                    }

                    MapProperty(binding, svcName, propName, sp, range, valueList);
                }
            }

            if (service.TryGetProperty("actions", out var actions) && actions.ValueKind == JsonValueKind.Array)
            {
                foreach (var act in actions.EnumerateArray())
                {
                    if (!TryGetUShort(act, "iid", out var aiid)) continue;
                    var actName = ExtractUrnTypeName(GetString(act, "type"));
                    var sa = new SpecAction(siid, aiid);

                    MapAction(binding, svcName, actName, sa);
                }
            }
        }

        return binding;
    }

    /// <summary>
    /// Creates a canonical default MIoT-Spec v2 binding when offline or spec_type is absent.
    /// </summary>
    public static DeviceSpecBinding CreateDefaultBinding(string? specTypeUrn, string? model)
    {
        var hint = $"{specTypeUrn} {model}".ToLowerInvariant();
        var binding = new DeviceSpecBinding
        {
            SpecTypeUrn = specTypeUrn ?? string.Empty,
            DeviceServiceType = ExtractUrnTypeName(specTypeUrn ?? string.Empty),
            IsResolvedFromSpec = false
        };

        if (hint.Contains("light") || hint.Contains("lamp") || hint.Contains("strip") || hint.Contains("ceil"))
        {
            binding.Power = new SpecProperty(2, 1);
            binding.Brightness = new SpecProperty(2, 2);
            binding.BrightnessRange = new SpecValueRange(1, 100, 1);
            binding.ColorTemperature = new SpecProperty(2, 3);
            binding.ColorTempRange = new SpecValueRange(2700, 6500, 1);
        }
        else if (hint.Contains("air-conditioner") || hint.Contains("aircondition") || hint.Contains("acpartner"))
        {
            binding.Power = new SpecProperty(2, 1);
            binding.AcMode = new SpecProperty(2, 2);
            binding.TargetTemperature = new SpecProperty(2, 4);
            binding.TargetTempRange = new SpecValueRange(16, 30, 0.5);
            binding.FanLevel = new SpecProperty(3, 2);
            binding.CurrentTemperature = new SpecProperty(4, 7);
            binding.RelativeHumidity = new SpecProperty(4, 1);
        }
        else if (hint.Contains("purifier") || hint.Contains("airpurifier"))
        {
            binding.Power = new SpecProperty(2, 1);
            binding.PurifierMode = new SpecProperty(2, 5);
            binding.Pm25Density = new SpecProperty(3, 6);
            binding.RelativeHumidity = new SpecProperty(3, 7);
            binding.CurrentTemperature = new SpecProperty(3, 8);
        }
        else if (hint.Contains("humidifier"))
        {
            binding.Power = new SpecProperty(2, 1);
            binding.TargetHumidity = new SpecProperty(2, 6);
            binding.RelativeHumidity = new SpecProperty(3, 9);
            binding.CurrentTemperature = new SpecProperty(3, 7);
        }
        else if (hint.Contains("curtain"))
        {
            binding.CurtainMotorControl = new SpecProperty(2, 2);
            binding.CurtainCurrentPosition = new SpecProperty(2, 6);
            binding.CurtainTargetPosition = new SpecProperty(2, 7);
        }
        else if (hint.Contains("vacuum") || hint.Contains("sweep"))
        {
            binding.VacuumStatus = new SpecProperty(2, 1);
            binding.VacuumStartSweep = new SpecAction(2, 1);
            binding.VacuumStopSweep = new SpecAction(2, 2);
            binding.VacuumStartCharge = new SpecAction(3, 1);
            binding.BatteryLevel = new SpecProperty(3, 1);
        }
        else if (hint.Contains("television") || hint.Contains(".tv."))
        {
            binding.Power = new SpecProperty(2, 1);
            binding.Volume = new SpecProperty(3, 1);
            binding.VolumeRange = new SpecValueRange(0, 100, 1);
            binding.Mute = new SpecProperty(3, 2);
            binding.MediaPlay = new SpecAction(4, 1);
            binding.MediaPause = new SpecAction(4, 2);
        }
        else if (hint.Contains("speaker") || hint.Contains("wifispeaker"))
        {
            binding.Volume = new SpecProperty(2, 1);
            binding.VolumeRange = new SpecValueRange(0, 100, 1);
            binding.Mute = new SpecProperty(2, 2);
            binding.MediaPlay = new SpecAction(3, 1);
            binding.MediaPause = new SpecAction(3, 2);
        }
        else if (hint.Contains("sensor") || hint.Contains("thermo") || hint.Contains("ht"))
        {
            binding.CurrentTemperature = new SpecProperty(2, 1);
            binding.RelativeHumidity = new SpecProperty(2, 2);
            binding.BatteryLevel = new SpecProperty(3, 1);
        }
        else if (hint.Contains("lock"))
        {
            binding.BatteryLevel = new SpecProperty(4, 1);
        }
        else
        {
            // Smart plug / switch / generic appliance
            binding.Power = new SpecProperty(2, 1);
            binding.PowerWatts = new SpecProperty(3, 6);
        }

        return binding;
    }

    private static void MapProperty(
        DeviceSpecBinding binding,
        string svcName,
        string propName,
        SpecProperty sp,
        SpecValueRange? range,
        List<(int Value, string Description)> valueList)
    {
        var svc = svcName.ToLowerInvariant();
        // Never bind primary device power/lighting controls from auxiliary LED, Wi-Fi, or custom services.
        if (svc is "indicator-light" or "night-light" or "backlight" or "wifi" or "guest-wifi"
            or "alarm" or "buzzer" or "screen" or "identify" or "remote-control-management"
            or "physical-controls-locked" or "no-disturb" or "custom" or "custom-function"
            or "set" or "auxiliary-switch" or "switch-sensor")
        {
            return;
        }

        switch (propName.ToLowerInvariant())
        {
            case "on":
                if (binding.Power is null &&
                    svc is "light" or "switch" or "outlet" or "air-conditioner" or "air-purifier"
                        or "humidifier" or "dehumidifier" or "fan" or "heater" or "television"
                        or "kettle" or "washer" or "dishwasher" or "oven" or "microwave-oven" or "cooker")
                {
                    binding.Power = sp;
                }
                break;

            case "brightness":
                if (svc == "light")
                {
                    binding.Brightness ??= sp;
                    binding.BrightnessRange ??= range;
                }
                break;

            case "color-temperature":
                if (svc == "light")
                {
                    binding.ColorTemperature ??= sp;
                    binding.ColorTempRange ??= range;
                }
                break;

            case "target-temperature":
                binding.TargetTemperature ??= sp;
                binding.TargetTempRange ??= range;
                break;

            case "temperature":
                binding.CurrentTemperature ??= sp;
                break;

            case "relative-humidity":
                binding.RelativeHumidity ??= sp;
                break;

            case "target-humidity":
                binding.TargetHumidity ??= sp;
                break;

            case "pm2.5-density":
                binding.Pm25Density ??= sp;
                break;

            case "mode":
                if (svc == "air-conditioner" && binding.AcMode is null)
                {
                    binding.AcMode = sp;
                    PopulateEnumMaps(valueList, binding.AcModeNameToValue, binding.AcModeValueToName);
                }
                else if (svc == "air-purifier" && binding.PurifierMode is null)
                {
                    binding.PurifierMode = sp;
                    PopulateEnumMaps(valueList, binding.PurifierModeNameToValue, binding.PurifierModeValueToName);
                }
                break;

            case "fan-level":
                if (binding.FanLevel is null)
                {
                    binding.FanLevel = sp;
                    PopulateEnumMaps(valueList, binding.FanLevelNameToValue, binding.FanLevelValueToName);
                }
                break;

            case "current-position":
                if (svc is "curtain" or "window-opener")
                {
                    binding.CurtainCurrentPosition ??= sp;
                }
                break;

            case "target-position":
                if (svc is "curtain" or "window-opener")
                {
                    binding.CurtainTargetPosition ??= sp;
                }
                break;

            case "motor-control":
                if (svc is "curtain" or "window-opener" && binding.CurtainMotorControl is null)
                {
                    binding.CurtainMotorControl = sp;
                    foreach (var (val, desc) in valueList)
                    {
                        if (!string.IsNullOrWhiteSpace(desc))
                        {
                            binding.CurtainMotorControlNameToValue.TryAdd(desc, val);
                        }
                    }
                }
                break;

            case "status":
                if (svc == "vacuum")
                {
                    binding.VacuumStatus ??= sp;
                }
                break;

            case "volume":
                if (svc is "speaker" or "television")
                {
                    binding.Volume ??= sp;
                    binding.VolumeRange ??= range;
                }
                break;

            case "mute":
                if (svc is "speaker" or "television")
                {
                    binding.Mute ??= sp;
                }
                break;

            case "playing-state":
                if (svc is "play-control" or "speaker" or "television")
                {
                    binding.PlayingState ??= sp;
                }
                break;

            case "battery-level":
                binding.BatteryLevel ??= sp;
                break;

            case "electric-power":
                binding.PowerWatts ??= sp;
                break;
        }
    }

    private static void MapAction(DeviceSpecBinding binding, string svcName, string actName, SpecAction sa)
    {
        switch (actName.ToLowerInvariant())
        {
            case "start-sweep":
                binding.VacuumStartSweep ??= sa;
                break;
            case "stop-sweeping":
                binding.VacuumStopSweep ??= sa;
                break;
            case "start-charge":
                binding.VacuumStartCharge ??= sa;
                break;
            case "play":
                binding.MediaPlay ??= sa;
                break;
            case "pause":
                binding.MediaPause ??= sa;
                break;
        }
    }

    private async Task<string?> TryLoadOrFetchSpecJsonAsync(string specTypeUrn, CancellationToken cancellationToken)
    {
        var cachePath = GetDiskCachePath(specTypeUrn);
        if (cachePath is not null && File.Exists(cachePath))
        {
            try
            {
                return await File.ReadAllTextAsync(cachePath, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                // Ignore corrupt cache read and re-fetch.
            }
        }

        try
        {
            var url = SpecEndpointBase + Uri.EscapeDataString(specTypeUrn);
            using var response = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (cachePath is not null && !string.IsNullOrWhiteSpace(json))
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
                    await File.WriteAllTextAsync(cachePath, json, cancellationToken).ConfigureAwait(false);
                }
                catch
                {
                    // Cache write failures are non-fatal.
                }
            }

            return json;
        }
        catch
        {
            return null;
        }
    }

    private string? GetDiskCachePath(string specTypeUrn)
    {
        if (string.IsNullOrWhiteSpace(_cacheDirectory)) return null;
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(specTypeUrn))).ToLowerInvariant();
        return Path.Combine(_cacheDirectory, $"{hash}.json");
    }

    internal static string ExtractUrnTypeName(string urn)
    {
        if (string.IsNullOrWhiteSpace(urn)) return string.Empty;
        // Format: urn:miot-spec-v2:<kind>:<name>:<hex>[:...]
        var parts = urn.Split(':');
        return parts.Length >= 4 ? parts[3] : urn;
    }

    private static bool IsPropertyReadable(JsonElement prop)
    {
        if (!prop.TryGetProperty("access", out var access) || access.ValueKind != JsonValueKind.Array)
        {
            // Specs without an explicit access array (e.g. minimal fixtures) default to readable.
            return true;
        }

        foreach (var item in access.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String &&
                string.Equals(item.GetString(), "read", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static SpecValueRange? TryParseValueRange(JsonElement prop)
    {
        if (!prop.TryGetProperty("value-range", out var arr) ||
            arr.ValueKind != JsonValueKind.Array ||
            arr.GetArrayLength() < 2)
        {
            return null;
        }

        var min = arr[0].GetDouble();
        var max = arr[1].GetDouble();
        var step = arr.GetArrayLength() >= 3 ? arr[2].GetDouble() : 1.0;
        return new SpecValueRange(min, max, step);
    }

    private static List<(int Value, string Description)> TryParseValueList(JsonElement prop)
    {
        var list = new List<(int, string)>();
        if (!prop.TryGetProperty("value-list", out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return list;
        }

        foreach (var item in arr.EnumerateArray())
        {
            if (item.TryGetProperty("value", out var v) && v.TryGetInt32(out var iv))
            {
                var desc = GetString(item, "description");
                list.Add((iv, desc));
            }
        }

        return list;
    }

    private static void PopulateEnumMaps(
        List<(int Value, string Description)> list,
        Dictionary<string, int> nameToVal,
        Dictionary<int, string> valToName)
    {
        foreach (var (value, description) in list)
        {
            if (string.IsNullOrWhiteSpace(description)) continue;
            nameToVal.TryAdd(description, value);
            valToName.TryAdd(value, description);
        }
    }

    private static bool TryGetUShort(JsonElement obj, string name, out ushort value)
    {
        value = 0;
        return obj.TryGetProperty(name, out var prop) &&
               prop.ValueKind == JsonValueKind.Number &&
               prop.TryGetUInt16(out value);
    }

    private static string GetString(JsonElement obj, string name)
    {
        return obj.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString() ?? string.Empty
            : string.Empty;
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
