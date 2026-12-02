namespace MiHomeWin.Protocol.Spec;

/// <summary>
/// Numeric bounds for a MIoT-Spec property.
/// </summary>
public readonly record struct SpecValueRange(double Min, double Max, double Step);

/// <summary>
/// Resolved MIoT-Spec v2 property and action bindings for a concrete device model.
/// </summary>
public sealed class DeviceSpecBinding
{
    public string SpecTypeUrn { get; init; } = string.Empty;
    public string DeviceServiceType { get; init; } = string.Empty;
    public bool IsResolvedFromSpec { get; init; }

    // Power & Lighting
    public SpecProperty? Power { get; set; }
    public SpecProperty? Brightness { get; set; }
    public SpecValueRange? BrightnessRange { get; set; }
    public SpecProperty? ColorTemperature { get; set; }
    public SpecValueRange? ColorTempRange { get; set; }

    // Climate & Environment
    public SpecProperty? TargetTemperature { get; set; }
    public SpecValueRange? TargetTempRange { get; set; }
    public SpecProperty? CurrentTemperature { get; set; }
    public SpecProperty? RelativeHumidity { get; set; }
    public SpecProperty? TargetHumidity { get; set; }
    public SpecProperty? Pm25Density { get; set; }
    public SpecProperty? AcMode { get; set; }
    public Dictionary<string, int> AcModeNameToValue { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<int, string> AcModeValueToName { get; } = new();
    public SpecProperty? FanLevel { get; set; }
    public Dictionary<string, int> FanLevelNameToValue { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<int, string> FanLevelValueToName { get; } = new();
    public SpecProperty? PurifierMode { get; set; }
    public Dictionary<string, int> PurifierModeNameToValue { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<int, string> PurifierModeValueToName { get; } = new();

    // Curtain
    public SpecProperty? CurtainCurrentPosition { get; set; }
    public SpecProperty? CurtainTargetPosition { get; set; }
    public SpecProperty? CurtainMotorControl { get; set; }
    public Dictionary<string, int> CurtainMotorControlNameToValue { get; } = new(StringComparer.OrdinalIgnoreCase);

    // Robot Vacuum
    public SpecProperty? VacuumStatus { get; set; }
    public SpecAction? VacuumStartSweep { get; set; }
    public SpecAction? VacuumStopSweep { get; set; }
    public SpecAction? VacuumStartCharge { get; set; }

    // Speaker / TV
    public SpecProperty? Volume { get; set; }
    public SpecValueRange? VolumeRange { get; set; }
    public SpecProperty? Mute { get; set; }
    public SpecProperty? PlayingState { get; set; }
    public SpecAction? MediaPlay { get; set; }
    public SpecAction? MediaPause { get; set; }

    // Power / Battery / Lock
    public SpecProperty? BatteryLevel { get; set; }
    public SpecProperty? PowerWatts { get; set; }

    /// <summary>
    /// Tracks properties explicitly marked non-readable (write-only) in the MIoT-Spec JSON.
    /// </summary>
    public HashSet<SpecProperty> NonReadableProperties { get; } = [];

    /// <summary>
    /// Collects all readable properties needed to hydrate the UI state in one batch call.
    /// Prefers <see cref="CurtainCurrentPosition"/> over <see cref="CurtainTargetPosition"/>
    /// so stale target positions (often 0 after manual pull or motor-control) never overwrite
    /// the real physical curtain position.
    /// </summary>
    public IEnumerable<SpecProperty> GetReadableProperties()
    {
        var seen = new HashSet<SpecProperty>();
        var curtainPos = CurtainCurrentPosition is { } cp && !NonReadableProperties.Contains(cp)
            ? CurtainCurrentPosition
            : CurtainTargetPosition;

        SpecProperty?[] candidates =
        [
            Power, Brightness, ColorTemperature,
            TargetTemperature, CurrentTemperature, RelativeHumidity, Pm25Density,
            AcMode, FanLevel, PurifierMode,
            curtainPos,
            VacuumStatus, Volume, Mute, PlayingState, BatteryLevel, PowerWatts
        ];

        foreach (var candidate in candidates)
        {
            if (candidate.HasValue &&
                !NonReadableProperties.Contains(candidate.Value) &&
                seen.Add(candidate.Value))
            {
                yield return candidate.Value;
            }
        }
    }
}
