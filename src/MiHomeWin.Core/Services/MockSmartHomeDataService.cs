using MiHomeWin.Core.Models;

namespace MiHomeWin.Core.Services;

public sealed class MockSmartHomeDataService : ISmartHomeDataService
{
    private readonly List<SmartHome> _homes =
    [
        new SmartHome
        {
            Id = "home_main",
            Name = "我的家",
            AddressHint = "北京 · 朝阳区 · 17 台智能设备",
            MemberCount = 3
        },
        new SmartHome
        {
            Id = "home_studio",
            Name = "工作室",
            AddressHint = "海淀 · 创意园区 · 8 台智能设备",
            MemberCount = 5
        }
    ];

    public IReadOnlyList<SmartHome> GetHomes() => _homes;

    public HomeDataset LoadHomeDataset(string homeId)
    {
        return homeId == "home_studio" ? BuildStudioDataset() : BuildMainHomeDataset();
    }

    public int ApplyActions(IEnumerable<SceneAction> actions, IEnumerable<SmartDevice> devices)
    {
        var deviceList = devices.ToList();
        var affectedIds = new HashSet<string>();

        foreach (var action in actions)
        {
            IEnumerable<SmartDevice> targets = deviceList.Where(d => d.IsOnline);

            if (!string.IsNullOrEmpty(action.TargetDeviceId))
            {
                targets = targets.Where(d => d.Id == action.TargetDeviceId);
            }
            else
            {
                if (action.TargetCategory.HasValue && action.TargetCategory.Value != DeviceCategory.All)
                {
                    targets = targets.Where(d => d.Category == action.TargetCategory.Value);
                }
                if (!string.IsNullOrEmpty(action.TargetRoomId))
                {
                    targets = targets.Where(d => d.RoomId == action.TargetRoomId);
                }
            }

            foreach (var device in targets)
            {
                if (action.SetPower.HasValue && device.HasPowerToggle)
                {
                    device.IsOn = action.SetPower.Value;
                }
                if (action.SetBrightness.HasValue && device.IsLight)
                {
                    device.Brightness = action.SetBrightness.Value;
                }
                if (action.SetColorTemp.HasValue && device.IsLight)
                {
                    device.ColorTemperature = action.SetColorTemp.Value;
                }
                if (action.SetTargetTemp.HasValue && device.Type == DeviceType.AirConditioner)
                {
                    device.TargetTemperature = action.SetTargetTemp.Value;
                }
                if (action.SetAcMode.HasValue && device.Type == DeviceType.AirConditioner)
                {
                    device.AcMode = action.SetAcMode.Value;
                }
                if (action.SetPurifierMode.HasValue && device.Type == DeviceType.AirPurifier)
                {
                    device.PurifierMode = action.SetPurifierMode.Value;
                }
                if (action.SetCurtainPosition.HasValue && device.Type == DeviceType.Curtain)
                {
                    device.SetCurtainPositionAndSync(action.SetCurtainPosition.Value);
                }
                if (action.SetVacuumStatus.HasValue && device.Type == DeviceType.RobotVacuum)
                {
                    device.VacuumStatus = action.SetVacuumStatus.Value;
                    device.IsOn = action.SetVacuumStatus.Value == VacuumStatus.Cleaning;
                }
                if (action.SetSpeakerPlaying.HasValue && device.Type == DeviceType.SmartSpeaker)
                {
                    device.IsPlaying = action.SetSpeakerPlaying.Value;
                    if (action.SetSpeakerPlaying.Value) device.IsOn = true;
                }
                if (action.SetVolume.HasValue && device.Type is DeviceType.SmartSpeaker or DeviceType.SmartTv)
                {
                    device.Volume = action.SetVolume.Value;
                }

                affectedIds.Add(device.Id);
            }
        }

        return affectedIds.Count;
    }

    private HomeDataset BuildMainHomeDataset()
    {
        var rooms = new List<Room>
        {
            new() { Id = "living", Name = "客厅", IconGlyph = "\uE80F" },
            new() { Id = "bedroom", Name = "主卧", IconGlyph = "\uE708" },
            new() { Id = "study", Name = "书房", IconGlyph = "\uE7F4" },
            new() { Id = "kitchen", Name = "厨房", IconGlyph = "\uEC32" },
            new() { Id = "balcony", Name = "阳台", IconGlyph = "\uE706" }
        };

        var devices = new List<SmartDevice>
        {
            // 客厅 (6)
            new()
            {
                Id = "dev_living_ac", Name = "客厅新风空调", RoomId = "living", RoomName = "客厅",
                ModelSubtitle = "米家新风立式空调 3匹", Type = DeviceType.AirConditioner, Category = DeviceCategory.Climate,
                IsOnline = true, IsOn = true, IsFavorite = true, IsFeaturedLargeCard = true,
                TargetTemperature = 24.5, CurrentTemperature = 24.8, Humidity = 49, AcMode = AcMode.Cool, FanSpeed = FanSpeed.Auto
            },
            new()
            {
                Id = "dev_living_light", Name = "客厅吸顶灯", RoomId = "living", RoomName = "客厅",
                ModelSubtitle = "米家吸顶灯 Pro 客厅版", Type = DeviceType.CeilingLight, Category = DeviceCategory.Lighting,
                IsOnline = true, IsOn = true, IsFavorite = true, Brightness = 78, ColorTemperature = 4200, LightPreset = "日常"
            },
            new()
            {
                Id = "dev_living_curtain", Name = "客厅主窗帘", RoomId = "living", RoomName = "客厅",
                ModelSubtitle = "米家智能窗帘 1S", Type = DeviceType.Curtain, Category = DeviceCategory.Curtain,
                IsOnline = true, IsOn = true, IsFavorite = true, CurtainPosition = 85
            },
            new()
            {
                Id = "dev_living_purifier", Name = "米家空气净化器 4 Pro", RoomId = "living", RoomName = "客厅",
                ModelSubtitle = "滤芯剩余 76%", Type = DeviceType.AirPurifier, Category = DeviceCategory.Climate,
                IsOnline = true, IsOn = true, IsFavorite = true, Pm25 = 12, Humidity = 50, PurifierMode = PurifierMode.Auto
            },
            new()
            {
                Id = "dev_living_tv", Name = "小米电视 S Pro 75", RoomId = "living", RoomName = "客厅",
                ModelSubtitle = "Mini LED · 客厅影音", Type = DeviceType.SmartTv, Category = DeviceCategory.Entertainment,
                IsOnline = true, IsOn = false, IsFavorite = true, Volume = 35
            },
            new()
            {
                Id = "dev_living_speaker", Name = "Xiaomi Sound Pro", RoomId = "living", RoomName = "客厅",
                ModelSubtitle = "小爱智能音箱", Type = DeviceType.SmartSpeaker, Category = DeviceCategory.Entertainment,
                IsOnline = true, IsOn = true, IsFavorite = true, IsFeaturedLargeCard = true,
                Volume = 46, IsPlaying = true, CurrentTrack = "午后爵士钢琴 · 空间音频"
            },

            // 主卧 (4)
            new()
            {
                Id = "dev_bed_ac", Name = "主卧柔风空调", RoomId = "bedroom", RoomName = "主卧",
                ModelSubtitle = "米家巨省电 1.5匹", Type = DeviceType.AirConditioner, Category = DeviceCategory.Climate,
                IsOnline = true, IsOn = false, IsFavorite = false,
                TargetTemperature = 26.0, CurrentTemperature = 24.2, Humidity = 52, AcMode = AcMode.Cool, FanSpeed = FanSpeed.Low
            },
            new()
            {
                Id = "dev_bed_light", Name = "主卧吸顶灯", RoomId = "bedroom", RoomName = "主卧",
                ModelSubtitle = "米家智能吸顶灯", Type = DeviceType.CeilingLight, Category = DeviceCategory.Lighting,
                IsOnline = true, IsOn = false, IsFavorite = true, Brightness = 45, ColorTemperature = 3200, LightPreset = "温馨"
            },
            new()
            {
                Id = "dev_bed_curtain", Name = "主卧遮光帘", RoomId = "bedroom", RoomName = "主卧",
                ModelSubtitle = "米家智能窗帘锂电池版", Type = DeviceType.Curtain, Category = DeviceCategory.Curtain,
                IsOnline = true, IsOn = true, IsFavorite = false, CurtainPosition = 60
            },
            new()
            {
                Id = "dev_bed_humidifier", Name = "主卧无雾加湿器", RoomId = "bedroom", RoomName = "主卧",
                ModelSubtitle = "米家纯净式智能加湿器 2", Type = DeviceType.Humidifier, Category = DeviceCategory.Climate,
                IsOnline = true, IsOn = true, IsFavorite = false, Humidity = 54
            },

            // 书房 (3)
            new()
            {
                Id = "dev_study_lamp", Name = "书房屏幕挂灯 / 台灯", RoomId = "study", RoomName = "书房",
                ModelSubtitle = "米家台灯 Pro 读写版", Type = DeviceType.DeskLamp, Category = DeviceCategory.Lighting,
                IsOnline = true, IsOn = true, IsFavorite = true, Brightness = 88, ColorTemperature = 4800, LightPreset = "阅读"
            },
            new()
            {
                Id = "dev_study_strip", Name = "书桌氛围灯带", RoomId = "study", RoomName = "书房",
                ModelSubtitle = "米家追光氛围灯带", Type = DeviceType.LightStrip, Category = DeviceCategory.Lighting,
                IsOnline = true, IsOn = true, IsFavorite = false, Brightness = 65, ColorTemperature = 3400, LightPreset = "温馨"
            },
            new()
            {
                Id = "dev_study_plug", Name = "工作站智能插座", RoomId = "study", RoomName = "书房",
                ModelSubtitle = "米家智能插座 3 电量统计", Type = DeviceType.SmartPlug, Category = DeviceCategory.Appliance,
                IsOnline = true, IsOn = true, IsFavorite = false, PowerWatts = 142.6
            },

            // 厨房 / 玄关 / 阳台 (3)
            new()
            {
                Id = "dev_entry_lock", Name = "入户智能门锁", RoomId = "living", RoomName = "客厅",
                ModelSubtitle = "小米智能门锁 2 Pro 人脸版", Type = DeviceType.SmartLock, Category = DeviceCategory.Security,
                IsOnline = true, IsOn = true, IsFavorite = true, BatteryPercent = 84, LockStateText = "已反锁 · 门已关", LastEventTime = "09:12 指纹开锁"
            },
            new()
            {
                Id = "dev_kitchen_sensor", Name = "厨房温湿度计", RoomId = "kitchen", RoomName = "厨房",
                ModelSubtitle = "小米电子温湿度计 Pro", Type = DeviceType.TempHumiditySensor, Category = DeviceCategory.Climate,
                IsOnline = true, IsOn = true, IsFavorite = false, CurrentTemperature = 25.1, Humidity = 56, BatteryPercent = 91
            },
            new()
            {
                Id = "dev_balcony_vacuum", Name = "全能扫拖机器人 M30", RoomId = "balcony", RoomName = "阳台",
                ModelSubtitle = "基站自清洁已就绪", Type = DeviceType.RobotVacuum, Category = DeviceCategory.Appliance,
                IsOnline = true, IsOn = false, IsFavorite = true, VacuumStatus = VacuumStatus.Docked, BatteryPercent = 96, CleanedAreaSqm = 64.2
            },
            new()
            {
                Id = "dev_balcony_sensor", Name = "阳台花草监测仪", RoomId = "balcony", RoomName = "阳台",
                ModelSubtitle = "蓝牙 Mesh 信号中断", Type = DeviceType.TempHumiditySensor, Category = DeviceCategory.Climate,
                IsOnline = false, IsOn = false, IsFavorite = false, CurrentTemperature = 22.0, Humidity = 44, BatteryPercent = 12
            }
        };

        var scenes = new List<SmartScene>
        {
            new()
            {
                Id = "scene_home", Name = "回家模式", Subtitle = "开灯 · 制冷25℃ · 开窗帘",
                IconGlyph = "\uE80F", AccentHex = "#28C4A0",
                Actions =
                [
                    new() { TargetDeviceId = "dev_living_light", DisplayTitle = "客厅吸顶灯", DisplayDetail = "开启 · 亮度 80% · 4200K", SetPower = true, SetBrightness = 80, SetColorTemp = 4200 },
                    new() { TargetDeviceId = "dev_living_ac", DisplayTitle = "客厅新风空调", DisplayDetail = "开启制冷 · 25.0℃", SetPower = true, SetAcMode = AcMode.Cool, SetTargetTemp = 25.0 },
                    new() { TargetDeviceId = "dev_living_curtain", DisplayTitle = "客厅主窗帘", DisplayDetail = "开启至 85%", SetCurtainPosition = 85 },
                    new() { TargetDeviceId = "dev_living_purifier", DisplayTitle = "米家空气净化器 4 Pro", DisplayDetail = "开启 · 自动模式", SetPower = true, SetPurifierMode = PurifierMode.Auto }
                ]
            },
            new()
            {
                Id = "scene_away", Name = "离家模式", Subtitle = "关灯 · 关空调 · 扫地清扫",
                IconGlyph = "\uE72E", AccentHex = "#3B82F6",
                Actions =
                [
                    new() { TargetCategory = DeviceCategory.Lighting, DisplayTitle = "全屋照明设备", DisplayDetail = "全部关闭", SetPower = false },
                    new() { TargetDeviceId = "dev_living_ac", DisplayTitle = "客厅新风空调", DisplayDetail = "关闭", SetPower = false },
                    new() { TargetDeviceId = "dev_bed_ac", DisplayTitle = "主卧柔风空调", DisplayDetail = "关闭", SetPower = false },
                    new() { TargetDeviceId = "dev_living_tv", DisplayTitle = "小米电视 S Pro 75", DisplayDetail = "待机关闭", SetPower = false },
                    new() { TargetDeviceId = "dev_living_speaker", DisplayTitle = "Xiaomi Sound Pro", DisplayDetail = "停止播放", SetPower = false, SetSpeakerPlaying = false },
                    new() { TargetDeviceId = "dev_living_curtain", DisplayTitle = "客厅主窗帘", DisplayDetail = "关闭窗帘 (0%)", SetCurtainPosition = 0 },
                    new() { TargetDeviceId = "dev_balcony_vacuum", DisplayTitle = "全能扫拖机器人 M30", DisplayDetail = "开始全屋清扫", SetVacuumStatus = VacuumStatus.Cleaning }
                ]
            },
            new()
            {
                Id = "scene_movie", Name = "观影模式", Subtitle = "柔光15% · 关窗帘 · 开电视",
                IconGlyph = "\uE714", AccentHex = "#6366F1",
                Actions =
                [
                    new() { TargetDeviceId = "dev_living_light", DisplayTitle = "客厅吸顶灯", DisplayDetail = "柔暖光 15% · 2800K", SetPower = true, SetBrightness = 15, SetColorTemp = 2800 },
                    new() { TargetDeviceId = "dev_living_curtain", DisplayTitle = "客厅主窗帘", DisplayDetail = "完全关闭 (0%)", SetCurtainPosition = 0 },
                    new() { TargetDeviceId = "dev_living_tv", DisplayTitle = "小米电视 S Pro 75", DisplayDetail = "开启 · 音量 48%", SetPower = true, SetVolume = 48 },
                    new() { TargetDeviceId = "dev_living_speaker", DisplayTitle = "Xiaomi Sound Pro", DisplayDetail = "开启影院伴音 · 音量 55%", SetPower = true, SetSpeakerPlaying = true, SetVolume = 55 }
                ]
            },
            new()
            {
                Id = "scene_sleep", Name = "睡眠模式", Subtitle = "全屋关灯 · 主卧26℃ · 静音",
                IconGlyph = "\uE708", AccentHex = "#8B5CF6",
                Actions =
                [
                    new() { TargetCategory = DeviceCategory.Lighting, DisplayTitle = "全屋照明设备", DisplayDetail = "全部关闭", SetPower = false },
                    new() { TargetDeviceId = "dev_bed_curtain", DisplayTitle = "主卧遮光帘", DisplayDetail = "完全关闭 (0%)", SetCurtainPosition = 0 },
                    new() { TargetDeviceId = "dev_bed_ac", DisplayTitle = "主卧柔风空调", DisplayDetail = "开启 · 26.0℃ 舒适睡眠", SetPower = true, SetAcMode = AcMode.Cool, SetTargetTemp = 26.0 },
                    new() { TargetDeviceId = "dev_living_purifier", DisplayTitle = "米家空气净化器 4 Pro", DisplayDetail = "切换至睡眠静音模式", SetPower = true, SetPurifierMode = PurifierMode.Sleep },
                    new() { TargetDeviceId = "dev_living_speaker", DisplayTitle = "Xiaomi Sound Pro", DisplayDetail = "暂停播放", SetPower = false, SetSpeakerPlaying = false }
                ]
            },
            new()
            {
                Id = "scene_lights_off", Name = "全屋关灯", Subtitle = "一键关闭所有房间灯光",
                IconGlyph = "\uEA80", AccentHex = "#F59E0B",
                Actions =
                [
                    new() { TargetCategory = DeviceCategory.Lighting, DisplayTitle = "所有灯光设备", DisplayDetail = "全部关闭", SetPower = false }
                ]
            },
            new()
            {
                Id = "scene_fresh_air", Name = "新风换气", Subtitle = "强力净化 · 开启全部窗帘",
                IconGlyph = "\uE9CA", AccentHex = "#0EA5E9",
                Actions =
                [
                    new() { TargetDeviceId = "dev_living_purifier", DisplayTitle = "米家空气净化器 4 Pro", DisplayDetail = "开启 · 强力净化", SetPower = true, SetPurifierMode = PurifierMode.Strong },
                    new() { TargetDeviceId = "dev_living_curtain", DisplayTitle = "客厅主窗帘", DisplayDetail = "全部开启 (100%)", SetCurtainPosition = 100 },
                    new() { TargetDeviceId = "dev_bed_curtain", DisplayTitle = "主卧遮光帘", DisplayDetail = "全部开启 (100%)", SetCurtainPosition = 100 }
                ]
            }
        };

        var automations = new List<AutomationRule>
        {
            new()
            {
                Id = "auto_evening_welcome",
                Name = "夜间归家自动迎宾",
                Summary = "入户门锁开锁且光照较暗时，开启客厅灯与空调",
                IconGlyph = "\uE708", AccentHex = "#28C4A0",
                IsEnabled = true,
                ScheduleWindow = "每天 18:30 - 23:59",
                LastTriggeredText = "昨天 19:24 已触发",
                Triggers = ["入户智能门锁 · 室外开锁", "客厅光线传感器 · 光照度低于 30 lux"],
                Actions =
                [
                    new() { TargetDeviceId = "dev_living_light", DisplayTitle = "客厅吸顶灯", DisplayDetail = "渐亮至 70% · 3800K", SetPower = true, SetBrightness = 70, SetColorTemp = 3800 },
                    new() { TargetDeviceId = "dev_living_ac", DisplayTitle = "客厅新风空调", DisplayDetail = "开启制冷 24.5℃", SetPower = true, SetAcMode = AcMode.Cool, SetTargetTemp = 24.5 }
                ]
            },
            new()
            {
                Id = "auto_air_quality",
                Name = "室内空气质量超标自动净化",
                Summary = "当室内 PM2.5 高于 55 时自动切换强力净化",
                IconGlyph = "\uE9CA", AccentHex = "#3B82F6",
                IsEnabled = true,
                ScheduleWindow = "全天 00:00 - 23:59",
                LastTriggeredText = "今天 09:40 已触发",
                Triggers = ["米家空气净化器 4 Pro · PM2.5 > 55 μg/m³"],
                Actions =
                [
                    new() { TargetDeviceId = "dev_living_purifier", DisplayTitle = "米家空气净化器 4 Pro", DisplayDetail = "开启强力净化模式", SetPower = true, SetPurifierMode = PurifierMode.Strong }
                ]
            },
            new()
            {
                Id = "auto_morning_curtain",
                Name = "工作日清晨自然唤醒",
                Summary = "工作日 07:30 缓缓拉开主卧遮光帘并播报天气",
                IconGlyph = "\uE706", AccentHex = "#F59E0B",
                IsEnabled = true,
                ScheduleWindow = "周一至周五 07:30",
                LastTriggeredText = "今天 07:30 已触发",
                Triggers = ["定时触发 · 07:30 (法定工作日)"],
                Actions =
                [
                    new() { TargetDeviceId = "dev_bed_curtain", DisplayTitle = "主卧遮光帘", DisplayDetail = "开启至 75%", SetCurtainPosition = 75 },
                    new() { TargetDeviceId = "dev_living_speaker", DisplayTitle = "Xiaomi Sound Pro", DisplayDetail = "轻柔播放晨间音乐 · 音量 30%", SetPower = true, SetSpeakerPlaying = true, SetVolume = 30 }
                ]
            },
            new()
            {
                Id = "auto_study_focus",
                Name = "书房专注护眼模式",
                Summary = "检测到工作站用电超过 80W 时自动调整台灯至阅读光",
                IconGlyph = "\uE7F4", AccentHex = "#6366F1",
                IsEnabled = true,
                ScheduleWindow = "每天 09:00 - 22:00",
                LastTriggeredText = "今天 10:12 已触发",
                Triggers = ["工作站智能插座 · 实时功率 > 80W"],
                Actions =
                [
                    new() { TargetDeviceId = "dev_study_lamp", DisplayTitle = "书房屏幕挂灯 / 台灯", DisplayDetail = "开启 · 90% · 4800K 读写光", SetPower = true, SetBrightness = 90, SetColorTemp = 4800 },
                    new() { TargetDeviceId = "dev_study_strip", DisplayTitle = "书桌氛围灯带", DisplayDetail = "开启 · 55% 柔和背光", SetPower = true, SetBrightness = 55 }
                ]
            },
            new()
            {
                Id = "auto_noon_clean",
                Name = "午间无人定时全屋扫拖",
                Summary = "周二、四、六 14:00 无人时自动启动扫拖机器人",
                IconGlyph = "\uE9D9", AccentHex = "#10B981",
                IsEnabled = false,
                ScheduleWindow = "周二/四/六 14:00",
                LastTriggeredText = "本周四 14:00 已触发",
                Triggers = ["定时触发 · 14:00", "客厅人体存在传感器 · 连续 30 分钟无人"],
                Actions =
                [
                    new() { TargetDeviceId = "dev_balcony_vacuum", DisplayTitle = "全能扫拖机器人 M30", DisplayDetail = "开始标准扫拖清扫", SetVacuumStatus = VacuumStatus.Cleaning }
                ]
            }
        };

        var cameras = new List<CameraFeed>
        {
            new()
            {
                Id = "cam_living", Name = "客厅全景", RoomName = "客厅",
                ModelName = "小米智能摄像机 3 Pro 云台版", ResolutionBadge = "3K HDR",
                SceneThemeKey = "LivingRoom", IsOnline = true, IsMuted = true, IsRecording = true, BitrateKbps = 318,
                RecentEvents =
                [
                    new() { Time = "11:42", Tag = "画面变动", Description = "客厅区域检测到轻微光线变化" },
                    new() { Time = "09:15", Tag = "有人移动", Description = "成员经过客厅沙发区域" },
                    new() { Time = "08:02", Tag = "宠物动态", Description = "识别到室内活动目标" }
                ]
            },
            new()
            {
                Id = "cam_entry", Name = "玄关大门", RoomName = "客厅",
                ModelName = "小米室外摄像机 CW500 双摄版", ResolutionBadge = "2.5K 全彩",
                SceneThemeKey = "Entryway", IsOnline = true, IsMuted = true, IsRecording = true, BitrateKbps = 274,
                RecentEvents =
                [
                    new() { Time = "11:18", Tag = "门前经过", Description = "楼道有访客经过，未停留" },
                    new() { Time = "09:12", Tag = "归家识别", Description = "入户门锁指纹验证开锁" }
                ]
            },
            new()
            {
                Id = "cam_balcony", Name = "阳台全景", RoomName = "阳台",
                ModelName = "小米智能摄像机 2K 云台版", ResolutionBadge = "2K 超清",
                SceneThemeKey = "Balcony", IsOnline = true, IsMuted = true, IsRecording = true, BitrateKbps = 212,
                RecentEvents =
                [
                    new() { Time = "10:30", Tag = "扫地机状态", Description = "基站完成自动烘干维护" }
                ]
            },
            new()
            {
                Id = "cam_study", Name = "书房宠物视角", RoomName = "书房",
                ModelName = "小米智能摄像机 3", ResolutionBadge = "2.5K HDR",
                SceneThemeKey = "Study", IsOnline = true, IsMuted = true, IsRecording = false, BitrateKbps = 196,
                RecentEvents =
                [
                    new() { Time = "10:12", Tag = "画面变动", Description = "书房台灯自动开启" },
                    new() { Time = "08:45", Tag = "安静监测", Description = "书房环境保持安静" }
                ]
            }
        };

        var now = DateTime.Now;
        var logs = new List<ActivityLogEntry>
        {
            new() { Timestamp = now.AddMinutes(-8), Category = ActivityCategory.Device, Title = "客厅新风空调 已设为 24.5℃", Detail = "制冷模式 · 自动风速", RoomName = "客厅", AccentKey = "Climate" },
            new() { Timestamp = now.AddMinutes(-24), Category = ActivityCategory.Scene, Title = "自动触发「书房专注护眼模式」", Detail = "已调整书房台灯亮度至 88% (4800K)", RoomName = "书房", AccentKey = "Curtain" },
            new() { Timestamp = now.AddMinutes(-47), Category = ActivityCategory.Security, Title = "入户智能门锁 已自动反锁", Detail = "门体已闭合 · 当前电量 84%", RoomName = "客厅", AccentKey = "Security" },
            new() { Timestamp = now.AddHours(-2), Category = ActivityCategory.Device, Title = "米家空气净化器 4 Pro 滤芯状态良好", Detail = "当前室内 PM2.5 为 12 (优)", RoomName = "客厅", AccentKey = "Climate" },
            new() { Timestamp = now.AddHours(-3), Category = ActivityCategory.Scene, Title = "自动触发「工作日清晨自然唤醒」", Detail = "主卧遮光帘已开启至 60%", RoomName = "主卧", AccentKey = "Lighting" }
        };

        return new HomeDataset
        {
            Home = _homes[0],
            Rooms = rooms,
            Devices = devices,
            Scenes = scenes,
            Automations = automations,
            Cameras = cameras,
            InitialLogs = logs
        };
    }

    private HomeDataset BuildStudioDataset()
    {
        var rooms = new List<Room>
        {
            new() { Id = "workarea", Name = "办公区", IconGlyph = "\uE7F4" },
            new() { Id = "meeting", Name = "会议室", IconGlyph = "\uE716" },
            new() { Id = "pantry", Name = "茶水间", IconGlyph = "\uEC32" }
        };

        var devices = new List<SmartDevice>
        {
            new()
            {
                Id = "st_ac", Name = "办公区中央空调", RoomId = "workarea", RoomName = "办公区",
                ModelSubtitle = "小米中央空调风管机", Type = DeviceType.AirConditioner, Category = DeviceCategory.Climate,
                IsOnline = true, IsOn = true, IsFavorite = true, IsFeaturedLargeCard = true,
                TargetTemperature = 23.5, CurrentTemperature = 23.8, Humidity = 45, AcMode = AcMode.Cool, FanSpeed = FanSpeed.Medium
            },
            new()
            {
                Id = "st_light_main", Name = "办公区主照明", RoomId = "workarea", RoomName = "办公区",
                ModelSubtitle = "米家吸顶灯办公版", Type = DeviceType.CeilingLight, Category = DeviceCategory.Lighting,
                IsOnline = true, IsOn = true, IsFavorite = true, Brightness = 95, ColorTemperature = 5200, LightPreset = "办公"
            },
            new()
            {
                Id = "st_purifier", Name = "办公区新风净化器", RoomId = "workarea", RoomName = "办公区",
                ModelSubtitle = "米家空气净化器 Ultra", Type = DeviceType.AirPurifier, Category = DeviceCategory.Climate,
                IsOnline = true, IsOn = true, IsFavorite = true, Pm25 = 9, Humidity = 45, PurifierMode = PurifierMode.Auto
            },
            new()
            {
                Id = "st_meeting_tv", Name = "会议室 86 寸大屏", RoomId = "meeting", RoomName = "会议室",
                ModelSubtitle = "Redmi MAX 86 会议投屏", Type = DeviceType.SmartTv, Category = DeviceCategory.Entertainment,
                IsOnline = true, IsOn = false, IsFavorite = true, Volume = 50
            },
            new()
            {
                Id = "st_meeting_curtain", Name = "会议室电动卷帘", RoomId = "meeting", RoomName = "会议室",
                ModelSubtitle = "米家电动遮光卷帘", Type = DeviceType.Curtain, Category = DeviceCategory.Curtain,
                IsOnline = true, IsOn = true, IsFavorite = false, CurtainPosition = 100
            },
            new()
            {
                Id = "st_meeting_light", Name = "会议室筒灯组", RoomId = "meeting", RoomName = "会议室",
                ModelSubtitle = "Mesh 筒灯群组", Type = DeviceType.CeilingLight, Category = DeviceCategory.Lighting,
                IsOnline = true, IsOn = false, IsFavorite = false, Brightness = 75, ColorTemperature = 4500
            },
            new()
            {
                Id = "st_pantry_plug", Name = "咖啡机智能插座", RoomId = "pantry", RoomName = "茶水间",
                ModelSubtitle = "米家智能插座 3", Type = DeviceType.SmartPlug, Category = DeviceCategory.Appliance,
                IsOnline = true, IsOn = true, IsFavorite = true, PowerWatts = 36.2
            },
            new()
            {
                Id = "st_entry_lock", Name = "工作室门禁锁", RoomId = "workarea", RoomName = "办公区",
                ModelSubtitle = "小米智能门锁 Pro", Type = DeviceType.SmartLock, Category = DeviceCategory.Security,
                IsOnline = true, IsOn = true, IsFavorite = true, BatteryPercent = 72, LockStateText = "已上锁 · 办公时段"
            }
        };

        var scenes = new List<SmartScene>
        {
            new()
            {
                Id = "st_scene_work", Name = "上班模式", Subtitle = "全开办公照明 · 空调23.5℃",
                IconGlyph = "\uE7F4", AccentHex = "#28C4A0",
                Actions =
                [
                    new() { TargetDeviceId = "st_light_main", DisplayTitle = "办公区主照明", DisplayDetail = "开启 · 95% · 5200K", SetPower = true, SetBrightness = 95, SetColorTemp = 5200 },
                    new() { TargetDeviceId = "st_ac", DisplayTitle = "办公区中央空调", DisplayDetail = "开启制冷 · 23.5℃", SetPower = true, SetTargetTemp = 23.5, SetAcMode = AcMode.Cool },
                    new() { TargetDeviceId = "st_pantry_plug", DisplayTitle = "咖啡机智能插座", DisplayDetail = "通电预热", SetPower = true }
                ]
            },
            new()
            {
                Id = "st_scene_meeting", Name = "会议投屏", Subtitle = "关卷帘 · 开大屏 · 调暗筒灯",
                IconGlyph = "\uE716", AccentHex = "#6366F1",
                Actions =
                [
                    new() { TargetDeviceId = "st_meeting_curtain", DisplayTitle = "会议室电动卷帘", DisplayDetail = "关闭至 0%", SetCurtainPosition = 0 },
                    new() { TargetDeviceId = "st_meeting_tv", DisplayTitle = "会议室 86 寸大屏", DisplayDetail = "开启投屏待机", SetPower = true },
                    new() { TargetDeviceId = "st_meeting_light", DisplayTitle = "会议室筒灯组", DisplayDetail = "开启 · 35% 柔和照明", SetPower = true, SetBrightness = 35 }
                ]
            },
            new()
            {
                Id = "st_scene_off", Name = "下班全关", Subtitle = "关闭全部灯光、大屏与空调",
                IconGlyph = "\uE7E8", AccentHex = "#EF4444",
                Actions =
                [
                    new() { TargetCategory = DeviceCategory.Lighting, DisplayTitle = "所有灯光", DisplayDetail = "全部关闭", SetPower = false },
                    new() { TargetDeviceId = "st_ac", DisplayTitle = "办公区中央空调", DisplayDetail = "关闭", SetPower = false },
                    new() { TargetDeviceId = "st_meeting_tv", DisplayTitle = "会议室 86 寸大屏", DisplayDetail = "关闭", SetPower = false },
                    new() { TargetDeviceId = "st_pantry_plug", DisplayTitle = "咖啡机智能插座", DisplayDetail = "安全断电", SetPower = false }
                ]
            }
        };

        var automations = new List<AutomationRule>
        {
            new()
            {
                Id = "st_auto_off",
                Name = "21:30 下班安全巡检",
                Summary = "每晚自动关闭忘关的灯光和茶水间电器",
                IconGlyph = "\uE72E", AccentHex = "#EF4444",
                IsEnabled = true, ScheduleWindow = "每天 21:30", LastTriggeredText = "昨天 21:30 已触发",
                Triggers = ["定时触发 · 21:30"],
                Actions =
                [
                    new() { TargetCategory = DeviceCategory.Lighting, DisplayTitle = "所有灯光", DisplayDetail = "关闭", SetPower = false },
                    new() { TargetDeviceId = "st_pantry_plug", DisplayTitle = "咖啡机智能插座", DisplayDetail = "安全断电", SetPower = false }
                ]
            }
        };

        var cameras = new List<CameraFeed>
        {
            new()
            {
                Id = "st_cam_main", Name = "办公区入口", RoomName = "办公区",
                ModelName = "小米智能摄像机 3 Pro", ResolutionBadge = "3K HDR",
                SceneThemeKey = "Study", IsOnline = true, IsMuted = true, IsRecording = true, BitrateKbps = 290,
                RecentEvents = [new() { Time = "09:30", Tag = "成员打卡", Description = "办公区主照明已点亮" }]
            },
            new()
            {
                Id = "st_cam_meeting", Name = "会议室全景", RoomName = "会议室",
                ModelName = "小米智能摄像机 2K", ResolutionBadge = "2K 超清",
                SceneThemeKey = "LivingRoom", IsOnline = true, IsMuted = true, IsRecording = false, BitrateKbps = 185,
                RecentEvents = [new() { Time = "10:00", Tag = "会议预约", Description = "产品周会开始" }]
            }
        };

        var logs = new List<ActivityLogEntry>
        {
            new() { Timestamp = DateTime.Now.AddMinutes(-15), Category = ActivityCategory.Scene, Title = "已执行「上班模式」", Detail = "办公区灯光与空调已开启", RoomName = "办公区", AccentKey = "MiGreen" }
        };

        return new HomeDataset
        {
            Home = _homes[1],
            Rooms = rooms,
            Devices = devices,
            Scenes = scenes,
            Automations = automations,
            Cameras = cameras,
            InitialLogs = logs
        };
    }
}
