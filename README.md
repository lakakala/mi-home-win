# MiHomeWin — 米家 Windows 11 原生客户端（iPad 风格纯界面原型）

基于 **iPad 版米家（Mi Home）** 大屏横屏交互逻辑与视觉美学构建的 **Windows 11 原生桌面应用**。使用 **C# + WinUI 3（Windows App SDK 1.8）+ .NET 10** 开发，以非打包（Unpackaged）+ 内置运行时模式直接运行，深度融合 Win11 原生 Mica 材质、无边框标题栏与米家大圆角卡片体验。

> 当前版本为**纯前端界面 + 本地内存状态模拟版**，暂未接入真实米家云端或局域网设备；数据层已通过 `ISmartHomeDataService` 解耦，便于后续接入真实 MiIO / 米家协议。

## 核心特性

- **Win11 原生视觉融合**：无边框自定义标题栏、原生 `Mica / Mica Alt / Acrylic / 纯色` 窗口材质切换、可折叠左侧导航栏、浅色经典与深色中控双主题无缝切换。
- **首页中控看板**：全屋环境状态概览（均温、湿度、PM2.5、一键全屋关灯、安防状态）、横向快捷场景胶囊、房间与品类筛选、置顶宽幅大卡片、多列自适应设备卡片（支持卡片内直接开关/调光/调温/拉窗帘/操控音箱与扫地机）。
- **大圆角设备控制弹窗**：覆盖吸顶灯/台灯/灯带（色温光晕与预设）、空调（温度与模式风速）、电动窗帘（双开窗帘实时动画）、空气净化器、扫拖机器人、智能音箱/电视、门锁与传感器。
- **智能与自动化（iPad 分栏）**：左右 Master-Detail 规则工作台，支持规则开关与「立即模拟触发」真实联动首页设备。
- **多路监控墙**：支持 `2×2 四分屏`、`1+3 主次`、`单画面` 布局、实时走动时间水印、云台方向盘（PTZ）控制及 AI 动态记录。
- **全屋动态日志 & 设置与多家庭切换**：实时追踪每一次操作记录，内置「我的家」（17 台设备）与「工作室」（8 台设备）两套模拟家庭，支持新增模拟设备与卡片密度调整。

## 工程结构

```text
MiHomeWin.sln
├── src/
│   ├── MiHomeWin.Core/          # 纯 .NET 10：领域模型、本地模拟服务、ViewModels
│   └── MiHomeWin.App/           # WinUI 3：主题配色、矢量图标、自定义控件、五大页面
└── tests/
    └── MiHomeWin.Core.Tests/    # xUnit 单元测试（场景联动、筛选、边界值与多家庭切换）
```

## 构建与运行

环境要求：Windows 11、.NET 10 SDK、Windows 11 SDK (`10.0.26100.0`)。

```powershell
# 还原依赖
dotnet restore MiHomeWin.sln

# 编译解决方案
dotnet build MiHomeWin.sln -c Debug -p:Platform=x64

# 运行单元测试
dotnet test tests/MiHomeWin.Core.Tests/MiHomeWin.Core.Tests.csproj

# 直接启动可执行程序
.\src\MiHomeWin.App\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64\MiHomeWin.App.exe
```

支持可选启动参数（便于创建桌面快捷方式）：

```powershell
# 深色模式直达多路监控墙
.\MiHomeWin.App.exe --page=cameras --theme=dark
```
