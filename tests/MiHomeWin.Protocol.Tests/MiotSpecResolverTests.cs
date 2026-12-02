using MiHomeWin.Protocol.Spec;
using Xunit;

namespace MiHomeWin.Protocol.Tests;

public sealed class MiotSpecResolverTests
{
    [Fact]
    public void ParseSpecJson_ExtractsLightPropertiesAndRanges()
    {
        const string specJson = """
        {
          "type": "urn:miot-spec-v2:device:light:0000A001:yeelink-ceil1:1",
          "services": [
            { "iid": 1, "type": "urn:miot-spec-v2:service:device-information:00007801:yeelink-ceil1:1", "properties": [] },
            {
              "iid": 2,
              "type": "urn:miot-spec-v2:service:light:00007802:yeelink-ceil1:1",
              "properties": [
                { "iid": 1, "type": "urn:miot-spec-v2:property:on:00000006:yeelink-ceil1:1" },
                { "iid": 2, "type": "urn:miot-spec-v2:property:brightness:0000000D:yeelink-ceil1:1", "value-range": [1, 100, 1] },
                { "iid": 3, "type": "urn:miot-spec-v2:property:color-temperature:0000000F:yeelink-ceil1:1", "value-range": [2700, 6500, 1] }
              ]
            }
          ]
        }
        """;

        var binding = MiotSpecResolver.ParseSpecJson("urn:miot-spec-v2:device:light:0000A001:yeelink-ceil1:1", specJson);

        Assert.True(binding.IsResolvedFromSpec);
        Assert.Equal("light", binding.DeviceServiceType);
        Assert.Equal(new SpecProperty(2, 1), binding.Power);
        Assert.Equal(new SpecProperty(2, 2), binding.Brightness);
        Assert.Equal(new SpecValueRange(1, 100, 1), binding.BrightnessRange);
        Assert.Equal(new SpecProperty(2, 3), binding.ColorTemperature);
        Assert.Equal(new SpecValueRange(2700, 6500, 1), binding.ColorTempRange);
    }

    [Fact]
    public void ParseSpecJson_ExtractsAcEnumsAndVacuumActions()
    {
        const string acJson = """
        {
          "services": [
            {
              "iid": 2,
              "type": "urn:miot-spec-v2:service:air-conditioner:0000780F:xiaomi-c1:1",
              "properties": [
                { "iid": 1, "type": "urn:miot-spec-v2:property:on:00000006:xiaomi-c1:1" },
                {
                  "iid": 2,
                  "type": "urn:miot-spec-v2:property:mode:00000008:xiaomi-c1:1",
                  "value-list": [
                    { "value": 2, "description": "Cool" },
                    { "value": 5, "description": "Heat" }
                  ]
                },
                { "iid": 4, "type": "urn:miot-spec-v2:property:target-temperature:00000021:xiaomi-c1:1", "value-range": [16, 31, 0.5] }
              ]
            },
            {
              "iid": 3,
              "type": "urn:miot-spec-v2:service:fan-control:00007809:xiaomi-c1:1",
              "properties": [
                {
                  "iid": 2,
                  "type": "urn:miot-spec-v2:property:fan-level:00000016:xiaomi-c1:1",
                  "value-list": [
                    { "value": 0, "description": "Auto" },
                    { "value": 3, "description": "High" }
                  ]
                }
              ]
            }
          ]
        }
        """;

        var ac = MiotSpecResolver.ParseSpecJson("urn:miot-spec-v2:device:air-conditioner:0000A004:xiaomi-c1:1", acJson);
        Assert.Equal(new SpecProperty(2, 1), ac.Power);
        Assert.Equal(new SpecProperty(2, 2), ac.AcMode);
        Assert.Equal(2, ac.AcModeNameToValue["Cool"]);
        Assert.Equal("Heat", ac.AcModeValueToName[5]);
        Assert.Equal(new SpecProperty(3, 2), ac.FanLevel);
        Assert.Equal(3, ac.FanLevelNameToValue["High"]);

        const string vacJson = """
        {
          "services": [
            {
              "iid": 2,
              "type": "urn:miot-spec-v2:service:vacuum:00007810:roborock-a15:1",
              "properties": [
                { "iid": 1, "type": "urn:miot-spec-v2:property:status:00000007:roborock-a15:1" }
              ],
              "actions": [
                { "iid": 1, "type": "urn:miot-spec-v2:action:start-sweep:00002804:roborock-a15:1" },
                { "iid": 2, "type": "urn:miot-spec-v2:action:stop-sweeping:00002805:roborock-a15:1" }
              ]
            },
            {
              "iid": 3,
              "type": "urn:miot-spec-v2:service:battery:00007805:roborock-a15:1",
              "properties": [
                { "iid": 1, "type": "urn:miot-spec-v2:property:battery-level:00000014:roborock-a15:1" }
              ],
              "actions": [
                { "iid": 1, "type": "urn:miot-spec-v2:action:start-charge:00002802:roborock-a15:1" }
              ]
            }
          ]
        }
        """;

        var vac = MiotSpecResolver.ParseSpecJson("urn:miot-spec-v2:device:vacuum:0000A006:roborock-a15:1", vacJson);
        Assert.Equal(new SpecProperty(2, 1), vac.VacuumStatus);
        Assert.Equal(new SpecAction(2, 1), vac.VacuumStartSweep);
        Assert.Equal(new SpecAction(2, 2), vac.VacuumStopSweep);
        Assert.Equal(new SpecAction(3, 1), vac.VacuumStartCharge);
        Assert.Equal(new SpecProperty(3, 1), vac.BatteryLevel);
    }

    [Fact]
    public void CreateDefaultBinding_SeparatesSpeakerAndTvSlotsCleanly()
    {
        var speaker = MiotSpecResolver.CreateDefaultBinding(null, "xiaomi.wifispeaker.l05b");
        Assert.Null(speaker.Power);
        Assert.Equal(new SpecProperty(2, 1), speaker.Volume);
        Assert.Equal(new SpecAction(3, 1), speaker.MediaPlay);

        var tv = MiotSpecResolver.CreateDefaultBinding(null, "xiaomi.tv.e55a");
        Assert.Equal(new SpecProperty(2, 1), tv.Power);
        Assert.Equal(new SpecProperty(3, 1), tv.Volume);
    }

    [Fact]
    public void ParseSpecJson_XiaomiCurtainAcn012_IgnoresIndicatorLightAndReadsOnlyCurrentPosition()
    {
        const string curtainJson = """
        {
          "type": "urn:miot-spec-v2:device:curtain:0000A00C:xiaomi-acn012:1:0000D031",
          "services": [
            {
              "iid": 2,
              "type": "urn:miot-spec-v2:service:curtain:00007816:xiaomi-acn012:1:0000D031",
              "properties": [
                {
                  "iid": 1,
                  "type": "urn:miot-spec-v2:property:motor-control:00000038:xiaomi-acn012:1:0000D031",
                  "access": ["write"],
                  "value-list": [
                    { "value": 0, "description": "Open" },
                    { "value": 1, "description": "Close" },
                    { "value": 2, "description": "Pause" }
                  ]
                },
                {
                  "iid": 3,
                  "type": "urn:miot-spec-v2:property:current-position:00000039:xiaomi-acn012:1:0000D031",
                  "access": ["read", "notify"],
                  "value-range": [0, 100, 1]
                },
                {
                  "iid": 4,
                  "type": "urn:miot-spec-v2:property:target-position:0000003A:xiaomi-acn012:1:0000D031",
                  "access": ["read", "write", "notify"],
                  "value-range": [0, 100, 1]
                }
              ]
            },
            {
              "iid": 5,
              "type": "urn:miot-spec-v2:service:indicator-light:00007803:xiaomi-acn012:1",
              "properties": [
                {
                  "iid": 1,
                  "type": "urn:miot-spec-v2:property:on:00000006:xiaomi-acn012:1",
                  "access": ["read", "write", "notify"]
                }
              ]
            }
          ]
        }
        """;

        var binding = MiotSpecResolver.ParseSpecJson(
            "urn:miot-spec-v2:device:curtain:0000A00C:xiaomi-acn012:1:0000D031",
            curtainJson);

        Assert.Null(binding.Power);
        Assert.Equal(new SpecProperty(2, 1), binding.CurtainMotorControl);
        Assert.Equal(0, binding.CurtainMotorControlNameToValue["Open"]);
        Assert.Equal(1, binding.CurtainMotorControlNameToValue["Close"]);
        Assert.Equal(new SpecProperty(2, 3), binding.CurtainCurrentPosition);
        Assert.Equal(new SpecProperty(2, 4), binding.CurtainTargetPosition);

        var readable = binding.GetReadableProperties().ToList();
        Assert.Single(readable);
        Assert.Equal(new SpecProperty(2, 3), readable[0]);
    }

    [Fact]
    public void ParseSpecJson_RouterAuxiliaryServices_DoNotPollutePrimaryPowerOrLighting()
    {
        const string routerJson = """
        {
          "type": "urn:miot-spec-v2:device:router:0000A036:xiaomi-rc06:1",
          "services": [
            {
              "iid": 3,
              "type": "urn:miot-spec-v2:service:wifi:000078B0:xiaomi-rc06:1",
              "properties": [
                { "iid": 3, "type": "urn:miot-spec-v2:property:on:00000006:xiaomi-rc06:1", "access": ["read", "write"] }
              ]
            },
            {
              "iid": 5,
              "type": "urn:miot-spec-v2:service:indicator-light:00007803:xiaomi-rc06:1",
              "properties": [
                { "iid": 1, "type": "urn:miot-spec-v2:property:on:00000006:xiaomi-rc06:1", "access": ["read", "write"] },
                { "iid": 3, "type": "urn:miot-spec-v2:property:brightness:0000000D:xiaomi-rc06:1", "access": ["read", "write"] }
              ]
            }
          ]
        }
        """;

        var binding = MiotSpecResolver.ParseSpecJson("urn:miot-spec-v2:device:router:0000A036:xiaomi-rc06:1", routerJson);
        Assert.Null(binding.Power);
        Assert.Null(binding.Brightness);
        Assert.Empty(binding.GetReadableProperties());
    }
}
