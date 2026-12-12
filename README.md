# Frpc WinUI

面向 Windows x64 的 WinUI 3 便携客户端，当前为 0.0.1 开发预览，尚未正式发布。

已支持导入本地 frpc 主配置副本、基础文本编辑、独立启停、进程日志、主题和托盘设置。界面显示的是进程存活状态。实际连接请结合日志判断。

仅使用可信测试配置。当前配置未加密，导入不复制外部依赖，日志可能包含敏感信息。请勿分享运行目录。Cloudflare、可视化配置、安全更新等功能仍在开发中。

## 构建与测试

在 Windows x64 使用 PowerShell 7，安装 Windows SDK 26100、支持 .NET 10 的 SDK 及 Windows App Runtime 2.7.2。使用干净的工作目录。

- 运行 `./preview.ps1` 构建两份本地 ZIP。脚本校验上游 frp v0.72.1 的 SHA-256。
- 在交互桌面运行 `./smoke.ps1`，检查两种包的启动和本机回环转发。测试使用独立目录和临时凭据，仅监听回环地址。
- Lite 依赖 .NET 10 Desktop Runtime 与 Windows App Runtime。Full 自带运行时，仍需干净系统验证。

## 上游

功能参考 [frpc-desktop](https://github.com/luckjiawei/frpc-desktop)。预览包包含 [frp](https://github.com/fatedier/frp) 的 frpc 与对应许可文件。
