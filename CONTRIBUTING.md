# 参与贡献

感谢关注 InputBridge。这是一个面向特定场景的小工具（采集卡副屏 + 弱机触屏辅机），欢迎 issue 与 PR。

## 开发环境

- Windows 10/11 x64
- .NET Framework 4.x 自带的 `csc.exe`（无需安装 SDK）

```powershell
.\build.ps1              # 生成 dist\InputBridge.exe 与 InputBridgeAgent.exe
.\build-installer.ps1    # 生成 dist\InputBridge-Setup.exe
```

提交前请运行 `tools\SelfTest.cs` 的构建与执行（见 README「构建与自测」）。

## 代码约定

- 保持 .NET Framework 4.x 兼容（不要使用 C# 7+ 语法或新 API）。
- 主机端逻辑分别在 `HostForm.cs`（界面/托盘/设置）、`HostForm.Net.cs`（网络/发现/文件）、`HostForm.Input.cs`（输入/切换）中；新增方法请放到对应文件。
- 辅机端不要引入 WinForms；保持无轮询、事件驱动。
- 日志保持简短，默认只记关键事件。

## 提交 PR

1. 说明场景与复现步骤；
2. 附上测试方式（自测或真机步骤）；
3. 不要提交 `dist\`、`build\`、个人配置（`host.ini`、`agent.ini`）或任何真实 IP/密钥。

## 安全

发现安全问题请通过 issue 描述影响范围，不要在公开 issue 中贴出真实密钥或内网地址。
