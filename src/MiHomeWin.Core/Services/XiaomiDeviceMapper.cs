using System.Text.Json;
using System.Text.Json.Nodes;
using MiHomeWin.Core.Models;
using MiHomeWin.Protocol;
using MiHomeWin.Protocol.Cloud;
using MiHomeWin.Protocol.Spec;

namespace MiHomeWin.Core.Services;

/// <summary>
/// Maps Xiaomi Cloud devices, MIoT-Spec property snapshots, and UI control actions
/// to and from <see cref="SmartDevice"/> and <see cref="CameraFeed"/> domain models.
/// </summary>
public static class XiaomiDeviceMapper
{
    public static bool IsCameraDevice(CloudDeviceInfo device)
    {
        var hint = $"{device.SpecType} {device.Model}".ToLowerInvariant();
        return hint.Contains(":camera:") || hint.Contains(".camera.") || hint.Contains("ipc") || hint.Contains("doorbell");
    }

    public static (DeviceType Type, DeviceCategory Category) ClassifyDevice(CloudDeviceInfo device)
    {
        var spec = device.SpecType.ToLowerInvariant();
        var model = device.Model.ToLowerInvariant();
        var hint = $"{spec} {model}";

        if (hint.Contains("strip") || hint.Contains("lightstrip"))
        {
            return (DeviceType.LightStrip, DeviceCategory.Lighting);
        }
        if (hint.Contains("lamp") || hint.Contains("desklamp") || hint.Contains("table"))
        {
            return (DeviceType.DeskLamp, DeviceCategory.Lighting);
        }
        if (hint.Contains(":light:") || hint.Contains(".light.") || hint.Contains("ceil") || hint.Contains("bulb"))
        {
            return (DeviceType.CeilingLight, DeviceCategory.Lighting);
        }
        if (hint.Contains("air-conditioner") || hint.Contains("aircondition") || hint.Contains("acpartner"))
        {
            return (DeviceType.AirConditioner, DeviceCategory.Climate);
        }
        if (hint.Contains("air-purifier") || hint.Contains("airpurifier") || hint.Contains("purifier"))
        {
            return (DeviceType.AirPurifier, DeviceCategory.Climate);
        }
        if (hint.Contains("humidifier"))
        {
            return (DeviceType.Humidifier, DeviceCategory.Climate);
        }
        if (hint.Contains("curtain"))
        {
            return (DeviceType.Curtain, DeviceCategory.Curtain);
        }
        if (hint.Contains("vacuum") || hint.Contains("sweep"))
        {
            return (DeviceType.RobotVacuum, DeviceCategory.Appliance);
        }
        if (hint.Contains(":lock:") || hint.Contains(".lock."))
        {
            return (DeviceType.SmartLock, DeviceCategory.Security);
        }
        if (hint.Contains("temperature-humidity-sensor") || hint.Contains("sensor_ht") ||
            hint.Contains("thermo") || hint.Contains("weather") || hint.Contains("hygro"))
        {
            return (DeviceType.TempHumiditySensor, DeviceCategory.Climate);
        }
        if (hint.Contains(":speaker:") || hint.Contains("wifispeaker") || hint.Contains("soundbox"))
        {
            return (DeviceType.SmartSpeaker, DeviceCategory.Entertainment);
        }
        if (hint.Contains(":television:") || hint.Contains(".tv.") || hint.Contains("mitv"))
        {
            return (DeviceType.SmartTv, DeviceCategory.Entertainment);
        }

        return (DeviceType.SmartPlug, DeviceCategory.Appliance);
    }

    public static SmartDevice ToSmartDevice(
        CloudDeviceInfo raw,
        string roomId,
        string roomName,
        DeviceSpecBinding binding,
        bool isFavorite = true)
    {
        var (type, category) = ClassifyDevice(raw);
        var modelSubtitle = string.IsNullOrWhiteSpace(raw.Model)
            ? $"DID {raw.Did}"
            : $"{raw.Model} · DID {raw.Did}";

        return new SmartDevice
        {
            Id = raw.Did,
            ProtocolDid = raw.Did,
            ProtocolModel = raw.Model,
            SpecTypeUrn = raw.SpecType,
            ParentDid = raw.ParentId,
            SpecBinding = binding,
            Name = string.IsNullOrWhiteSpace(raw.Name) ? raw.Model : raw.Name,
            RoomId = roomId,
            RoomName = roomName,
            ModelSubtitle = modelSubtitle,
            Type = type,
            Category = category,
            IsOnline = raw.IsOnline,
            IsOn = false,
            CurtainPosition = type == DeviceType.Curtain ? 0 : 80,
            IsFavorite = isFavorite,
            IsFeaturedLargeCard = type is DeviceType.AirConditioner or DeviceType.SmartSpeaker,
            LastEventTime = raw.IsOnline ? "米家云端在线" : "设备离线",
            LockStateText = raw.IsOnline ? "在线守护中" : "设备离线"
        };
    }

    public static CameraFeed ToCameraFeed(CloudDeviceInfo raw, string roomName)
    {
        return new CameraFeed
        {
            Id = raw.Did,
            Name = string.IsNullOrWhiteSpace(raw.Name) ? raw.Model : raw.Name,
            RoomName = roomName,
            ModelName = string.IsNullOrWhiteSpace(raw.Model) ? $"DID {raw.Did}" : raw.Model,
            ResolutionBadge = "米家云端摄像机",
            IsOnline = raw.IsOnline,
            SupportsPtz = raw.Model.Contains("ptz", StringComparison.OrdinalIgnoreCase) ||
                          raw.Name.Contains("云台", StringComparison.OrdinalIgnoreCase),
            RecentEvents =
            [
                new CameraMotionEvent
                {
                    Time = DateTime.Now.ToString("HH:mm"),
                    Tag = raw.IsOnline ? "云端在线" : "设备离线",
                    Description = $"设备型号 {raw.Model} (DID {raw.Did})，暂未开启实时视频流拉取。"
                }
            ]
        };
    }

    /// <summary>
    /// Applies MIoT /miotspec/prop/get results onto a <see cref="SmartDevice"/> instance.
    /// </summary>
    public static void ApplyPropertyResults(SmartDevice device, IEnumerable<SpecPropertyResult> results)
    {
        var binding = device.SpecBinding;
        if (binding is null) return;

        var list = results as IList<SpecPropertyResult> ?? results.ToList();
        var hasCurrentCurtainPos = binding.CurtainCurrentPosition is { } curPosSp &&
            list.Any(r => r.IsSuccess && r.Value.HasValue && r.Siid == curPosSp.Siid && r.Piid == curPosSp.Piid);

        foreach (var item in list)
        {
            if (!item.IsSuccess || !item.Value.HasValue) continue;
            var sp = new SpecProperty(item.Siid, item.Piid);
            var val = item.Value.Value;

            if (binding.Power == sp && TryReadBool(val, out var power))
            {
                // For curtains, power state is driven by physical current-position (> 0), not auxiliary switches.
                if (device.Type != DeviceType.Curtain || !hasCurrentCurtainPos)
                {
                    device.IsOn = power;
                }
            }
            else if (binding.Brightness == sp && TryReadInt(val, out var brightness))
            {
                device.Brightness = ScaleFromRange(brightness, binding.BrightnessRange, 1, 100);
            }
            else if (binding.ColorTemperature == sp && TryReadInt(val, out var ct))
            {
                device.ColorTemperature = ct;
            }
            else if (binding.TargetTemperature == sp && TryReadDouble(val, out var targetTemp))
            {
                device.TargetTemperature = targetTemp;
            }
            else if (binding.CurrentTemperature == sp && TryReadDouble(val, out var curTemp))
            {
                device.CurrentTemperature = Math.Round(curTemp, 1);
            }
            else if (binding.RelativeHumidity == sp && TryReadInt(val, out var humidity))
            {
                device.Humidity = Math.Clamp(humidity, 0, 100);
            }
            else if (binding.Pm25Density == sp && TryReadInt(val, out var pm25))
            {
                device.Pm25 = Math.Max(0, pm25);
            }
            else if (binding.AcMode == sp && TryReadInt(val, out var acModeVal))
            {
                device.AcMode = MapIntToAcMode(acModeVal, binding);
            }
            else if (binding.FanLevel == sp && TryReadInt(val, out var fanVal))
            {
                device.FanSpeed = MapIntToFanSpeed(fanVal, binding);
            }
            else if (binding.PurifierMode == sp && TryReadInt(val, out var purVal))
            {
                device.PurifierMode = MapIntToPurifierMode(purVal, binding);
            }
            else if (binding.CurtainCurrentPosition == sp && TryReadInt(val, out var curtainPos))
            {
                device.SetCurtainPositionAndSync(curtainPos);
            }
            else if (binding.CurtainTargetPosition == sp && !hasCurrentCurtainPos && TryReadInt(val, out var targetCurtainPos))
            {
                device.SetCurtainPositionAndSync(targetCurtainPos);
            }
            else if (binding.VacuumStatus == sp && TryReadInt(val, out var vacVal))
            {
                device.VacuumStatus = vacVal switch
                {
                    2 => VacuumStatus.Cleaning,
                    3 => VacuumStatus.Paused,
                    4 or 5 => VacuumStatus.Returning,
                    _ => VacuumStatus.Docked
                };
                device.IsOn = device.VacuumStatus == VacuumStatus.Cleaning;
            }
            else if (binding.Volume == sp && TryReadInt(val, out var vol))
            {
                device.Volume = ScaleFromRange(vol, binding.VolumeRange, 0, 100);
            }
            else if (binding.Mute == sp && TryReadBool(val, out var muted))
            {
                if (device.Type == DeviceType.SmartSpeaker)
                {
                    if (muted)
                    {
                        device.IsPlaying = false;
                        device.IsOn = false;
                    }
                    else if (!device.IsOn)
                    {
                        device.IsOn = true;
                    }
                }
            }
            else if (binding.PlayingState == sp && TryReadInt(val, out var playState))
            {
                // MIoT play-control:playing-state -> 1 = Playing, 0/2 = Paused/Stopped
                device.IsPlaying = playState == 1;
                if (device.IsPlaying)
                {
                    device.IsOn = true;
                }
            }
            else if (binding.BatteryLevel == sp && TryReadInt(val, out var batt))
            {
                device.BatteryPercent = Math.Clamp(batt, 0, 100);
            }
            else if (binding.PowerWatts == sp && TryReadDouble(val, out var watts))
            {
                device.PowerWatts = Math.Round(Math.Max(0, watts), 1);
            }
        }
    }

    /// <summary>
    /// Converts a UI <see cref="DeviceControlRequest"/> into MIoT property writes and/or an action invocation.
    /// </summary>
    public static (List<SpecPropertyValue> Properties, SpecAction? Action) BuildCloudCommand(DeviceControlRequest request)
    {
        var props = new List<SpecPropertyValue>();
        SpecAction? action = null;

        var device = request.Device;
        var binding = device.SpecBinding ?? MiotSpecResolver.CreateDefaultBinding(device.SpecTypeUrn, device.ProtocolModel);

        switch (request.Kind)
        {
            case DeviceControlKind.Power:
                if (device.Type == DeviceType.Curtain)
                {
                    if (binding.CurtainTargetPosition is { } tp)
                    {
                        props.Add(SpecPropertyValue.FromInt(tp.Siid, tp.Piid, device.CurtainPosition));
                    }
                    else if (binding.CurtainMotorControl is { } mc)
                    {
                        props.Add(SpecPropertyValue.FromInt(mc.Siid, mc.Piid, ResolveCurtainMotorControl(binding, open: device.IsOn)));
                    }
                }
                else if (device.Type == DeviceType.RobotVacuum)
                {
                    action = device.IsOn ? binding.VacuumStartSweep : binding.VacuumStopSweep;
                }
                else if (device.Type == DeviceType.SmartSpeaker && binding.Power is null)
                {
                    action = device.IsPlaying ? binding.MediaPlay : binding.MediaPause;
                }
                else if (binding.Power is { } pwr)
                {
                    props.Add(SpecPropertyValue.FromBool(pwr.Siid, pwr.Piid, device.IsOn));
                }
                break;

            case DeviceControlKind.Brightness:
                if (binding.Power is { } lp)
                {
                    props.Add(SpecPropertyValue.FromBool(lp.Siid, lp.Piid, true));
                }
                if (binding.Brightness is { } br)
                {
                    var scaled = ScaleToRange(device.Brightness, 1, 100, binding.BrightnessRange);
                    props.Add(SpecPropertyValue.FromInt(br.Siid, br.Piid, scaled));
                }
                break;

            case DeviceControlKind.ColorTemperature:
                if (binding.Power is { } cp)
                {
                    props.Add(SpecPropertyValue.FromBool(cp.Siid, cp.Piid, true));
                }
                if (binding.ColorTemperature is { } ct)
                {
                    var clamped = ClampToRange(device.ColorTemperature, binding.ColorTempRange);
                    props.Add(SpecPropertyValue.FromInt(ct.Siid, ct.Piid, clamped));
                }
                break;

            case DeviceControlKind.LightPreset:
                if (binding.Power is { } pp)
                {
                    props.Add(SpecPropertyValue.FromBool(pp.Siid, pp.Piid, device.IsOn));
                }
                if (binding.Brightness is { } pbr)
                {
                    props.Add(SpecPropertyValue.FromInt(pbr.Siid, pbr.Piid, ScaleToRange(device.Brightness, 1, 100, binding.BrightnessRange)));
                }
                if (binding.ColorTemperature is { } pct)
                {
                    props.Add(SpecPropertyValue.FromInt(pct.Siid, pct.Piid, ClampToRange(device.ColorTemperature, binding.ColorTempRange)));
                }
                break;

            case DeviceControlKind.TargetTemperature:
                if (binding.Power is { } acPwr)
                {
                    props.Add(SpecPropertyValue.FromBool(acPwr.Siid, acPwr.Piid, device.IsOn));
                }
                if (binding.TargetTemperature is { } tt)
                {
                    var targetVal = device.TargetTemperature;
                    if (binding.TargetTempRange is { } range)
                    {
                        targetVal = Math.Clamp(targetVal, range.Min, range.Max);
                        if (Math.Abs(range.Step - 1.0) < 0.01)
                        {
                            props.Add(SpecPropertyValue.FromInt(tt.Siid, tt.Piid, (int)Math.Round(targetVal)));
                        }
                        else
                        {
                            props.Add(SpecPropertyValue.FromDouble(tt.Siid, tt.Piid, targetVal));
                        }
                    }
                    else
                    {
                        props.Add(SpecPropertyValue.FromDouble(tt.Siid, tt.Piid, targetVal));
                    }
                }
                break;

            case DeviceControlKind.AcMode:
                if (binding.Power is { } mp)
                {
                    props.Add(SpecPropertyValue.FromBool(mp.Siid, mp.Piid, true));
                }
                if (binding.AcMode is { } am)
                {
                    props.Add(SpecPropertyValue.FromInt(am.Siid, am.Piid, MapAcModeToInt(device.AcMode, binding)));
                }
                break;

            case DeviceControlKind.FanSpeed:
                if (binding.Power is { } fp)
                {
                    props.Add(SpecPropertyValue.FromBool(fp.Siid, fp.Piid, true));
                }
                if (binding.FanLevel is { } fl)
                {
                    props.Add(SpecPropertyValue.FromInt(fl.Siid, fl.Piid, MapFanSpeedToInt(device.FanSpeed, binding)));
                }
                break;

            case DeviceControlKind.PurifierMode:
                if (binding.Power is { } purPwr)
                {
                    props.Add(SpecPropertyValue.FromBool(purPwr.Siid, purPwr.Piid, true));
                }
                if (binding.PurifierMode is { } pm)
                {
                    props.Add(SpecPropertyValue.FromInt(pm.Siid, pm.Piid, MapPurifierModeToInt(device.PurifierMode, binding)));
                }
                break;

            case DeviceControlKind.CurtainPosition:
                if (binding.CurtainTargetPosition is { } ctp)
                {
                    props.Add(SpecPropertyValue.FromInt(ctp.Siid, ctp.Piid, device.CurtainPosition));
                }
                else if (binding.CurtainMotorControl is { } cmc)
                {
                    props.Add(SpecPropertyValue.FromInt(cmc.Siid, cmc.Piid, ResolveCurtainMotorControl(binding, open: device.CurtainPosition > 0)));
                }
                break;

            case DeviceControlKind.CurtainPause:
                if (binding.CurtainMotorControl is { } pauseMc)
                {
                    props.Add(SpecPropertyValue.FromInt(pauseMc.Siid, pauseMc.Piid, ResolveCurtainPauseControl(binding)));
                }
                break;

            case DeviceControlKind.VacuumStart:
                action = binding.VacuumStartSweep ?? new SpecAction(2, 1);
                break;

            case DeviceControlKind.VacuumPause:
                action = binding.VacuumStopSweep ?? new SpecAction(2, 2);
                break;

            case DeviceControlKind.VacuumDock:
                action = binding.VacuumStartCharge ?? new SpecAction(3, 1);
                break;

            case DeviceControlKind.SpeakerPlayPause:
                action = device.IsPlaying
                    ? (binding.MediaPlay ?? new SpecAction(3, 1))
                    : (binding.MediaPause ?? new SpecAction(3, 2));
                break;

            case DeviceControlKind.Volume:
                if (binding.Volume is { } vol)
                {
                    var scaled = ScaleToRange(device.Volume, 0, 100, binding.VolumeRange);
                    props.Add(SpecPropertyValue.FromInt(vol.Siid, vol.Piid, scaled));
                }
                break;
        }

        return (props, action);
    }

    public static string InferRoomIconGlyph(string roomName)
    {
        if (roomName.Contains("客厅", StringComparison.OrdinalIgnoreCase) || roomName.Contains("living", StringComparison.OrdinalIgnoreCase))
            return "\uE80F";
        if (roomName.Contains("卧", StringComparison.OrdinalIgnoreCase) || roomName.Contains("bed", StringComparison.OrdinalIgnoreCase))
            return "\uE708";
        if (roomName.Contains("书房", StringComparison.OrdinalIgnoreCase) || roomName.Contains("办公", StringComparison.OrdinalIgnoreCase) || roomName.Contains("study", StringComparison.OrdinalIgnoreCase))
            return "\uE7F4";
        if (roomName.Contains("厨", StringComparison.OrdinalIgnoreCase) || roomName.Contains("餐", StringComparison.OrdinalIgnoreCase) || roomName.Contains("kitchen", StringComparison.OrdinalIgnoreCase))
            return "\uEC32";
        if (roomName.Contains("阳", StringComparison.OrdinalIgnoreCase) || roomName.Contains("balcony", StringComparison.OrdinalIgnoreCase))
            return "\uE706";
        if (roomName.Contains("卫", StringComparison.OrdinalIgnoreCase) || roomName.Contains("浴", StringComparison.OrdinalIgnoreCase))
            return "\uE774";
        return "\uE80F";
    }

    private static int ResolveCurtainMotorControl(DeviceSpecBinding binding, bool open)
    {
        string[] keys = open ? ["Open"] : ["Close"];
        foreach (var key in keys)
        {
            if (binding.CurtainMotorControlNameToValue.TryGetValue(key, out var mapped))
            {
                return mapped;
            }
        }

        // Canonical fallback: 0 = Open, 1 = Close (matches xiaomi-acn012 and modern MIoT curtain specs)
        return open ? 0 : 1;
    }

    private static int ResolveCurtainPauseControl(DeviceSpecBinding binding)
    {
        string[] keys = ["Pause", "Stop"];
        foreach (var key in keys)
        {
            if (binding.CurtainMotorControlNameToValue.TryGetValue(key, out var mapped))
            {
                return mapped;
            }
        }

        // Legacy specs often use 0=Pause, 1=Close, 2=Open; modern specs (xiaomi-acn012) use 0=Open, 1=Close, 2=Pause.
        if (binding.CurtainMotorControlNameToValue.TryGetValue("Open", out var openVal) && openVal == 2)
        {
            return 0;
        }

        return 2;
    }

    private static int MapAcModeToInt(AcMode mode, DeviceSpecBinding binding)
    {
        string[] keys = mode switch
        {
            AcMode.Cool => ["Cool", "Cooling"],
            AcMode.Heat => ["Heat", "Heating"],
            AcMode.Dry => ["Dry", "Dehumidify"],
            AcMode.Fan => ["Fan", "Ventilation"],
            AcMode.Auto => ["Auto"],
            _ => ["Cool"]
        };

        foreach (var k in keys)
        {
            if (binding.AcModeNameToValue.TryGetValue(k, out var val)) return val;
        }

        return mode switch
        {
            AcMode.Auto => 0,
            AcMode.Cool => 2,
            AcMode.Dry => 3,
            AcMode.Heat => 5,
            AcMode.Fan => 6,
            _ => 2
        };
    }

    private static AcMode MapIntToAcMode(int val, DeviceSpecBinding binding)
    {
        if (binding.AcModeValueToName.TryGetValue(val, out var name))
        {
            var lower = name.ToLowerInvariant();
            if (lower.Contains("cool")) return AcMode.Cool;
            if (lower.Contains("heat")) return AcMode.Heat;
            if (lower.Contains("dry") || lower.Contains("dehumid")) return AcMode.Dry;
            if (lower.Contains("fan") || lower.Contains("wind")) return AcMode.Fan;
            if (lower.Contains("auto")) return AcMode.Auto;
        }

        return val switch
        {
            0 => AcMode.Auto,
            2 => AcMode.Cool,
            3 => AcMode.Dry,
            5 => AcMode.Heat,
            6 => AcMode.Fan,
            _ => AcMode.Cool
        };
    }

    private static int MapFanSpeedToInt(FanSpeed speed, DeviceSpecBinding binding)
    {
        var key = speed switch
        {
            FanSpeed.Auto => "Auto",
            FanSpeed.Low => "Low",
            FanSpeed.Medium => "Medium",
            FanSpeed.High => "High",
            _ => "Auto"
        };
        if (binding.FanLevelNameToValue.TryGetValue(key, out var val)) return val;

        return speed switch
        {
            FanSpeed.Auto => 0,
            FanSpeed.Low => 1,
            FanSpeed.Medium => 2,
            FanSpeed.High => 3,
            _ => 0
        };
    }

    private static FanSpeed MapIntToFanSpeed(int val, DeviceSpecBinding binding)
    {
        if (binding.FanLevelValueToName.TryGetValue(val, out var name))
        {
            var lower = name.ToLowerInvariant();
            if (lower.Contains("auto")) return FanSpeed.Auto;
            if (lower.Contains("low")) return FanSpeed.Low;
            if (lower.Contains("med")) return FanSpeed.Medium;
            if (lower.Contains("high")) return FanSpeed.High;
        }

        return val switch
        {
            0 => FanSpeed.Auto,
            1 => FanSpeed.Low,
            2 => FanSpeed.Medium,
            >= 3 => FanSpeed.High,
            _ => FanSpeed.Auto
        };
    }

    private static int MapPurifierModeToInt(PurifierMode mode, DeviceSpecBinding binding)
    {
        string[] keys = mode switch
        {
            PurifierMode.Auto => ["Auto"],
            PurifierMode.Sleep => ["Sleep", "Silent"],
            PurifierMode.Strong => ["Favorite", "Strong", "Turbo", "High"],
            _ => ["Auto"]
        };

        foreach (var k in keys)
        {
            if (binding.PurifierModeNameToValue.TryGetValue(k, out var val)) return val;
        }

        return mode switch
        {
            PurifierMode.Auto => 0,
            PurifierMode.Sleep => 1,
            PurifierMode.Strong => 2,
            _ => 0
        };
    }

    private static PurifierMode MapIntToPurifierMode(int val, DeviceSpecBinding binding)
    {
        if (binding.PurifierModeValueToName.TryGetValue(val, out var name))
        {
            var lower = name.ToLowerInvariant();
            if (lower.Contains("sleep") || lower.Contains("silent")) return PurifierMode.Sleep;
            if (lower.Contains("fav") || lower.Contains("strong") || lower.Contains("high")) return PurifierMode.Strong;
            if (lower.Contains("auto")) return PurifierMode.Auto;
        }

        return val switch
        {
            1 => PurifierMode.Sleep,
            >= 2 => PurifierMode.Strong,
            _ => PurifierMode.Auto
        };
    }

    private static int ScaleFromRange(int value, SpecValueRange? range, int targetMin, int targetMax)
    {
        if (range is not { } r || r.Max <= r.Min)
        {
            return Math.Clamp(value, targetMin, targetMax);
        }

        if (Math.Abs(r.Min - targetMin) < 0.01 && Math.Abs(r.Max - targetMax) < 0.01)
        {
            return Math.Clamp(value, targetMin, targetMax);
        }

        var normalized = (value - r.Min) / (r.Max - r.Min);
        return Math.Clamp((int)Math.Round(targetMin + normalized * (targetMax - targetMin)), targetMin, targetMax);
    }

    private static int ScaleToRange(int value, int sourceMin, int sourceMax, SpecValueRange? range)
    {
        if (range is not { } r || r.Max <= r.Min)
        {
            return value;
        }

        var normalized = Math.Clamp((value - sourceMin) / (double)(sourceMax - sourceMin), 0.0, 1.0);
        return (int)Math.Round(r.Min + normalized * (r.Max - r.Min));
    }

    private static int ClampToRange(int value, SpecValueRange? range)
    {
        if (range is not { } r || r.Max <= r.Min) return value;
        return (int)Math.Round(Math.Clamp(value, r.Min, r.Max));
    }

    private static bool TryReadBool(JsonElement el, out bool result)
    {
        result = false;
        if (el.ValueKind == JsonValueKind.True) { result = true; return true; }
        if (el.ValueKind == JsonValueKind.False) { result = false; return true; }
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var n)) { result = n != 0; return true; }
        return false;
    }

    private static bool TryReadInt(JsonElement el, out int result)
    {
        result = 0;
        if (el.ValueKind == JsonValueKind.Number)
        {
            if (el.TryGetInt32(out result)) return true;
            if (el.TryGetDouble(out var d)) { result = (int)Math.Round(d); return true; }
        }
        return el.ValueKind == JsonValueKind.String && int.TryParse(el.GetString(), out result);
    }

    private static bool TryReadDouble(JsonElement el, out double result)
    {
        result = 0;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out result)) return true;
        return el.ValueKind == JsonValueKind.String && double.TryParse(el.GetString(), out result);
    }
}
