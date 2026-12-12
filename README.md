# Frpc WinUI

Windows x64 便携客户端，基于 C#、.NET 10 和 WinUI 3。目前是 **0.0.1 开发预览**。请只在有权限的环境中使用，并保留原始配置备份。

## 快速开始

把 ZIP 完整解压到可写目录，运行 FrpcWinUI.exe。Full 包随附运行时，Lite 依赖 .NET 10 Desktop Runtime 和 Windows App Runtime 2.7。目标为 Windows 11 和 Windows 10 22H2，后者尚未实机验收。

- 首页可创建 frpc 实例、导入 TOML / YAML / JSON 主文件，或创建使用 Tunnel Token 的 Cloudflare 实例。导入会复制主文件，请手动检查 includes、证书和其他引用的相对路径。只导入可信配置。
- 实例页的「•••」提供表单、源码、内核校验、TOML 导出、版本选择、日志及自动启动等操作。移出列表会保留文件。运行中表示进程存在，实际连接状态请看日志。
- 代理页可以按实例查找代理、批量添加连续端口或创建 Visitor。表单会重排文本和移除注释，复杂配置请用源码编辑。高亮和行号在预览模式中显示。
- 发现页通过 [Windows DNS-SD 设备枚举](https://learn.microsoft.com/windows/uwp/devices-sensors/enumerate-devices-over-a-network) 获取服务公告。只在手动刷新后监听，草稿需要用户确认。
- 两种包均带 frpc v0.72.1。cloudflared 在内核页按需下载。默认内核与程序同目录，其他版本位于 cores/内核名/版本号。仅当上游提供 SHA-256 且比对成功时安装。
- 设置支持主题、强调色、窗口材质、显示语言、启动与托盘行为。默认最小化至任务栏，关闭至托盘。彻底退出请使用托盘菜单。移动目录后请重新设置登录自启动。

## 数据与安全

连接配置、偏好和锁文件位于 data 下。请勿将运行目录上传到公开仓库或在多人可写目录中运行程序。默认使用明文，应用锁只限制界面访问。主密码使用 Argon2id 派生密钥和 AES-GCM 保护受管配置，启用前请备份。密码丢失无法恢复。外部引用、原始文件、导出和旧副本不在保护范围内。运行时 frpc 短暂读取明文文件，异常退出后可能残留，重新启动时会尝试清理。日志只保留最近 500 行，关键字遮盖不能保证消除所有敏感数据。

更新器从本仓库正式 Releases 获取清单，用内置 ECDSA P-256 公钥验证签名、架构、版本、包类型和文件摘要。安装前需停止实例。升级保留 data、cores 和默认内核。正式签名私钥在发行维护者的 Windows 当前用户密钥库中，不在仓库内。签名覆盖更新清单，并非 EXE 的 Authenticode 签名。

## 构建和测试

使用 Windows x64、PowerShell 7、Windows SDK 26100、支持 .NET 10 的 SDK。以下脚本从仓库根目录执行，GUI 测试需要交互桌面。测试数据位于独立的 artifacts 子目录。

| 命令 | 用途 |
| --- | --- |
| ./preview.ps1 | 构建两种 ZIP 并核对上游 frp 压缩包摘要 |
| ./smoke.ps1 | 两种 ZIP 的本机 frps 双向回环测试 |
| ./smoke.ps1 -Encrypted -AppLock -Navigation | 测试临时凭据、应用锁、单实例、导航及运行时配置清理 |
| ./formats-smoke.ps1 | 对比三种格式并通过 frpc verify 检查导出 |
| dotnet run --project tests/UpdateChecks | 验证签名和错误发行包拒绝逻辑 |
| ./update-smoke.ps1 | 隔离测试密钥、模拟主程序、升级和失败回滚 |

## 预览版限制

尚未覆盖原版的所有高级代理与 Visitor 表单、下载镜像、网卡筛选、持久化日志和完整翻译。用户数据目前采用 JSON 索引与独立配置文件。还需验证干净 Windows 环境、真实 Cloudflare 连接、多种缩放比例、磁盘中断恢复与正式更新。未提供 INI、旧数据库迁移和 frp:// 分享。

## 上游项目

功能参考 [frpc-desktop](https://github.com/luckjiawei/frpc-desktop)。预览包包含 [frp](https://github.com/fatedier/frp) 的客户端与许可文件。[cloudflared](https://github.com/cloudflare/cloudflared) 单独下载。
