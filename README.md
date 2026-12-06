# HA Ctrl 2.0

Windows 托盘版 Home Assistant 控制器（**.NET 10 + WinUI 3 + DirectComposition 原生毛玻璃架构**）。

点击系统托盘或 MyDockFinder 顶部状态栏图标，在点击处锚点弹出面板，实时控制家中的灯光、空调、窗帘、风扇、开关、场景与脚本，并实时展示传感器读数。

## 2.0 核心重构亮点

- **真·实时 GPU 毛玻璃 + 20px 抗锯齿大圆角**：抛弃 Electron 截屏假模糊方案，基于 `Windows.UI.Composition` `HostBackdropBrush` + Win2D `GaussianBlurEffect` + `CompositionMaskBrush` 与空心阴影裁剪，实现 18–20px 大圆角与真实桌面动态模糊，无 Windows 11 系统 8px 圆角残角冲突。
- **自动跟随系统深浅色 + 双风格即时热切换**：
  - **macOS 风格**：大圆角真毛玻璃 + 嵌套磨砂房间模块 + 粗胶囊控制条，无缝融入 MyDockFinder（MDF）顶部菜单栏。
  - **Windows 风格**：干净不透明质感卡片 + 12px 圆角，可在设置页零闪烁实时切换。
- **按设备类型定制的自然交互**：
  - **空调**：当前温度大字读数、目标温度 `− / +` 步进、HVAC 模式分段胶囊，支持就地展开风速档位。
  - **灯光**：左侧圆形灯泡徽章一键开关；支持调光/色温的灯光卡片内嵌控制中心粗胶囊滑杆，右上角一键切换亮度与色温渐变条。
  - **开关 / 场景 / 脚本 / 自动化**：去掉冗余二级弹窗，紧凑双列磁贴直接点击切换或执行。
  - **窗帘 / 风扇**：内嵌百分比滑杆与开/停/关直控按钮。
- **完整保留 MyDockFinder 兼容与系统集成**：
  - 40ms 光标轨迹采样与停顿点回溯（兼容 MDF 延迟转发点击）
  - 800ms 右键防误触守卫
  - 全局快捷键 `Ctrl + Alt + H`
  - 休眠唤醒与锁屏解锁自动断线重连
  - Token 使用 Windows DPAPI（`ProtectedData`）加密存储于 `%APPDATA%\HA Ctrl\v2\`
  - 支持开机自动启动

## 环境要求

- Windows 10 (19041+) / Windows 11（推荐 Windows 11 以获得最佳实时毛玻璃表现）
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)（开发编译）

## 开发与运行

```powershell
# 运行单元测试
dotnet test tests\HaCtrl.Tests\HaCtrl.Tests.csproj -c Debug -p:Platform=x64 -p:RuntimeIdentifier=win-x64

# 编译 Debug 版本
dotnet build src\HaCtrl\HaCtrl.csproj -c Debug -r win-x64

# 启动应用（加 --show 可在启动时立即弹出面板）
.\src\HaCtrl\bin\Debug\net10.0-windows10.0.22621.0\win-x64\HaCtrl.exe --show
```

## 独立发布

```powershell
dotnet publish src\HaCtrl\HaCtrl.csproj -c Release -r win-x64 -p:PublishSelfContained=true
```

## 目录结构

```text
src/HaCtrl/
├── Core/
│   ├── Models/         实体、区域、HVAC、配置与领域模型
│   ├── HomeAssistant/  Home Assistant WebSocket 客户端与概览实体提取
│   ├── Services/       实体可见性筛选、房间分组排序与防抖批处理
│   └── Storage/        DPAPI 加密配置存储与开机自启管理
├── Platform/           Win32 托盘、光标回溯、MDF 定位、20px 真毛玻璃与空心阴影
├── ViewModels/         MVVM 状态层与 250ms 状态更新批处理
└── UI/                 WinUI 3 主题色板、SDF 线性光照圆形图标徽章（SdfIconRenderer / CircleIconBadge）、语义配色 CapsuleSlider 与各设备专属控件
tests/HaCtrl.Tests/     核心逻辑、光标回溯、DPAPI 存储与 SDF 图标单元测试（SdfIconRendererTests）
```
