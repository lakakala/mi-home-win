using System.Text.Json;
using System.Text.Json.Nodes;

namespace MiHomeWin.Protocol;

/// <summary>
/// A (service, property) identifier pair in the MIoT-Spec v2 model.
/// </summary>
public readonly record struct SpecProperty(ushort Siid, ushort Piid);

/// <summary>
/// A (service, action) identifier pair in the MIoT-Spec v2 model.
/// </summary>
public readonly record struct SpecAction(ushort Siid, ushort Aiid);

/// <summary>
/// A property value assignment for /miotspec/prop/set.
/// </summary>
public sealed record SpecPropertyValue(ushort Siid, ushort Piid, JsonNode? Value)
{
    public static SpecPropertyValue FromBool(ushort siid, ushort piid, bool value)
        => new(siid, piid, JsonValue.Create(value));

    public static SpecPropertyValue FromInt(ushort siid, ushort piid, int value)
        => new(siid, piid, JsonValue.Create(value));

    public static SpecPropertyValue FromDouble(ushort siid, ushort piid, double value)
        => new(siid, piid, JsonValue.Create(value));

    public static SpecPropertyValue FromString(ushort siid, ushort piid, string value)
        => new(siid, piid, JsonValue.Create(value));
}

/// <summary>
/// A batch property read target across one or more devices.
/// </summary>
public sealed record SpecPropertyReadItem(string Did, ushort Siid, ushort Piid);

/// <summary>
/// A batch property write target across one or more devices.
/// </summary>
public sealed record SpecPropertyWriteItem(string Did, ushort Siid, ushort Piid, JsonNode? Value);

/// <summary>
/// Parsed single property result from /miotspec/prop/get or /miotspec/prop/set.
/// </summary>
public sealed record SpecPropertyResult(
    string Did,
    ushort Siid,
    ushort Piid,
    int Code,
    JsonElement? Value)
{
    public bool IsSuccess => Code == 0;
}
