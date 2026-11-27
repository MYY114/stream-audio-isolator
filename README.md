# 直播音频隔离器 · StreamAudioIsolator

> 把 KOOK / OOPZ / QQ 的通话声挡在直播之外。单机、一副耳机就能用，不挑直播软件。

用哔哩哔哩直播姬、OBS 或任意直播软件时，最烦的一件事是：**和队友连麦的声音被一起播出去了**。
观众能听见队友说话、能听见你俩聊什么，甚至能听见你吐槽观众。

这个工具用一套与直播软件无关的办法解决它。

![界面截图](docs/screenshot.png)

---

## 为什么会漏音

直播软件采集「系统声音」时，抓的并不是"某个程序的声音"，而是**默认播放设备的环回混音（WASAPI Loopback）**——也就是这块声卡上正在响的一切。

所以只要 KOOK 的声音从这块声卡出来，不管用的是直播姬、OBS 还是别的什么，都会被一起录进去。这不是软件的 bug，是 Windows 音频栈的工作方式。

**结论：想分离，就必须让两类声音走两块不同的设备。**

## 怎么分离

准备两块「播放端点」：

| 端点 | 用谁 | 放什么声音 | 谁在听 |
| --- | --- | --- | --- |
| 采集端点 | VB-CABLE 虚拟声卡 | 游戏、音乐、浏览器、系统提示音 | 直播软件 |
| 耳机 | 你实际戴的那副 | KOOK / OOPZ / QQ 的通话声 | 你自己 |

然后工具做三件事：

1. 把系统默认设备（Console + Multimedia 角色）切到**采集端点**
2. 把通话角色（Communications）留在**耳机**
3. 把采集端点上的声音**实时回放到耳机**，否则你自己就听不到游戏声了

```mermaid
flowchart LR
    Game[游戏 / 音乐 / 浏览器] -->|默认设备| Cable[CABLE Input<br/>虚拟声卡]
    Cable -->|直播软件采集| Stream[直播推流]
    Cable -->|监听回放| Pump[监听泵]
    Pump --> Headphone[耳机]
    Voice[KOOK / OOPZ / QQ] -->|Communications 角色| Headphone
    Voice -.->|配置没对时会漏| Cable
```

再加一层保险：工具会**盯着采集端点上的音频会话**。一旦发现语音软件还在往这条线里灌声音，
界面上直接亮红条，告诉你哪个程序在漏、要去哪里改。这项检测比任何猜测都可靠。

## 快速开始

### 1. 装虚拟声卡（只装一次）

下载并安装免费的 **VB-CABLE**：<https://vb-audio.com/Cable/>

安装完成后**重启一次系统**。设备列表里会出现：

- `CABLE Input (VB-Audio Virtual Cable)` — 播放设备，直播软件抓的就是它
- `CABLE Output (VB-Audio Virtual Cable)` — 录音设备，本工具用来做监听回放

### 2. 跑起来

从 [Releases](../../releases) 二选一：

- `StreamAudioIsolator-Setup-1.0.0.exe` — 双击安装，带快捷方式和卸载入口
- `StreamAudioIsolator-1.0.0-win-x64.zip` — 解压即用，绿色免安装

首次启动会自动挑好端点：虚拟声卡 → 采集端点，真实耳机 → 耳机。确认一下，点「开启直播模式」。

### 3. 直播软件选设备

打开直播软件，把音频/系统声音设备选成 **CABLE Input**（不要选"默认设备"，直接选设备本身更稳）。

| 软件 | 路径 |
| --- | --- |
| 哔哩哔哩直播姬 | 设置 → 音频 → 系统声音 → CABLE Input |
| OBS Studio | 来源 → 音频输出捕获 → 设备 → CABLE Input |
| 抖音 / 快手直播伴侣 | 音频设置 → 扬声器 → CABLE Input |

### 4. 语音软件选输出设备

这一步是**根治**，强烈建议做，只需设一次：

| 软件 | 路径 |
| --- | --- |
| KOOK | 设置 → 语音 → 输出设备 → 你的耳机 |
| OOPZ | 设置 → 音频 → 输出设备 → 你的耳机 |
| QQ | 设置 → 音视频通话 → 扬声器 → 你的耳机 |
| Discord | 语音设置 → 输出设备 → 你的耳机 |

工具的「Communications 角色分离」是兜底，语音软件自己的设置才是根治。两边都做，基本不会漏。

## 日常使用

托盘常驻，右键托盘图标可以切换模式，或者按 `Ctrl+Alt+S`：

- **日常模式**：所有声音从耳机出，什么也不改
- **直播模式**：游戏走采集端点，通话留耳机，监听回放启动

退出程序时会自动把默认设备恢复成耳机。如果是强杀进程，手动在 Windows 声音设置里改回来即可。

## 常见问题

**观众还是能听到队友说话**
看界面上的红色提示条。它列出了正在往采集端点输出的语音程序。去那个程序的音频设置里把输出设备改成耳机，提示会自动消失。
如果红条一直不出现但观众还是听到了，检查直播软件是不是抓了「麦克风」而不是「系统声音」——那说明是物理回声，戴耳机别外放。

**开了直播模式，自己听不到游戏声**
监听回放没有启动。八成是两个端点的采样率不一致。打开
`控制面板 → 声音 → 播放 → 两个设备分别右键 → 属性 → 高级`，
把采样率都设成 `48000 Hz`，然后重启本程序。

**耳机里有爆音、卡顿**
同上，采样率或位深不一致。VB-CABLE 默认 48kHz，把耳机也对齐到 48kHz。

**直播软件里找不到 CABLE Input**
驱动没装好，或者装完没重启。设备名是 `CABLE Input (VB-Audio Virtual Cable)`，注意别选成 `CABLE Output`。

**会不会影响我平时听歌、开会？**
不会。只有点「直播模式」时才改默认设备，退出或切回日常模式就恢复。

**支持 Windows 11 吗？**
支持。原理完全一样，`IPolicyConfig` 在 Win10 1803 到 Win11 全系可用。

**为什么不做「按应用自动路由」？**
Windows 那个未公开接口 `IAudioPolicyConfigFactory` 在部分系统上根本激活不了
（本项目在 Windows 10 22H2 19045 上实测返回 `REGDB_E_CLASSNOTREG`）。
所以工具把「角色分离 + 漏音检测」做成了主路径，`IAudioPolicyConfigFactory` 只作为可选的额外保险，
拿不到就安静跳过，不影响任何核心功能。

## 技术实现

| 模块 | 用到的接口 |
| --- | --- |
| 枚举播放端点 | `IMMDeviceEnumerator`（CoreAudio） |
| 切换默认设备 | `IPolicyConfig`（未公开 COM，`{870af99c-171d-4f9e-af0d-e63df40c2bc9}`） |
| 监听回放 | `WASAPI Loopback` 捕获 + `WASAPI` 渲染，NAudio 实现，自带重采样 |
| 漏音检测 | `IAudioSessionManager2` 枚举采集端点上的活动会话，按 PID 反查进程 |
| 可选的应用路由 | `IAudioPolicyConfigFactory`（不可用时降级） |

几个实现上的坑，代码里都处理了：

- 监听回放的采样率/声道/位深必须对齐目标设备的 `MixFormat`，否则 `WasapiOut` 直接拒绝初始化
- `BufferedWaveProvider` 要开 `ReadFully`，否则设备静默时会断流
- 同时启用 WPF 和 WinForms 会注入冲突的全局 `using`，csproj 里显式移除了
- WinForms 目标会剥离 manifest 里的 DPI 声明，所以在 `App.OnStartup` 里手动声明 Per-Monitor V2

## 构建

需要 .NET 8 SDK。要生成安装包，还需要 [Inno Setup 6](https://jrsoftware.org/isinfo.php)。

```powershell
# 自包含单文件，产物在 dist/
.\build.ps1

# 依赖系统 .NET 运行时，体积更小
.\build.ps1 -FrameworkDependent

# 连安装包和便携 zip 一起出
.\build.ps1 -Installer
```

`-Installer` 会调用 `installer\StreamAudioIsolator.iss`，额外产出：

- `dist\StreamAudioIsolator-Setup-<版本>.exe` — Inno Setup 安装包，中文界面，带卸载入口
- `dist\StreamAudioIsolator-<版本>-win-x64.zip` — exe + README + LICENSE 便携包

脚本会自动找 ISCC：先看 PATH，再依次找 `%LOCALAPPDATA%\Programs\Inno Setup 6`、`Program Files (x86)`、`Program Files`。

## 目录结构

```
stream-audio-isolator/
├─ src/StreamAudioIsolator/
│  ├─ Audio/
│  │  ├─ AudioDeviceService.cs   # 端点枚举、默认设备切换
│  │  ├─ MonitorPump.cs          # 采集端点 → 耳机的实时回放
│  │  ├─ LeakDetector.cs         # 漏音检测
│  │  └─ AppRoutingService.cs    # 可选的应用级路由
│  ├─ Core/
│  │  ├─ ModeController.cs       # 模式编排
│  │  ├─ AppSettings.cs          # 配置模型
│  │  └─ SettingsStore.cs        # JSON 持久化
│  ├─ Interop/                   # COM / Win32 互操作
│  └─ Tray/                      # 托盘图标
├─ tests/SmokeTest/              # COM 接口冒烟测试
├─ docs/
├─ build.ps1
└─ .github/workflows/build.yml
```

## 配置存放位置

`%APPDATA%\StreamAudioIsolator\settings.json`

删掉它就能恢复默认配置。

## 已知限制

- 只处理「播放端」的声音。如果麦克风是外放拾音（而不是耳机），那是物理回声，任何软件方案都救不了，戴耳机。
- 带反作弊的游戏、受保护进程的音频会话可能枚举不到，漏音检测会漏报。
- 极少数语音软件完全不认 Communications 角色，也不给你选输出设备，那就只能换软件或换设备。

## 许可

MIT。随便用、随便改，出问题别赖我。
