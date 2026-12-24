# InputBridge（键鼠桥）

> 一套键鼠控制两台 Windows，专为「采集卡副屏 + 弱机触屏辅机」这类特殊布局而做。

![platform](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-lightgrey)
![runtime](https://img.shields.io/badge/runtime-.NET%20Framework%204.x-blue)
![license](https://img.shields.io/badge/license-MIT-green)

## 这是什么

**主机**接键鼠；**辅机**性能很弱、没有键盘鼠标、是触屏，并且用采集卡开小窗显示主机的第二屏当副屏。InputBridge 让你用主机的键鼠直接控制辅机，并在两台机器之间同步剪贴板（文字 / 图片 / 文件）。

```text
主机（键鼠所在）
├─ DISPLAY1 主屏
└─ DISPLAY2 ──HDMI──► 采集卡 ──USB──► 辅机
                                        └─ 触屏：辅机桌面 + 采集软件小窗（显示主机 DISPLAY2）
```

现有 KVM 工具（InputLeap / Deskflow / Mouse Without Borders 等）默认按「两块并排屏幕」设计，遇到这种拓扑容易混乱：辅机屏幕里本来就在显示主机的第二屏，鼠标碰边切换会让两个光标打架。InputBridge 从设计上就针对这个场景做了取舍。

## 优势

- **不碰边也能切，想碰边也能切**：默认手动（鼠标侧键 X1 或 `Ctrl+Alt+F9`），可在设置里改成自动贴边；贴边停留 10–1000ms 可调（默认 30ms），支持“辅机在左/右/上/下”，进入时鼠标按比例出现在辅机相邻边缘而不是跳到屏幕中央，切回时回到主机对应边缘，带 400ms 防抖冷却。
- **辅机极轻**：不加载 WinForms，常驻约 25–30 MB；剪贴板事件驱动（无轮询）；鼠标移动合并、只发最新位置；接收线程最高优先级。7 代低压 i5 / 8 GB 的老机器也跑得动。
- **剪贴板三件套**：文字（≤512 KB）、图片（PNG ≤16 MB，兼容截图/DIB）、文件（≤48 MB、≤100 个）。文件走独立通道 TCP 45322，不阻塞键鼠输入。
- **线路自适应，VPN 也不怕**：UDP 45323 自动发现局域网内的辅机并优先直连（开着全局 VPN 时 Tailscale 会绕公网变慢，这里会自动走局域网）；找不到再回退到配置的地址（如 Tailscale IP）；主机并行竞速连接、失败退避重试、断线约 1 秒重连。
- **真正的键鼠**：检测到 Interception 驱动时以真实 HID 方式注入，锁屏/登录界面可用，且不带 `injected` 标记；驱动缺失自动回退 `SendInput`。
- **触屏小窗点击**：辅机模式下点采集小窗，自动切回主机并在主机第二屏对应位置点击。
- **安装即用、干净卸载**：一个安装包选择“主机/辅机”；写出开机自启（主机 HKCU Run，辅机最高权限计划任务）、防火墙规则、程序图标；覆盖升级自动停旧进程、清空旧目录、重建规则；卸载一并清理。
- **自动守护**：辅机由“登录触发 + 每分钟看门狗”两个计划任务守护，进程被系统结束（例如长时间现代待机后）会在 1 分钟内自动拉起。
- **防火墙自愈**：如果 Windows 防火墙存在自动生成的 `inputbridge.exe` 阻止规则（首次弹窗点了取消时产生），agent 启动时会自动删除；UDP 应答附带 `FW/ADM` 诊断字段。
- **零外部运行时**：C# + .NET Framework 4.x（Windows 自带）+ 单 exe，构建只需系统自带的 `csc.exe`。

## 功能一览

| 功能 | 说明 |
| --- | --- |
| 键鼠切换 | 手动（侧键 X1/X2 单击或 `Ctrl+Alt+F9`）/ 自动（贴边，可配位置与停留时间） |
| 输入转发 | 键盘扫描码、鼠标绝对坐标、左右中键、滚轮、侧键、拖动；进入/退出自动 `RELEASE_ALL` 防卡键 |
| 剪贴板 | 文字 / 图片 / 文件双向同步，事件驱动、防回环 |
| 线路 | UDP 45323 局域网发现 → 直连；否则回退配置地址；并行竞速连接、1 秒级重连 |
| 虚拟键鼠 | Interception 真实 HID（锁屏可用），缺失回退 SendInput |
| 触屏小窗 | 辅机模式下点采集窗 → 切回主机并点击对应位置 |
| 托盘 / OSD | 主机托盘（显示/切换/剪贴板/设置/退出），辅机托盘（状态/密钥/退出），辅机底部 OSD 提示 |
| 安装 | 主机/辅机角色、开机自启、防火墙规则、覆盖升级清理、卸载清理、旧测试文件清理 |
| 守护 | 辅机看门狗任务（每分钟检查并拉起） |

## 快速开始

1. 在主机和辅机上分别运行 `InputBridge-Setup.exe`（需要管理员权限；未做代码签名，SmartScreen 选“仍要运行”）。
2. 主机选“主机”；辅机选“辅机”，并保持勾选“安装虚拟键鼠驱动”（装完需重启辅机生效）。
3. 辅机安装后右键托盘图标 → “显示状态”，可以看到**密钥**（也保存在 `C:\ProgramData\InputBridge\agent.ini`）。
4. 主机打开“设置…”，填入辅机地址（局域网 IP 或 Tailscale IP，端口默认 45321）和上面的密钥；主窗口点“连接”。
5. 主机按鼠标侧键或 `Ctrl+Alt+F9` 切换控制权（或在设置里改成自动贴边）；辅机底部会显示 OSD。

配置文件与日志：

- 主机：`%APPDATA%\InputBridge\host.ini`、`host.log`
- 辅机：`%ProgramData%\InputBridge\agent.ini`、`agent.log`

## 配置说明

主机 `host.ini`：

| 键 | 默认 | 说明 |
| --- | --- | --- |
| `address` | 空 | 辅机地址（局域网 IP 或 Tailscale IP） |
| `port` | `45321` | 输入端口（文件端口 +1，发现端口 +2） |
| `key` | 首次随机生成 | 与辅机一致的预共享密钥 |
| `gesture` | `x1` | 手动切换侧键：`x1` 或 `x2` |
| `sensitivity` | `1` | 辅机鼠标灵敏度（0.5–2.0） |
| `syncclipboard` | `1` | 剪贴板同步开关 |
| `autostart` | `1` | 登录后自启动 |
| `switchmode` | `manual` | `manual` 手动 / `auto` 自动贴边 |
| `edgedwell` | `30` | 贴边停留毫秒（10–1000） |
| `edgeposition` | `left` | 辅机相对主机位置：`left` / `right` / `top` / `bottom` |
| `lastlan` | 空 | 最近一次发现的局域网地址（自动维护） |

辅机 `agent.ini`：

| 键 | 默认 | 说明 |
| --- | --- | --- |
| `port` | `45321` | 输入端口 |
| `key` | 首次随机生成 | 与主机一致的密钥（托盘“显示状态”可查看） |
| `allowhost` | 空 | 允许的主机 IP 列表（逗号分隔）；为空时允许回环与私网来源 |
| `capturetitle` | 空 | 采集窗口标题/类名关键词（自动识别失败时填写） |
| `touchclick` | `1` | 设为 `0` 关闭触屏小窗点击（不装鼠标钩子） |
| `hidinput` | `1` | 设为 `0` 强制使用 SendInput（不启用 Interception） |

## 工作原理

- **主机端**（WinForms）：全局低级鼠标钩子识别侧键与贴边；进入辅机模式时才安装键盘钩子；`SendInput`/Interception 不参与主机自身输入。剪贴板用 `AddClipboardFormatListener` 事件驱动。连接采用 TCP + 自定义帧协议（`u8 type | u32 length | payload`），HMAC-SHA256 挑战握手；主机并行向候选地址竞速连接。
- **辅机端**（无 WinForms）：隐藏消息窗口 + P/Invoke 托盘图标、OSD 窗口；接收线程最高优先级，批量读取后合并过期鼠标移动（只注入最新位置）；键盘用扫描码，鼠标用绝对坐标（0–65535），互斥量保证单实例。
- **虚拟键鼠**：Interception 1.0.1 驱动 + `interception.dll`，通过 `interception_send` 发送键鼠 stroke；不可用时回退 `SendInput`。
- **剪贴板文件**：主机推送 → 独立 TCP 通道发 `FILE_PUSH`；辅机复制 → 主连接发 `CLIP_FILES_NOTIFY`，主机经 45322 拉取；临时文件放在 `%TEMP%\InputBridge\Files`。
- **安装器**：单文件内嵌程序、卸载器与 Interception；按角色写启动项/计划任务/防火墙规则；升级先停进程、清空旧目录；卸载清理全部规则与任务。

更详细的设计文档见 `docs/02-design.md`，架构与模块划分见 `docs/architecture.md`。

## 已知限制

- `Ctrl+Alt+Del` 由系统直接处理，不保证能转发。
- 没有安装虚拟键鼠驱动时，锁屏/登录界面和 UAC 安全桌面无法控制（Windows 会话隔离）；装好 Interception 后锁屏可用。
- 中文输入：按键以扫描码转发，需使用辅机自己的输入法；或先复制再粘贴（剪贴板已同步）。
- 文件剪贴板不支持文件夹；单次 ≤48 MB、≤100 个文件。
- 采集小窗按标题/类名关键词识别（capture/camera/相机/采集/hdmi…），识别不到时主机日志会给出窗口标题，可写入辅机 `agent.ini` 的 `capturetitle=关键词`。
- 自动贴边只在主机虚拟桌面的外边缘（左/右/上/下，由“辅机位置”决定）触发；辅机端从相反边缘返回。
- 主窗口的密钥只读，修改请到“设置…”；辅机密钥见托盘“显示状态”。
- 个人项目，exe 未做代码签名。

## 安全说明

- 预共享密钥 + HMAC-SHA256 握手；连接内容为明文 TCP，建议只在同一局域网或经 Tailscale/WireGuard 使用。
- 默认接受回环与私网来源（仍需密钥）；可用 `allowhost` 收紧。
- 安装器会添加防火墙规则并（可选）安装 Interception 驱动；卸载时会清理。
- 剪贴板文件写入 `%TEMP%\InputBridge\Files`。

## 构建与自测

需要 Windows 自带的 .NET Framework 4.x C# 编译器（`csc.exe`）：

```powershell
.\build.ps1              # dist\InputBridge.exe + InputBridgeAgent.exe
.\build-installer.ps1    # dist\InputBridge-Setup.exe（内嵌 Interception）
```

自测（协议帧、2 MB 帧、HMAC、文件元数据/数据块、默认值）：

```powershell
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /target:exe /optimize+ /codepage:65001 /out:dist\InputBridgeSelfTest.exe `
  /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll `
  tools\SelfTest.cs src\Protocol.cs src\Config.cs src\FileTransfer.cs src\ClipboardNative.cs
.\dist\InputBridgeSelfTest.exe
```

## 目录结构

```text
src\            主程序（主机与辅机同一个 exe，按 agent.mode 标记或 --agent 进入辅机模式）
  HostForm.cs / HostForm.Net.cs / HostForm.Input.cs   主机界面/托盘/设置、网络/发现/文件、输入/切换/触屏
  AgentApp.cs / MessageWindow.cs / OsdWindow.cs       辅机主循环、托盘、OSD
  Protocol.cs / Config.cs / ClipboardSync.cs / ClipboardNative.cs / FileTransfer.cs
  HidOutput.cs / Native.cs / DotIcon.cs / SettingsForm.cs / StartupManager.cs
installer\      安装器、卸载器与管理员清单
tools\          自测工具
vendor\         Interception 1.0.1 原始文件（LGPL 3.0）
docs\           需求、设计、架构、测试记录
assets\         应用图标
spike\          最早期验证程序（历史）
```

## FAQ

**Q：为什么辅机不用 WinForms？** 辅机性能弱，WinForms 常驻会多占 10 MB 左右；用 Win32 消息窗口 + P/Invoke 托盘/OSD 更轻。

**Q：开 VPN 后变卡？** 程序会用 UDP 45323 在局域网内发现辅机并优先直连；只有找不到局域网地址时才走配置地址（如 Tailscale）。

**Q：辅机过一夜进程没了？** 长时间现代待机后系统可能结束进程；v1.3.4 起有每分钟看门狗任务自动拉起。

**Q：为什么锁屏用不了？** Windows 会话隔离，用户态 `SendInput` 进不了安全桌面；安装 Interception 虚拟键鼠驱动后可用（锁屏界面也能输入密码）。

**Q：密钥怎么对？** 辅机托盘右键“显示状态”查看密钥；主机“设置…”里填写相同值，保存后断开重连。

## 参与贡献

欢迎 issue / PR：新场景适配、性能优化、文档完善都可以。提交前请跑一遍上面的构建与自测。详见 `CONTRIBUTING.md`。

## English

InputBridge shares one keyboard and mouse between two Windows PCs, built for a specific setup: a weak, touch-only "agent" PC that displays the host's second screen through a capture-card window. It offers manual switching (mouse side button / `Ctrl+Alt+F9`) or optional edge switching with configurable side and dwell, extremely light agent (no WinForms, ~25–30 MB), clipboard sync for text/images/files, LAN-first discovery (so a VPN doesn't add latency) with fallback to a configured address, an Interception virtual HID for lock-screen input, touch-click on the capture window to switch back, and a single setup that handles autostart, firewall rules, clean upgrades and a watchdog task. Built with .NET Framework 4.x (`csc.exe`), no external runtime. See the Chinese sections above for details.

## 许可

本项目代码采用 MIT 许可（见 `LICENSE`）。内置的 Interception 驱动为 LGPL 3.0（非商业用途），详见 `THIRD-PARTY-NOTICES.md`。
