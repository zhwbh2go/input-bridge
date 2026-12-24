# 架构与模块说明

## 总览

```text
主机（InputBridge.exe，主机模式）                    辅机（InputBridge.exe --agent）
┌──────────────────────────────────────┐  TCP 45321   ┌──────────────────────────────────────┐
│ HostForm（WinForms）                  │◄────────────►│ AgentApp（无 WinForms）                │
│  ├─ HostForm.Net.cs   连接/发现/文件   │  TCP 45322   │  ├─ 输入注入（Interception/SendInput） │
│  ├─ HostForm.Input.cs 钩子/切换/触屏   │◄────────────►│  ├─ 剪贴板同步（消息窗口监听）          │
│  ├─ ClipboardSync / ClipboardNative   │  UDP 45323   │  ├─ 文件接收/上传                      │
│  ├─ SettingsForm / StartupManager     │◄────────────►│  ├─ 托盘图标 / OSD                     │
│  └─ 托盘 / 日志                        │              │  └─ 防火墙自愈 / 看门狗（计划任务）     │
└──────────────────────────────────────┘              └──────────────────────────────────────┘
```

- 同一个 exe 两种角色：存在 `agent.mode` 文件或带 `--agent` 参数即为辅机；否则为主机。
- 主机为 TCP 客户端，辅机为 TCP 服务端；主机主动连接并重连。
- 端口：输入 `45321`（TCP）、文件 `45322`（TCP）、发现 `45323`（UDP）。均低于 Windows 动态端口起始 49152，避免 Hyper-V/WinNAT 保留端口段导致绑定失败。

## 源码模块

| 文件 | 职责 |
| --- | --- |
| `Program.cs` | 入口、命令行、单实例互斥量、旧进程清理（在互斥量之后） |
| `Config.cs` | `host.ini` / `agent.ini` 读写；首次运行生成随机密钥 |
| `Protocol.cs` | 帧格式 `u8 type | u32 len | payload`、消息类型、HMAC 计算 |
| `HostForm.cs` | 主机窗口、托盘、设置入口、日志、句柄重建时重注册监听 |
| `HostForm.Net.cs` | 连接循环、并行竞速连接、局域网发现/广播、发送队列、文件通道、心跳统计 |
| `HostForm.Input.cs` | 切换状态机、键鼠钩子、自动贴边计时、触屏回传点击 |
| `SettingsForm.cs` | 切换方式/位置/停留、侧键、灵敏度、剪贴板、密钥、自启动 |
| `ClipboardSync.cs` | 剪贴板事件处理、去重与防回环、文件同步触发 |
| `ClipboardNative.cs` | Win32 剪贴板（文字、PNG/DIB/BMP、`CF_HDROP` 文件列表） |
| `FileTransfer.cs` | 文件元数据/数据块编解码、哈希、临时文件落盘 |
| `HidOutput.cs` | Interception P/Invoke：键盘扫描码、绝对鼠标、按键、滚轮 |
| `AgentApp.cs` | 辅机主逻辑：监听、认证、输入注入、统计、OSD、托盘、防火墙自愈 |
| `MessageWindow.cs` | Win32 隐藏消息窗口（剪贴板监听、托盘、钩子刷新消息） |
| `OsdWindow.cs` | 分层无边框 OSD 窗口（底部居中，1.5 秒自动隐藏） |
| `Native.cs` | Win32 结构体与 P/Invoke 声明 |
| `DotIcon.cs` | 运行时生成圆点图标（灰/绿/红状态） |
| `StartupManager.cs` | 主机 HKCU Run 启动项 |

## 连接与线路选择

1. 辅机每 5 秒在 UDP 45323 广播 `IBHERE`，并响应 `IBPROBE`（`IBAGENT <ver> TCP=<0|1> PORT=<p> [ERR=<code>] FW=<0|1> ADM=<0|1>`）。
2. 主机监听 `IBHERE` 立即重连；否则向各网卡子网广播地址与 `255.255.255.255` 发 `IBPROBE`（超时 150ms）。
3. 候选地址：发现的地址 → `lastlan` 缓存 → 配置的 `address`，去重后**并行竞速**（900ms 超时、总等待 1300ms），先成功者胜出。
4. 握手：辅机发 `HELLO`（版本、屏幕尺寸、16 字节 nonce）→ 主机回 `AUTH`（HMAC-SHA256）→ 辅机校验并回 `AUTH_OK`。
5. 失败退避 300/500/1000/2000ms；断线后自动回到主机模式。

## 切换状态机

- `LOCAL`：主机键鼠原生使用；鼠标钩子仅用于侧键；键盘钩子不安装；热键用 `RegisterHotKey`。
- `REMOTE`：键盘钩子 + 鼠标钩子拦截全部输入并转发；光标停在主屏中央；自动贴边计时器监控返回边缘。
- 进入/退出都发 `RELEASE_ALL`，退出时恢复主机光标（自动贴边切回时回到主机对应边缘的比例位置）。
- 自动贴边：主机端 10ms 定时器检测配置边缘（左/右/上/下），停留 `edgedwell` 毫秒且未按鼠标键才切换；进入时按光标在边缘的位置按比例映射到辅机相邻边缘；切换后 400ms 冷却。

## 输入注入

- 键盘：扫描码 + 扩展标志；辅机端以 `KEYEVENTF_SCANCODE`（SendInput）或 Interception `KeyStroke` 注入。
- 鼠标：绝对坐标 0–65535；辅机端 `MOUSEEVENTF_ABSOLUTE` 或 Interception `MouseStroke`（`MOVE_ABSOLUTE`）。
- Interception 可用性在启动时检测；不可用回退 SendInput；`agent.ini` 的 `hidinput=0` 可强制回退。
- 触屏小窗点击：辅机在远程模式才安装鼠标钩子（过滤自身注入 150ms 时间窗），点击落在采集窗时按 16:9 客户区映射为 `TOUCH_HOST` 回传主机。

## 剪贴板

- 文字：`CLIP_TEXT { seq u64, utf8 }`，≤512 KB。
- 图片：`CLIP_IMAGE { seq u64, png }`，≤16 MB；发送端依次尝试 PNG / CF_BITMAP / CF_DIB(V5) 转 PNG；接收端写 CF_DIB + PNG 格式。
- 文件：`CF_HDROP`，≤100 个、≤48 MB；主机推送走 TCP 45322 `FILE_PUSH`；辅机复制发 `CLIP_FILES_NOTIFY`，主机拉取 `FILE_PULL`/`FILE_DATA`。
- 防回环：写入远端前记录忽略哈希；本地读取与远端写入同一把锁串行化；相同内容不重复发送。

## 安装与自启

- 主机：HKCU `Run` 写入 `"InputBridge.exe" --minimized`。
- 辅机：两个计划任务 —— `InputBridge Agent`（登录触发 + 1 分钟重复）与 `InputBridge Agent Watchdog`（每分钟）；均最高权限、允许电池供电、无执行时限、`IgnoreNew`。
- 防火墙：TCP 45321-45322、UDP 45323、程序级放行；安装/卸载会清理旧规则。
- 升级：停旧进程 → 清空安装目录 → 解压 → 重建任务/规则 → 写卸载信息。

## 日志

- 主机 `%APPDATA%\InputBridge\host.log`，辅机 `%ProgramData%\InputBridge\agent.log`，单文件上限 512 KB。
- 主机日志包含连接、鉴权失败提示、切换、剪贴板收发、RTT 尖峰；辅机日志包含监听、输入后端、钩子安装/卸载、防火墙自愈。
