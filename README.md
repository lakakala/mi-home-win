# MiHomeWin — 米家 Windows 11 原生客户端（纯云端原生协议版）

基于 **iPad 版米家（Mi Home）** 大屏横屏交互逻辑与视觉美学构建的 **Windows 11 原生桌面应用**。使用 **C# + WinUI 3（Windows App SDK 1.8）+ .NET 10** 开发，内置纯托管原生重新实现的**小米米家云端协议栈（`MiHomeWin.Protocol`）**，通过米家 App 扫码登录后即可直接同步并控制真实家庭与智能设备。

## 核心特性

- **原生零第三方加密依赖的米家云端协议栈（`MiHomeWin.Protocol`）**：
  - **米家 App 扫码登录**：`account.xiaomi.com/longPolling/loginUrl` 获取二维码 → `lp` 长轮询（最长 300s，支持实时取消）→ `sts` 重定向交换 `serviceToken`。
  - **ENCRYPT-RC4 线级兼容签名与加解密**：`nonce`、`SHA256 signed_nonce`、`SHA1 rc4_hash__` / `signature`、RC4 密钥流预热丢弃 1024 字节加密及响应解密（支持透明 GZIP 解压）。
  - **云端业务与 MIoT-Spec 控制**：多家庭与房间拉取（`/v2/homeroom/gethome`）、自动翻页设备列表（`/v2/home/device_list_page`）、MIoT-Spec 批量属性读写（`/miotspec/prop/get` & `/miotspec/prop/set`）、动作调用（`/miotspec/action`）、设备 RPC 中继（`/home/rpc/<did>`）与 `miot-spec.org` 模型解析缓存。
- **凭据安全续期**：使用 Windows DPAPI（`DataProtectionScope.CurrentUser`）加密保存登录凭据，重启客户端免扫码自动恢复云端会话；令牌过期时自动引导重新扫码。
- **Win11 原生视觉融合**：无边框自定义标题栏、原生 `Mica / Mica Alt / Acrylic / 纯色` 窗口材质切换、可折叠左侧导航栏、浅色经典与深色中控双主题无缝切换。
- **全屋设备看板与 MIoT 调试**：支持按房间/分类/搜索快速筛选、卡片内直接开关与 250ms 防抖滑块控制、大圆角设备详情弹窗，并内置可折叠的 **MIoT-Spec 原始 `siid/piid` 读写调试面板**。

## 工程结构

```text
MiHomeWin.sln
├── src/
│   ├── MiHomeWin.Protocol/      # 纯托管 .NET 10：米家云端协议（扫码登录、ENCRYPT-RC4、MIoT-Spec）
│   ├── MiHomeWin.Core/          # 纯 .NET 10：领域模型、云端数据服务、设备映射器、ViewModels
│   └── MiHomeWin.App/           # WinUI 3：扫码登录页、DPAPI 凭据存储、主题图标、自定义控件与页面
└── tests/
    ├── MiHomeWin.Protocol.Tests/# xUnit 协议单元测试（含 micloud 逐字节交叉验证向量）
    └── MiHomeWin.Core.Tests/    # xUnit 集成与 ViewModel 单元测试
```

## 构建与运行

环境要求：Windows 11、.NET 10 SDK、Windows 11 SDK (`10.0.26100.0`)。

```powershell
# 还原依赖
dotnet restore MiHomeWin.sln

# 运行原生协议库与 Core 单元测试
dotnet test tests/MiHomeWin.Protocol.Tests/MiHomeWin.Protocol.Tests.csproj
dotnet test tests/MiHomeWin.Core.Tests/MiHomeWin.Core.Tests.csproj

# 编译解决方案
dotnet build MiHomeWin.sln -c Debug -p:Platform=x64

# 直接启动可执行程序
.\src\MiHomeWin.App\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64\MiHomeWin.App.exe
```

支持可选启动参数（便于创建桌面快捷方式）：

```powershell
# 深色模式启动
.\MiHomeWin.App.exe --theme=dark
```
