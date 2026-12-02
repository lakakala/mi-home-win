using System.Net;
using System.Text;
using MiHomeWin.Core.Models;
using MiHomeWin.Core.Services;
using MiHomeWin.Protocol;
using MiHomeWin.Protocol.Cloud;
using MiHomeWin.Protocol.Crypto;
using MiHomeWin.Protocol.Spec;
using Xunit;

namespace MiHomeWin.Core.Tests;

public sealed class MiHomeCloudDataServiceTests
{
    private const string TestSsecurity = "c3NlY3VyaXR5LXJlZmVyZW5jZS12YWx1ZS0wMTIzNDU2Nzg5YWJjZGVm";

    private sealed class EncryptedCloudMockHandler(Func<string, string, string> routeJsonResponder)
        : HttpMessageHandler
    {
        public List<(string Path, string DecryptedData)> CapturedCalls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content is not null
                ? await request.Content.ReadAsStringAsync(cancellationToken)
                : string.Empty;

            var form = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in body.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var idx = pair.IndexOf('=');
                if (idx > 0)
                {
                    form[Uri.UnescapeDataString(pair[..idx])] = Uri.UnescapeDataString(pair[(idx + 1)..]);
                }
            }

            var signedNonce = CloudSigner.ComputeSignedNonce(form["ssecurity"], form["_nonce"]);
            var decryptedData = form.TryGetValue("data", out var encData)
                ? Encoding.UTF8.GetString(CloudSigner.Rc4Decrypt(signedNonce, Convert.FromBase64String(encData)))
                : string.Empty;

            var path = CloudSigner.ExtractSignPath(request.RequestUri!.ToString());
            CapturedCalls.Add((path, decryptedData));

            var respJson = routeJsonResponder(path, decryptedData);
            var rc4 = new Rc4Cipher(Convert.FromBase64String(signedNonce));
            rc4.Drop(CloudSigner.Rc4DropBytes);
            var cipher = rc4.Transform(Encoding.UTF8.GetBytes(respJson));

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(Encoding.ASCII.GetBytes(Convert.ToBase64String(cipher)))
            };
        }
    }

    private sealed class OfflineFailHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    [Fact]
    public void XiaomiDeviceMapper_ClassifiesCommonXiaomiModelsAccurately()
    {
        Assert.Equal(DeviceType.CeilingLight, XiaomiDeviceMapper.ClassifyDevice(new CloudDeviceInfo { Model = "yeelink.light.ceiling1" }).Type);
        Assert.Equal(DeviceType.LightStrip, XiaomiDeviceMapper.ClassifyDevice(new CloudDeviceInfo { Model = "yeelink.light.strip6" }).Type);
        Assert.Equal(DeviceType.DeskLamp, XiaomiDeviceMapper.ClassifyDevice(new CloudDeviceInfo { Model = "yeelink.light.lamp4" }).Type);
        Assert.Equal(DeviceType.AirConditioner, XiaomiDeviceMapper.ClassifyDevice(new CloudDeviceInfo { Model = "xiaomi.aircondition.mc5" }).Type);
        Assert.Equal(DeviceType.AirPurifier, XiaomiDeviceMapper.ClassifyDevice(new CloudDeviceInfo { Model = "zhimi.airpurifier.mb3" }).Type);
        Assert.Equal(DeviceType.Humidifier, XiaomiDeviceMapper.ClassifyDevice(new CloudDeviceInfo { Model = "deerma.humidifier.jsq" }).Type);
        Assert.Equal(DeviceType.Curtain, XiaomiDeviceMapper.ClassifyDevice(new CloudDeviceInfo { Model = "dooya.curtain.m1" }).Type);
        Assert.Equal(DeviceType.RobotVacuum, XiaomiDeviceMapper.ClassifyDevice(new CloudDeviceInfo { Model = "roborock.vacuum.a15" }).Type);
        Assert.Equal(DeviceType.SmartLock, XiaomiDeviceMapper.ClassifyDevice(new CloudDeviceInfo { Model = "lumi.lock.mcn01" }).Type);
        Assert.Equal(DeviceType.TempHumiditySensor, XiaomiDeviceMapper.ClassifyDevice(new CloudDeviceInfo { Model = "miaomiaoce.sensor_ht.t2" }).Type);
        Assert.Equal(DeviceType.SmartSpeaker, XiaomiDeviceMapper.ClassifyDevice(new CloudDeviceInfo { Model = "xiaomi.wifispeaker.l05b" }).Type);
        Assert.Equal(DeviceType.SmartTv, XiaomiDeviceMapper.ClassifyDevice(new CloudDeviceInfo { Model = "xiaomi.tv.e55a" }).Type);
        Assert.Equal(DeviceType.SmartPlug, XiaomiDeviceMapper.ClassifyDevice(new CloudDeviceInfo { Model = "chuangmi.plug.m3" }).Type);
        Assert.True(XiaomiDeviceMapper.IsCameraDevice(new CloudDeviceInfo { Model = "chuangmi.camera.029a02" }));
    }

    [Fact]
    public async Task MiHomeCloudDataService_EndToEndLoadsHomeHydratesPropertiesAndSendsControl()
    {
        var cloudHandler = new EncryptedCloudMockHandler((path, data) => path switch
        {
            "/v2/homeroom/gethome" => """
            {
              "code": 0,
              "result": {
                "homelist": [
                  {
                    "id": "home_1",
                    "name": "北京之家",
                    "address": "朝阳区",
                    "dids": [],
                    "roomlist": [
                      { "id": "room_living", "name": "客厅", "dids": ["did_light", "did_ac"] }
                    ]
                  }
                ]
              }
            }
            """,
            "/v2/home/device_list_page" => """
            {
              "code": 0,
              "result": {
                "has_more": false,
                "list": [
                  { "did": "did_light", "model": "yeelink.light.ceiling1", "name": "客厅吸顶灯", "isOnline": true },
                  { "did": "did_ac", "model": "xiaomi.aircondition.mc5", "name": "客厅空调", "isOnline": true }
                ]
              }
            }
            """,
            "/miotspec/prop/get" => """
            {
              "code": 0,
              "result": [
                { "did": "did_light", "siid": 2, "piid": 1, "code": 0, "value": true },
                { "did": "did_light", "siid": 2, "piid": 2, "code": 0, "value": 72 },
                { "did": "did_light", "siid": 2, "piid": 3, "code": 0, "value": 4500 },
                { "did": "did_ac", "siid": 2, "piid": 1, "code": 0, "value": true },
                { "did": "did_ac", "siid": 2, "piid": 4, "code": 0, "value": 24.5 }
              ]
            }
            """,
            "/miotspec/prop/set" => """
            {
              "code": 0,
              "result": [
                { "did": "did_light", "siid": 2, "piid": 1, "code": 0 }
              ]
            }
            """,
            _ => """{"code":0,"result":{}}"""
        });

        using var resolver = new MiotSpecResolver(cacheDirectory: null, handler: new OfflineFailHandler());
        using var service = new MiHomeCloudDataService(
            clientFactory: creds => MiCloudClient.FromCredentials(creds, cloudHandler),
            specResolver: resolver);

        service.ConfigureCredentials(new MiCloudCredentials
        {
            UserId = "999000",
            Ssecurity = TestSsecurity,
            ServiceToken = "svc_test",
            Country = "cn"
        });

        var homes = await service.GetHomesAsync();
        Assert.Single(homes);
        Assert.Equal("北京之家", homes[0].Name);

        var dataset = await service.LoadHomeDatasetAsync("home_1");
        Assert.Single(dataset.Rooms);
        Assert.Equal("客厅", dataset.Rooms[0].Name);
        Assert.Equal(2, dataset.Devices.Count);

        var light = dataset.Devices.Single(d => d.ProtocolDid == "did_light");
        Assert.True(light.IsOn);
        Assert.Equal(72, light.Brightness);
        Assert.Equal(4500, light.ColorTemperature);

        var ac = dataset.Devices.Single(d => d.ProtocolDid == "did_ac");
        Assert.True(ac.IsOn);
        Assert.Equal(24.5, ac.TargetTemperature);

        // Send a power-off command and verify encrypted /miotspec/prop/set call
        light.IsOn = false;
        var sent = await service.SendDeviceCommandAsync(new DeviceControlRequest(light, DeviceControlKind.Power, false));
        Assert.True(sent);
        Assert.Contains(cloudHandler.CapturedCalls, c =>
            c.Path == "/miotspec/prop/set" && c.DecryptedData.Contains("\"value\":false"));
    }

    [Fact]
    public void ApplyPropertyResults_CurtainPrefersCurrentPositionOverStaleTargetPosition()
    {
        var binding = new DeviceSpecBinding
        {
            SpecTypeUrn = "urn:miot-spec-v2:device:curtain:0000A00C:xiaomi-acn012:1:0000D031",
            IsResolvedFromSpec = true,
            CurtainCurrentPosition = new SpecProperty(2, 3),
            CurtainTargetPosition = new SpecProperty(2, 4)
        };

        var curtain = XiaomiDeviceMapper.ToSmartDevice(
            new CloudDeviceInfo
            {
                Did = "did_curtain_open",
                Model = "xiaomi.curtain.acn012",
                Name = "卧室窗帘",
                IsOnline = true
            },
            "room_bed",
            "卧室",
            binding);

        using var doc = System.Text.Json.JsonDocument.Parse("""[100, 0]""");
        var results = new List<SpecPropertyResult>
        {
            new("did_curtain_open", 2, 3, 0, doc.RootElement[0].Clone()),
            new("did_curtain_open", 2, 4, 0, doc.RootElement[1].Clone())
        };

        XiaomiDeviceMapper.ApplyPropertyResults(curtain, results);

        Assert.True(curtain.IsOn);
        Assert.Equal(100, curtain.CurtainPosition);
        Assert.Equal("已全开", curtain.StatusSummary);
    }

    [Fact]
    public async Task RefreshDeviceStatesAsync_FallsBackPerDeviceWhenBatchChunkFails()
    {
        var batchFailedOnce = false;
        var cloudHandler = new EncryptedCloudMockHandler((path, data) =>
        {
            if (path == "/miotspec/prop/get")
            {
                if (!batchFailedOnce && data.Contains("did_bad") && data.Contains("did_good"))
                {
                    batchFailedOnce = true;
                    throw new HttpRequestException("Simulated timeout on multi-device chunk");
                }

                if (data.Contains("did_bad"))
                {
                    throw new HttpRequestException("Simulated single-device timeout");
                }

                return """
                {
                  "code": 0,
                  "result": [
                    { "did": "did_good", "siid": 2, "piid": 3, "code": 0, "value": 100 }
                  ]
                }
                """;
            }

            return """{"code":0,"result":{}}""";
        });

        using var resolver = new MiotSpecResolver(cacheDirectory: null, handler: new OfflineFailHandler());
        using var service = new MiHomeCloudDataService(
            clientFactory: creds => MiCloudClient.FromCredentials(creds, cloudHandler),
            specResolver: resolver);

        service.ConfigureCredentials(new MiCloudCredentials
        {
            UserId = "999000",
            Ssecurity = TestSsecurity,
            ServiceToken = "svc_test",
            Country = "cn"
        });

        var curtainBinding = new DeviceSpecBinding
        {
            IsResolvedFromSpec = true,
            CurtainCurrentPosition = new SpecProperty(2, 3),
            CurtainTargetPosition = new SpecProperty(2, 4)
        };

        var goodCurtain = XiaomiDeviceMapper.ToSmartDevice(
            new CloudDeviceInfo { Did = "did_good", Model = "xiaomi.curtain.acn012", Name = "卧室窗帘", IsOnline = true },
            "room_bed", "卧室", curtainBinding);
        var badCurtain = XiaomiDeviceMapper.ToSmartDevice(
            new CloudDeviceInfo { Did = "did_bad", Model = "xiaomi.curtain.acn012", Name = "卧室纱帘", IsOnline = true },
            "room_bed", "卧室", curtainBinding);

        await service.RefreshDeviceStatesAsync([goodCurtain, badCurtain]);

        Assert.True(batchFailedOnce);
        Assert.True(goodCurtain.IsOn);
        Assert.Equal(100, goodCurtain.CurtainPosition);
        Assert.False(badCurtain.IsOn);
        Assert.Equal(0, badCurtain.CurtainPosition);
    }

    [Fact]
    public void CurtainControls_ExcludePowerToggleSupportQuickOpenCloseAndBuildPauseCommand()
    {
        var acn012Binding = new DeviceSpecBinding
        {
            IsResolvedFromSpec = true,
            CurtainMotorControl = new SpecProperty(2, 1),
            CurtainCurrentPosition = new SpecProperty(2, 3),
            CurtainTargetPosition = new SpecProperty(2, 4)
        };
        acn012Binding.CurtainMotorControlNameToValue["Open"] = 0;
        acn012Binding.CurtainMotorControlNameToValue["Close"] = 1;
        acn012Binding.CurtainMotorControlNameToValue["Pause"] = 2;

        var curtain = XiaomiDeviceMapper.ToSmartDevice(
            new CloudDeviceInfo { Did = "did_curtain", Model = "xiaomi.curtain.acn012", Name = "卧室窗帘", IsOnline = true },
            "room_bed", "卧室", acn012Binding);

        Assert.False(curtain.HasPowerToggle);
        Assert.False(curtain.CanTogglePower);
        Assert.True(curtain.HasCurtainQuickToggle);
        Assert.True(curtain.SupportsCurtainPause);
        Assert.False(curtain.IsCurtainOpen);

        curtain.ToggleCurtainOpenClose();
        Assert.True(curtain.IsCurtainOpen);
        Assert.Equal(100, curtain.CurtainPosition);

        curtain.ToggleCurtainOpenClose();
        Assert.False(curtain.IsCurtainOpen);
        Assert.Equal(0, curtain.CurtainPosition);

        var (pauseProps, pauseAction) = XiaomiDeviceMapper.BuildCloudCommand(
            new DeviceControlRequest(curtain, DeviceControlKind.CurtainPause));
        Assert.Null(pauseAction);
        Assert.Single(pauseProps);
        Assert.Equal(2, pauseProps[0].Siid);
        Assert.Equal(1, pauseProps[0].Piid);
        Assert.Equal(2, pauseProps[0].Value!.GetValue<int>());
    }
}
