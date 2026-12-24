# InputBridge 技术方案（v1.1）

> 对应需求：`01-requirements.md`。以下为待 M0 验证的设计决策。

## 1. 技术选型

- 语言/框架：C# + .NET Framework 4.x + WinForms。沿用现有 `Scrcpy 控制台` 的构建方式（`csc.exe`，`/target:winexe /optimize+`）。
- 理由：Windows 10/11 自带运行时；单 exe 体积约几十 KB；启动快、内存低；可直接 P/Invoke 所需 Win32 API；无第三方依赖。
- 关键 API：`SetWindowsHookEx`（`WH_KEYBOARD_LL` / `WH_MOUSE_LL`）、`SendInput`、`RegisterHotKey`、`AddClipboardFormatListener`、`NotifyIcon`、TCP Socket、`HMACSHA256`。
- 不选 Electron / WPF / .NET 8 自包含：内存与体积对辅机不友好。
- 备选：若 M0 实测辅机内存超标，辅机端改成无 WinForms 的隐藏消息循环（去掉托盘图标），或改 C++ 原生实现。

## 2. 总体架构

```text
主机（InputBridge.exe，主机模式）              辅机（InputBridge.exe --agent）
┌──────────────────────────────┐   TCP 51234   ┌──────────────────────────────┐
│ 托盘 / 设置 / 状态机          │◄─────────────►│ 隐藏消息循环 + 托盘图标       │
│ 全局热键 (LOCAL)              │               │ 输入注入 SendInput           │
│ 低级键鼠 Hook (REMOTE)        │               │ 剪贴板监听                   │
│ 剪贴板监听                    │               │ OSD 提示                     │
│ 协议编解码 / 重连             │               │ 协议编解码 / 看门狗           │
└──────────────────────────────┘               └──────────────────────────────┘
```

- 同一个 exe 两种角色：默认为主机模式，`--agent` 为辅机模式。
- 连接方向：主机作为 TCP 客户端，辅机监听 `51234`（默认）；主机主动连接并重连。
- 地址：主机连接辅机 Tailscale IP `100.64.0.2:51234`；agent 校验来源 IP 为主机 Tailscale IP `100.64.0.1`。
- 文件通道：辅机额外监听 `51235`（主机发起），独立于 `51234` 输入连接，避免大文件阻塞键鼠。
- 局域网发现（v1.2）：辅机监听 UDP `51236`，收到 `IBPROBE` 后回复 `IBAGENT <version>`；主机向各网卡子网广播地址与 `255.255.255.255` 发送探测（300ms 超时），优先连接发现的局域网地址，`host.ini` 的 `lastlan` 作为缓存，最后回退 `address`（Tailscale）。这样开启系统级 VPN（如 sing-tun 接管默认路由）时仍可走局域网直连。
- 来源限制（v1.2）：辅机 `allowhost` 支持逗号/分号分隔列表；另外放行回环与私网/链路本地/Tailscale CGNAT 网段（仍需 HMAC 鉴权）。
- 监听自愈（v1.2.1）：`AcceptLoop`/`FileAcceptLoop` 绑定失败时每 2 秒重试并写 `agent.log`；UDP 发现应答为 `IBAGENT 3 TCP=0/1`；托盘状态显示端口监听状态；启动清理同目录残留的 `InputBridge` 进程（排除自身）；安装器额外添加程序级防火墙规则 `InputBridge Program`。
- 日志：主机 `%APPDATA%\InputBridge\host.log`，辅机 `%ProgramData%\InputBridge\agent.log`，单文件上限 512 KB。
- 端口（v1.2.2）：默认 `Proto.PORT = 45321`，文件端口 45322、发现 UDP 45323，均低于 Windows 动态端口起始 49152，避免 Hyper-V/WinNAT 的保留端口段导致绑定失败；`host.ini`/`agent.ini` 中旧的 `port=51234` 自动迁移为 45321；UDP 应答格式 `IBAGENT <ver> TCP=<0|1> PORT=<port> [ERR=<code>]`。
- 钩子收敛（v1.2.4）：辅机全局鼠标钩子只在 `remoteMode` 为真时安装（T_MODE 消息触发，通过隐藏窗口消息切回主线程安装/卸载），断开连接即卸载；`agent.ini` 的 `touchclick=0` 可完全禁用该功能。主机键盘钩子同样只在辅机模式期间安装。
- 托盘与句柄（v1.2.5）：主机最小化到托盘只用 `Hide()`/`Show()`，不再切换 `ShowInTaskbar`（避免 WinForms 重建 HWND 导致剪贴板监听与热键失效）；`OnHandleCreated` 中兜底重新注册 `AddClipboardFormatListener` 与 `RegisterHotKey`。
- 重连优化（v1.3.0）：`RaceConnect` 对候选地址并行连接（900ms 超时、1300ms 总等待，Monitor 等待）；失败退避 300/500/1000/2000ms；`DiscoverAgent` 超时 150ms；辅机发现线程每 5s 广播 `IBHERE`，主机 UDP 45323 监听并立即触发重连。不调用 `SetThreadExecutionState`（不阻止息屏/睡眠）。
- 虚拟键鼠（v1.3.0）：`HidOutput` 通过 `interception.dll`（Interception 1.0.1，LGPL 3.0）发送键盘扫描码、绝对鼠标、按键与滚轮；`interception_create_context` 失败时回退 `SendInput`。Interception 注入事件不带 injected 标记，触屏点击钩子用 150ms 时间窗过滤自身注入。安装器辅机角色默认安装驱动（`install-interception.exe /install`），需重启；卸载器执行 `/uninstall`。
- 模块划分（`src/`）：
  - `Program.cs`：入口、命令行解析、单实例互斥。
  - `Config.cs`：配置读写与校验。
  - `Protocol.cs`：帧格式、消息编解码。
  - `HostApp.cs`：托盘、设置窗口、热键、连接管理、状态机。
  - `AgentApp.cs`：隐藏消息循环、托盘、连接管理、看门狗。
  - `InputHook.cs`：低级键鼠 Hook、事件队列、热键识别。
  - `InputInjector.cs`：辅机端 `SendInput` 注入（键盘、绝对鼠标、按键、滚轮）。
  - `ClipboardSync.cs`：剪贴板监听、去重、回环抑制。
  - `OsdForm.cs`：辅机屏小型提示窗口。
  - `ProtocolTests.cs`：`--selftest` 自检。

## 3. 控制权状态机

状态只有两个：`LOCAL`（主机模式）与 `REMOTE`（辅机模式）。

### LOCAL

- 安装一个轻量鼠标 Hook，仅用于识别“切换侧键”手势（命中时吞掉该手势，其余事件全部放行）；键盘备用热键用 `RegisterHotKey` 注册。
- 剪贴板监听常驻；TCP 连接保持并自动重连。
- 主机两屏（`DISPLAY1` + `DISPLAY4`）完全原生使用。

### LOCAL → REMOTE（热键触发）

1. 若未连接辅机：提示“未连接辅机”，留在 LOCAL。
2. 保存主机光标位置；把光标停到 `DISPLAY1` 中心（让采集小窗里不出现主机光标）。
3. 向辅机发送 `RELEASE_ALL`，再把辅机光标置于其屏幕中心。
4. 安装键鼠低级 Hook，注销 `RegisterHotKey`。
5. 辅机显示 OSD“辅机控制中”；主机托盘图标切换。

### REMOTE → LOCAL（再次热键 / 断线 / 托盘“切回主机”）

1. 向辅机发送 `RELEASE_ALL`（含所有键盘键与鼠标键）。
2. 卸载 Hook，重新注册热键。
3. 恢复主机光标位置。
4. 隐藏 OSD；托盘图标恢复。
5. 任何路径都执行 `finally`，保证 Hook 一定被卸载。

### 切换手势

- 默认：鼠标侧键单击（默认 `XButton1` 后退键，可改）在 LOCAL/REMOTE 间切换；键盘备用热键 `Ctrl+Alt+F9`。
- LOCAL：鼠标 Hook 只在侧键命中时吞掉事件，其他鼠标事件原样放行；键盘备用热键由 `RegisterHotKey` → `WM_HOTKEY` 触发。
- REMOTE：所有键鼠事件被 Hook 拦截，在 Hook 内匹配切换手势；命中则吞掉并切回主机。
- 忽略长按连发（同一按下状态只触发一次）；切换手势本身不转发给辅机。
- 取舍：被设为切换键的侧键不再触发浏览器的后退/前进；如不想这样，可在设置中改为“长按约 0.3 秒切换”，或改用另一个侧键。

## 4. 输入转发

### 4.1 键盘

- Hook 回调里只做“判断 + 入队 + 返回 1 拦截”，不做任何网络 I/O。
- 事件字段：`vk`、`scan`、`up`、`extended`。
- 辅机端用 `SendInput` + `KEYBDINPUT`（`KEYEVENTF_SCANCODE`，必要时 `KEYEVENTF_EXTENDEDKEY`、`KEYEVENTF_KEYUP`）。
- 忽略 `LLKHF_INJECTED` 事件，避免被其他自动化工具的死循环影响。
- 进入/退出 REMOTE 时各发一次 `RELEASE_ALL`，进入时先清掉辅机可能残留的修饰键状态。
- 危险组合默认拦截、不转发：`Win+L`（防止把辅机锁死）。
- 已知限制：`Ctrl+Alt+Del` 永远作用于主机，无法转发；UAC 安全桌面无法注入。需在文档中说明。
- 中文输入：物理按键转发不会同步主机的输入法组合过程。在辅机上输入中文，使用辅机自己的输入法，或先复制文字再粘贴（剪贴板已同步）。

### 4.2 鼠标

- Hook 中根据 `MSLLHOOKSTRUCT.pt` 计算增量 `dx/dy`，连同按键、滚轮事件入队。
- 移动事件采用“最新位置优先”（latest-wins）：主机只保留待发送的最新绝对坐标，不堆积历史移动；按键/滚轮等事件按序号与移动保持先后顺序。
- 采用**绝对坐标**方案：主机维护辅机屏幕坐标 `(x, y)`（取自 `HELLO` 上报的屏幕宽高），加增量后钳制在 `[0, W-1] × [0, H-1]`，再归一化为 0–65535 发送。
- 辅机端 `SendInput` 使用 `MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE`；这样可以避开辅机的指针加速与 DPI 缩放差异。
- 按键：左/右/中/侧键（X1/X2）按下与抬起；滚轮：`WHEEL`/`HWHEEL`，单位 120。
- 被设为切换键的侧键在 REMOTE 下用于切回主机，不转发；其他侧键正常转发。
- 指针到达辅机屏幕边缘即停住，不做穿越。
- 进入 REMOTE 时辅机光标置为屏幕中心；退出时 `RELEASE_ALL` 释放所有鼠标键。
- 主机每秒发 `PING`，记录当前/最大 RTT、超过 100 ms 次数，以及输入事件在发送队列里的最大等待时间，用于区分“主机队列积压”与“网络/辅机调度卡顿”。

## 5. 剪贴板同步

- 两端都用 `AddClipboardFormatListener` 监听 `WM_CLIPBOARDUPDATE`，事件驱动，无轮询。
- 读取内容时带重试（`OpenClipboard` 可能短暂失败，重试 5 次 × 20 ms）。
- 内容用 `seq`（递增序号）+ 内容哈希去重；收到消息后先记录“忽略哈希”再写入剪贴板，避免回环。
- 文字：`CLIP_TEXT { seq, utf8 bytes }`，上限 512 KB（UTF-8）。
- 图片：`CLIP_IMAGE { seq, png bytes }`。发送端依次尝试剪贴板的 `PNG`、`CF_BITMAP`、`CF_DIB`/`CF_DIBV5`（补 BMP 头后解码）转成 PNG（`System.Drawing`，后台线程），上限 16 MB；接收端解码后写入剪贴板（`CF_DIB` + 注册格式 `PNG`，兼容浏览器、Office、聊天软件）。
- 同一剪贴板同时存在文字和图片时（例如表格），优先同步文字。
- 防回环：写入远端内容前记录“忽略哈希”；本地读取与远端写入用同一把锁串行化；相同内容不重复发送。
- 超限或格式不支持时忽略，并在主机托盘给出一次提示。
- 图片处理在后台线程完成，不阻塞 UI 与输入转发；辅机解码 1080p 图片的内存峰值控制在约 30 MB 以内。
- 剪贴板同步在连接期间始终开启（与当前是否 REMOTE 无关），这样辅机触屏复制的内容也能同步回主机。
- 设置中提供“暂停剪贴板同步”开关（隐私考虑）。
- 文件剪贴板（`CF_HDROP` + 流式传输）留到 v1.1。
- Agent 端用 Win32 隐藏窗口接收 `WM_CLIPBOARDUPDATE`，事件驱动、无轮询，不引入 WinForms。

## 6. 通信协议

- TCP，辅机监听 `51234`，主机连接；`TCP_NODELAY`；单连接；断线后 2 秒起、最长 5 秒退避重连。
- 帧格式（小端）：`u8 type | u32 length | payload`，帧负载上限 64 MB（容纳 48 MB 文件与 16 MB 图片）；文本仍限制 512 KB、图片 16 MB、文件总大小 48 MB。

| 类型 | 名称 | 方向 | 负载 |
| --- | --- | --- | --- |
| 0x01 | `HELLO` | 辅机→主机 | 协议版本、屏幕宽高、16 字节 nonce |
| 0x02 | `AUTH` | 主机→辅机 | `HMAC-SHA256(key, nonce)` |
| 0x03 | `AUTH_OK` | 辅机→主机 | 无 |
| 0x10 | `KEY` | 主机→辅机 | `vk u16, scan u16, flags u8` |
| 0x11 | `MOUSE_ABS` | 主机→辅机 | `x u16, y u16`（0–65535 归一化） |
| 0x12 | `MOUSE_BTN` | 主机→辅机 | `button u8, down u8` |
| 0x13 | `WHEEL` | 主机→辅机 | `delta i16, horizontal u8` |
| 0x14 | `RELEASE_ALL` | 主机→辅机 | 无 |
| 0x20 | `CLIP_TEXT` | 双向 | `seq u64, utf8` |
| 0x21 | `CLIP_IMAGE` | 双向 | `seq u64, png bytes` |
| 0x26 | `CLIP_FILES_NOTIFY` | 辅机→主机 | 文件元数据（seq、数量、名称、大小）；主机收到后经 51235 拉取 |
| 0x27 | `TOUCH_HOST` | 辅机→主机 | 采集窗内归一化坐标 `x u16, y u16` |
| 0x28 | `MODE` | 主机→辅机 | `u8`：1=辅机模式，0=主机模式 |
| 0x30 | `PING` | 主机→辅机 | 无 |
| 0x31 | `PONG` | 辅机→主机 | 无 |
| 0x33 | `AGENT_LOG` | 辅机→主机 | utf8 诊断文本（显示在主机日志） |
| 0x40 | `BYE` | 双向 | 无 |
| 0x50 | `FILE_PUSH` | 主机→辅机（51235） | 文件数据帧 |
| 0x51 | `FILE_PULL` | 主机→辅机（51235） | 无 |
| 0x52 | `FILE_DATA` | 辅机→主机（51235） | 文件数据帧 |
| 0x53 | `FILE_RESULT` | 辅机→主机（51235） | `ok u8` + utf8 消息 |

- 协议版本 `VERSION = 3`；主机发现版本不一致会拒绝连接并提示“辅机 agent 版本过旧”。
- 鉴权通过前不处理任何输入/剪贴板消息；HMAC 不对就关闭连接。
- `HELLO` 中的屏幕宽高按物理像素上报（agent 声明 DPI aware），用于主机端钳制绝对坐标。
- 默认走 Tailscale（WireGuard 加密）；agent 只接受来自 `100.64.0.1` 的连接。
- 心跳：主机每秒发 `PING`；辅机 2 秒没收到任何有效帧就 `RELEASE_ALL` 并置为未授权状态；主机 3 秒没收到 `PONG` 或 socket 出错则判定断线、回 LOCAL。
- 重连后必须重新握手，且不会自动回到 REMOTE，必须用户按热键。

### 文件剪贴板（v1.1）

- `CF_HDROP`，最多 100 个文件、总大小 ≤ 48 MB；不支持文件夹。
- 主机复制文件：经 `51235` 发 `FILE_PUSH`（seq、数量、每个文件的名称/大小/内容）；辅机写入 `%TEMP%\InputBridge\Files\clip_*`（每个文件独立子目录避免重名），设为 `CF_HDROP`，回 `FILE_RESULT`。
- 辅机复制文件：主连接发 `CLIP_FILES_NOTIFY`（元数据）；主机收到后经 `51235` 发 `FILE_PULL`，辅机回 `FILE_DATA`，主机写入临时目录并设为 `CF_HDROP`。
- 防回环：文件哈希基于“名称 + 大小”（kind=3）与 ignore 机制；新文件覆盖时清理旧临时目录。

### 触屏小窗点击（v1.1）

- 辅机在远程模式下装 `WH_MOUSE_LL`，忽略注入事件；触屏左键 → `WindowFromPoint` → 根窗口。
- 识别采集窗：标题/类名关键词（capture / camera / 相机 / 采集 / hdmi / amcap / uvc / usb video / usb2.0 / pc camera / usb camera / 视频设备）或 agent.ini 的 `capturetitle=`。
- 客户区按 16:9 适配映射为归一化坐标，发 `TOUCH_HOST`；主机退出远程模式，光标移到非主屏（采集屏）对应坐标并发送左键。
- 未识别的 ≥480×270 且 16:9 的窗口会在主机日志提示窗口标题（5 秒节流），便于配置 `capturetitle`。

## 7. 辅机轻量化设计

- 单 exe 双角色；agent 不加载 WinForms：用 Win32 消息窗口 + P/Invoke 托盘图标（`Shell_NotifyIcon`），按需创建轻量 OSD。M0 窗口版实测 36.5 MB，M1 目标压到 30 MB 以下。
- agent 的 socket 接收/注入线程优先级设为 `AboveNormal`，降低辅机重负载时被普通线程挤占的概率。
- 无轮询：socket 阻塞接收；剪贴板事件驱动；心跳 1 包/秒；主机端鼠标移动合并到 ≤125 Hz。
- 日志默认只记错误；单个日志文件上限 200 KB，避免磁盘 IO。
- OSD 用一个小型无边框 `TopMost` 窗体，显示约 1.5 秒后 `Hide()` 复用，不反复创建。
- 配置启动时读一次；不做定时保存。
- 目标：空闲常驻内存 ≤ 30 MB、空闲 CPU ≤ 1%、图片同步期间峰值 ≤ 60 MB。M0 用采样脚本验证；超标则去掉托盘/改原生。

## 8. 权限、安装与自启

- 注入到管理员窗口需要 agent 具备管理员权限。辅机建议用“任务计划程序：登录时触发 + 最高权限”自启（无 UAC 弹窗）。
- 主机端普通权限即可（只做 Hook 和拦截，不往主机注入）。
- 主机上 `Ctrl+Alt+Del` 由系统直接处理；主机弹出 UAC 安全桌面时 Hook 可能失效，此时按断线逻辑回退到 LOCAL。
- 安装包（M4）沿用现有安装器写法：复制到 `%LOCALAPPDATA%\Programs\InputBridge\`、写卸载信息、创建辅机自启任务、为 TCP 51234-51235 与 UDP 51236 添加入站规则（需覆盖 Tailscale 网卡所在网络配置文件）。
- 安装/升级/卸载清理策略：
  - 固定安装目录 `%LOCALAPPDATA%\Programs\InputBridge\`（两端一致）、固定文件名 `InputBridge.exe`，新版本直接覆盖，不生成副本。
  - 升级前先结束正在运行的 `InputBridge.exe`；删除旧安装目录下的程序文件和旧快捷方式；按固定名称删除旧计划任务与旧防火墙规则，再按新版重建，不重复注册。
  - 安装器自身的解压/临时文件在安装结束前清理；快捷方式固定名称与路径，只保留一份。
  - agent 启动时（在单实例互斥量之前）自动结束旧的 `InputBridgeAgent*` / `InputBridgeSpikeAgent*` 进程（排除自身），避免升级后旧进程占用 51234 端口导致新版本静默退出；安装器同样会先停旧进程。
  - 卸载：结束进程，删除安装目录、快捷方式、计划任务、防火墙规则；`%APPDATA%\InputBridge\host.ini` 与 `%ProgramData%\InputBridge\agent.ini` 询问用户是否保留。
  - 正式版不主动清理用户“下载”目录；M0 测试副本（`InputBridgeSpike*.exe`，含 Taildrop 重名副本）由正式安装器提供一次性清理选项，仅匹配该通配名并列出后请用户确认。
  - v1 不做在线自动更新；升级方式为运行新版安装包，由安装器完成上述清理与替换。
  - 安装包构成：`InputBridge-Setup.exe` 单文件（`requireAdministrator` 清单），内嵌 `InputBridge.exe` + `Uninstall.exe` + `使用说明.md`；安装时选择“主机/辅机”，统一安装到 `%LOCALAPPDATA%\Programs\InputBridge\`。
  - 主机角色写 HKCU Run（`--minimized`）；辅机角色写 `agent.mode` 标记（无参数启动也进入 agent 模式），创建 `InputBridge Agent` 计划任务（ONLOGON + HIGHEST，`--agent`）与 TCP 51234-51235 入站规则；两种角色都会先清掉另一角色遗留的任务、规则与启动项。
  - 勾选“清理旧测试文件”时扫描桌面、Downloads（含 Taildrop），删除 `InputBridgeSpike*.exe`、`InputBridgeAgent*.exe`。
- 默认走 Tailscale，主机连接 `100.64.0.2:51234`；若 Tailscale 未启动，可配置备用局域网 IP（自动发现放到 v1.1）。
- 配置位置：主机 `%APPDATA%\InputBridge\host.ini`（地址、端口、密钥、切换手势、灵敏度）；辅机 `%ProgramData%\InputBridge\agent.ini`（端口、密钥、允许的主机 IP `100.64.0.1`）。采用 `key=value` 文本格式，避免在辅机端引入 JSON 程序集。
- 开机自启动（两端，登录后自动启动）：
  - 主机：写入当前用户 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`（值 `InputBridge` = `"InputBridge.exe" --minimized`），无需管理员权限；设置里可开关；再次运行会唤醒已有窗口。
  - 辅机：当前用户登录触发 + 最高权限的计划任务，运行 `--agent`，隐藏窗口只留托盘/后台，不弹 UAC。
  - 安装/设置界面可开关自启；卸载时删除任务。用户级键鼠注入要求用户已登录，因此这里是“登录后自启”而不是系统服务。
- 主机托盘菜单：状态、切换控制权、暂停剪贴板、设置、退出。设置项：辅机 IP/端口/密钥、测试连接、热键、鼠标灵敏度、剪贴板开关与上限、开机自启。

## 9. 风险与 M0 验证项

| 编号 | 风险 | 验证方式 |
| --- | --- | --- |
| R1 | 低级 Hook 拦截 + SendInput 注入在 Win11 上是否可靠（含 Win 键、Alt+Tab） | M0 最小验证程序 |
| R2 | 辅机内存/CPU 是否达标（空闲与图片同步峰值；WinForms 托盘 vs 无托盘） | 采样脚本实测 WorkingSet 与 CPU |
| R3 | 同 Wi-Fi 经 Tailscale 的输入延迟与抖动 | `ping` + 输入回显延迟测量 |
| R4 | 不同 DPI/分辨率下绝对鼠标坐标是否准确 | 在辅机实测移动与点选 |
| R5 | 剪贴板被占用时的重试与回环 | 反复复制/粘贴压力测试 |
| R6 | 安全软件对低级 Hook 的告警 | 安装说明与加白指引 |
| R7 | `Ctrl+Alt+Del`、UAC 安全桌面限制 | 文档说明与回退逻辑 |
| R8 | 图片剪贴板的编解码耗时、内存峰值与写入兼容性 | 1080p 截图往返测试（浏览器、Office、聊天软件） |
| R9 | 升级后遗留旧文件、重复计划任务/防火墙规则 | M4 做“旧版→新版”和“安装→卸载”两项实机验证 |

## 10. 测试策略

- 逻辑层（帧编解码、去重、配置校验、状态机迁移）做 `--selftest` 自检，可自动运行。
- 输入链路与 UI 按 `01-requirements.md` 的 AC-01～AC-09 在真实双机环境手动验收，记录到 `docs/test-record.md`。
- 资源占用用 `tools/measure-agent.ps1` 采样并记录。
- 每个里程碑结束跑一遍全量 AC，通过后才进入下一阶段。

## 11. 里程碑与交付物

| 阶段 | 交付物 | 退出标准 |
| --- | --- | --- |
| M0 | 最小验证程序 + 实测数据 | R1～R4 结论明确；辅机内存/CPU 有数据 |
| M1 | 主机/辅机最小可用版（热键 + 键鼠转发 + 断线回退） | AC-01～05、08 通过 |
| M2 | 剪贴板（文字 + 图片）同步 | AC-06 通过 |
| M3 | 设置界面、OSD、托盘、自启、光标停靠 | AC-02/03/07 完整通过 |
| M4 | 安装包、升级清理、README、使用说明 | AC-09、AC-10 通过 |
| M5（可选） | 图片/文件剪贴板、点击小窗切回主机 | 另行排期 |

## 12. 已确认决策

1. 切换默认用鼠标 X1 单击，键盘备用 `Ctrl+Alt+F9`；可配置长按或另一个侧键。被设为切换键的侧键不再触发后退/前进。
2. 触屏点小窗的“点击切回主机并点击”增强放到 v1.1。
3. 文字上限 512 KB、图片上限 16 MB。
4. 主机与辅机都登录后自启动。
5. 安装/升级自动清理旧版本与残余文件。

## 13. 变更记录

- v0.1：初稿。
- v0.2：补充辅机配置与 Tailscale 地址；剪贴板加入图片；切换改为鼠标侧键优先。
- v1.0：需求冻结；补充双端开机自启方案。
- v1.1：补充安装/升级/卸载清理策略。
