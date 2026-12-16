# MiBox

轻量级 Windows 原生 **Mihomo 内核管理工具**（WPF / .NET Framework 4.8，无浏览器内核依赖，单文件约 320 KB）。

## 核心功能
- **上下结构原生界面**：支持 `PerMonitorV2` 高分屏缩放、Windows 11 原生圆角与无边框一体化头部。
- **主流客户端主题**：内置 `Nyanpasu 霓虹靛`（默认）、`Verge 极简白`、`Party 深邃夜`、`Catppuccin 极客暗夜` 及跟随系统主题。
- **内核与进程解耦**：支持启动、停止、重启、热重载配置；自动接管后台已运行的 Mihomo 进程（含管理员权限拉起的进程）；退出 `MiBox` 后内核继续在后台运行。
- **系统代理与按需提权 TUN**：平时普通权限运行，一键开关系统代理；开启 TUN 模式或管理任务计划程序时按需申请管理员权限。
- **开机自启检测**：自动扫描 Windows 任务计划程序与注册表启动项，避免重复配置。
- **一键打开 WebUI & 编辑配置**：保存 WebUI 地址后一键浏览器打开；调用默认编辑器打开 `config.yaml`。
- **正式版更新**：一键检查 GitHub 官方稳定正式版并直接下载更新到软件所在目录。
- **实时日志**：支持按 `All / Info / Warn / Error` 过滤与暂停滚动。

## 使用方法
从 [Releases](https://github.com/yg8335266/mihomo-only/releases) 下载 `MiBox.exe`，放到你的 Mihomo 内核与 `config.yaml` 所在目录（或在界面中手动选择路径）即可运行。

## 本地编译
``powershell
& "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" "src\MihomoManager.csproj" /p:Configuration=Release /t:Rebuild
``
