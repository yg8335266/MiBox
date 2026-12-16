# MiBox

<p align="center">
  <img src="src/Assets/app_icon.png" width="96" height="96" alt="MiBox Icon" />
</p>

<p align="center">
  轻量级 Windows 原生 <strong>Mihomo 内核管理助手</strong><br/>
  基于 WPF (.NET Framework 4.8) 原生渲染 · 无浏览器内核依赖 · 单文件约 320 KB
</p>

<p align="center">
  <a href="https://github.com/yg8335266/MiBox/releases"><img src="https://img.shields.io/github/v/release/yg8335266/MiBox?style=flat-square&color=6366f1" alt="Release" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-10b981?style=flat-square" alt="MIT License" /></a>
  <img src="https://img.shields.io/badge/Platform-Windows%2010%2F11-2563eb?style=flat-square" alt="Windows 10/11" />
</p>

---

## 核心特性

- **原生轻量体验**：使用 Windows 原生 WPF 渲染，不捆绑 Electron / WebView2，内存占用极低，支持 `PerMonitorV2` 高分屏防模糊缩放与 Windows 11 原生圆角窗口。
- **主流客户端主题**：提供 `Nyanpasu 霓虹靛`（默认）、`Verge 极简白`、`Party 深邃夜`、`Catppuccin 极客暗夜` 以及跟随系统浅/深色自动切换。
- **内核与管理解耦**：
  - 支持启动、停止、重启内核及 RESTful API 热重载配置；
  - 自动识别并接管后台已在运行的 Mihomo 进程（兼容管理员权限拉起的内核）；
  - 彻底退出 `MiBox` 后，Mihomo 内核仍留在后台继续运行，下次打开自动重连同步状态与日志。
- **系统代理与按需提权 TUN**：平时以普通用户权限运行；一键开关 Windows 系统代理，开启 TUN 虚拟网卡或修改任务计划程序时按需申请管理员权限。
- **开机自启检测与管理**：自动扫描 Windows 任务计划程序与注册表启动项中的 Mihomo/Clash 自启任务，避免重复配置，支持一键创建或移除。
- **便捷配置与 WebUI**：一键用系统默认编辑器打开 `config.yaml`，保存 WebUI 地址后一键在默认浏览器打开（仓库 `ui/zashboard` 已内置最新版 Zashboard 静态面板）。
- **正式版内核更新**：一键检查 `MetaCubeX/mihomo` 官方稳定正式版（支持 GitHub 网页回退绕开 API 403 限流），先下载后停内核原地替换并自动重启，所有文件均保存在软件所在目录。
- **实时日志**：支持按 `All / Info / Warn / Error` 过滤、暂停/恢复自动滚动及清空日志。

---

## 快速上手

1. 前往 [Releases](https://github.com/yg8335266/MiBox/releases) 下载最新 `MiBox.exe`。
2. 将 `MiBox.exe` 放入你的 Mihomo 目录（包含 `config.yaml`，若无 `mihomo.exe` 可在软件内“配置与路径”点击 **检查更新正式版** 自动下载）。
3. 仓库内 `ui/zashboard` 目录包含已归档的最新构建版 **Zashboard** 静态面板，可配合 `config.yaml` 中的 `external-ui` 本地离线使用（示例配置见 `config.example.yaml`）。

---

## 本地编译

本机只需 Windows 自带的 **.NET Framework 4.8**（Windows 10/11 默认内置），无需额外安装 SDK：

```powershell
& "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" "src\MihomoManager.csproj" /p:Configuration=Release /t:Rebuild
```

编译产物位于 `src\bin\Release\MiBox.exe`。

---

## 致谢与借鉴来源

本项目在设计与实现过程中参考和使用了以下优秀开源项目：

- **[MetaCubeX/mihomo](https://github.com/MetaCubeX/mihomo)** — 核心代理内核及 RESTful 控制接口。
- **[Zephyruso/zashboard](https://github.com/Zephyruso/zashboard)** — 仓库内置的静态 WebUI 面板。
- **[hubentuan/mihomo-lazy](https://github.com/hubentuan/mihomo-lazy)** — 早期任务计划自启与目录组织方式参考。
- **[clash-verge-rev/clash-verge-rev](https://github.com/clash-verge-rev/clash-verge-rev)**、**[mihomo-party-org/clash-party](https://github.com/mihomo-party-org/clash-party)**、**[libnyanpasu/clash-nyanpasu](https://github.com/libnyanpasu/clash-nyanpasu)** — 主题配色体系与桌面端交互设计灵感。

---

## 开源协议

本项目基于 [MIT License](LICENSE) 开源。
