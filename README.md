# EasyPlayer — 现场 BGM 多轨音频控制台

![EasyPlayer Banner](assets/banner.png)

[![Release](https://img.shields.io/github/v/release/bbblq/easy-player?color=10B981)](https://github.com/bbblq/easy-player/releases)
![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20x64-38BDF8)
![Stack](https://img.shields.io/badge/.NET%208-NAudio%20WASAPI%20%2B%20WebView2-0EA5E9)
![License](https://img.shields.io/badge/License-MIT-F59E0B)

**EasyPlayer** 是一款面向年会、舞台演出、活动现场的轻量级多轨 BGM 音频控制软件。

在 **v2.0.0** 中，项目彻底告别了早期臃肿的 Python / PyQt6 / PyInstaller + 外挂 FFmpeg 架构，使用 **.NET 8 + NAudio (WASAPI) + React/TypeScript + WebView2** 从头重构前后端：启动极快、体积更小、无需 FFmpeg 即可实时实现 200% 音量增益，并在启动时**自动拉起局域网 Web 控制面板**，支持在手机、平板或另一台电脑上远程切歌与实时切换宿主机的音频输出设备。

---

## ✨ 核心功能

- **🎹 多轨并行控制**：同时加载多首音频（`mp3` / `wav` / `ogg` / `flac` / `m4a` / `aac` / `wma`），每轨独立控制播放、暂停 / 继续、进度条拖动跳转、独立音量与循环开关（默认开启）。
- **📉 采样级平滑渐隐（Fade Out）**：支持单轨渐隐停止与全局「全部渐隐」，渐隐时长可在 `0.1s – 10.0s` 间自定义（默认 `1.0s`），杜绝生硬切歌。
- **🚀 零 FFmpeg 实时 200% 增益**：彻底移除 FFmpeg 临时导出流程，在原生浮点混音器上实现实时 `+6dB` 增益与软限幅（Soft Limiter）防爆音，点按立即生效，不产生临时 `.wav` 文件。
- **🔊 实时切换输出设备**：基于 Windows WASAPI 枚举全部可用输出设备（主音箱 / 监听耳机 / 外置声卡等）并支持播放中热切换，多轨音频无缝过渡。
- **🌐 自动启动局域网控制面板**：软件启动时自动在 `0.0.0.0:18080` 开启 HTTP + WebSocket 控制服务（端口冲突自动顺延），顶部一键查看访问地址与二维码，多端状态与进度实时双向同步，**远程即可直接切换宿主机音频输出设备**。
- **📱 专为手机触屏设计的移动端布局**：局域网打开时自动切换为大尺寸触控台——底部固定大师总控栏（`加歌` / `全部渐隐` / `急停`）、`48px` 高触控按键、粗轨滑块、音量与渐隐 `-`/`+` 步进按钮，并支持直接从手机上传音频到电脑播放。
- **🔒 可选局域网 PIN 码保护**：默认关闭；可在宿主机弹窗中一键开启并自定义 PIN 码（本机桌面窗口免密直连）。
- **🖱️ 拖拽排序与拖入加歌**：桌面端支持直接拖入本地音频文件添加、鼠标拖拽调整音轨顺序；移动端支持上/下安全按钮调序与防误触删除。
- **🛑 紧急停止（急停）**：一键立即停止所有正在播放的音轨，应对现场突发状况。
- **💾 自动状态记忆**：自动保存并恢复所选输出设备、渐隐时长、曲目列表及其音量、循环、增益状态（配置文件 `bgm_config.json`，兼容旧版格式）。

---

## 📸 软件实测截图

### 桌面端控制台（WebView2 原生窗口）
![桌面端控制台](assets/screenshot.png)

### 局域网控制面板与二维码（自动启动）
![局域网远程控制面板](assets/screenshot-lan.png)

### 移动端触屏界面（390×844 手机浏览器实测）
![移动端触屏界面](assets/screenshot-mobile.png)

---

## 🚀 下载与使用

前往 [**Releases 页面**](https://github.com/bbblq/easy-player/releases) 下载最新版本：

| 版本 | 说明 | 适用人群 |
| :--- | :--- | :--- |
| **`EasyPlayer-v2.0.0-win-x64-standalone.exe`** | 独立单文件版（内置 .NET 运行时，开箱即用） | **推荐普通用户**，下载双击直接运行 |
| **`EasyPlayer-v2.0.0-win-x64-lite.exe`** | 轻量单文件版（约 2.4 MB，需系统已安装 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)） | 已配置 .NET 8 环境的电脑 |

### 局域网远程控制说明
1. 在演出电脑上启动 `EasyPlayer.exe`。
2. 确保手机 / 平板 / 副机与演出电脑处于同一局域网（Wi-Fi 或有线同网段）。
3. 点击控制台顶部的局域网按钮（如 `192.168.x.x:18080`），用手机扫码或在浏览器输入对应地址即可进入远程控制面板。
4. 若其他设备无法访问，请确认 Windows 防火墙允许 `EasyPlayer.exe` 访问 **专用网络**，并在弹窗中确认选择了正确的物理网卡 IP。

### 命令行参数（可选）
- `--headless`：以无桌面窗口的纯后台服务模式运行。
- `--port <端口号>`：指定本次监听端口（例如 `EasyPlayer.exe --headless --port 18080`）。

---

## 🛠️ 技术栈与本地构建

- **后端与音频引擎**：`.NET 8`、`NAudio` / `NAudio.Vorbis`（WASAPI 多轨混音 & 实时 DSP）、`ASP.NET Core` Minimal API + WebSocket、`Microsoft.Web.WebView2`
- **前端控制台**：`React 18` + `TypeScript` + `Vite` + `qrcode` + `lucide-react`

### 环境要求
- Windows 10 / 11（x64，内置或安装 WebView2 Runtime）
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Node.js](https://nodejs.org/)（18+）

### 开发运行
```powershell
# 1. 构建前端资源到后端 wwwroot
cd frontend
npm install
npm run build

# 2. 启动桌面端应用
cd ..
dotnet run --project src/EasyPlayer/EasyPlayer.csproj
```

### 一键打包
在仓库根目录运行 [build.ps1](build.ps1)：
```powershell
# 轻量版（依赖本机 .NET 8 Desktop Runtime）
.\build.ps1

# 独立单文件版（内置运行时，可分发到任意 Windows 10/11 电脑）
.\build.ps1 -Standalone
```
生成的可执行文件位于 `dist\` 目录（或双击 `build.bat` 直接构建）。

---

## 📝 更新日志

### v2.0.0 — 全面重构版
- 使用 C# (.NET 8) + NAudio (WASAPI) + WebView2 + React/TS 全面重写前后端，告别 Python / PyQt6 / PyInstaller 与外挂 FFmpeg。
- 新增 **自动启动局域网控制面板**（HTTP + WebSocket 实时同步、二维码扫码、多网卡切换、远程上传音频、远程热切换宿主机输出设备）。
- 新增 **移动端触屏专属控制台布局**（底部固定大师操作栏、`48px` 触控按键、步进调音与防误触设计）。
- 新增 **零 FFmpeg 实时 200% 音量增益与软限幅**，秒切生效、零临时文件。
- 新增 **音轨拖拽排序、拖入本地加歌、单轨移除、可选局域网 PIN 码保护（默认关闭）**。

---

## 📄 许可证

MIT License. 欢迎 Fork 与 PR！
