# Frpc WinUI

Frpc WinUI 是一款基于 WinUI 3 和 .NET 10 的 Windows x64 便携客户端，用于管理 **frp** 和 **Cloudflare Tunnel**。在「隧道」中选择要启用的服务，再从首页一键启动。首页会显示进程数、隧道状态和本次运行时间。

同一服务器配置下的多条 FRP 隧道共用一个 `frpc.exe`。例如下图中，三条隧道分属两个服务器配置，只需两个进程。运行中修改隧道时，客户端优先热重载。公共连接参数变化或热重载失败时，客户端会重启受影响的服务器进程。

[下载最新版本](https://github.com/weskongxing/Frpc-WinUI/releases/latest) · [快速开始](#快速开始) · [数据与安全](#数据与安全)

![首页显示三个运行中的隧道、两个进程和本次运行时间](docs/screenshots/home.png)

| 隧道管理 | 代理服务器 | 设置 |
| :---: | :---: | :---: |
| [![搜索和管理隧道](docs/screenshots/tunnels.png)](docs/screenshots/tunnels.png) | [![管理共享服务器](docs/screenshots/servers.png)](docs/screenshots/servers.png) | [![配置启动行为和安全选项](docs/screenshots/settings.png)](docs/screenshots/settings.png) |

截图来自 1.1.0，使用本机回环连接和演示数据。点击缩略图可查看原图。

## 快速开始

把 ZIP 完整解压到可写目录，运行 FrpcWinUI.exe。Full 包随附运行时，Lite 依赖 .NET 10 Desktop Runtime 和 Windows App Runtime 2.7。目标为 Windows 11 和 Windows 10 22H2，后者尚未实机验收。

1. 在「代理」中添加 frp 服务器或 Cloudflare Tunnel Token，按需为服务器选择内核版本。
2. 在「隧道」中选择服务器并创建隧道。可按协议、地址或端口搜索，按名称或服务器排序，批量启用、禁用或删除。
3. 在首页点击「一键启动」。客户端会跳过没有已启用隧道的服务器。点击「停止」会清零运行时间并保留启用状态。
4. 在「日志」中按服务器、级别和关键词筛选。滚动日志正文时，筛选控件固定在顶部。

## 配置与升级

从 1.0.0 升级前请备份 `data` 和自定义内核。原先标记「随客户端启动」的隧道会迁移为已启用，其余隧道默认禁用。存在旧标记时，全局「自动启动」会默认开启。若同一服务器原先指定了多个内核版本，请在「代理」中核对迁移后的版本。

- 在「设置」中导入 TOML、YAML 或 JSON。服务器默认以主机名命名。普通多代理配置会拆成独立隧道，含 visitors、includes 或 webServer 的配置保留同一运行组。请检查外部依赖的相对路径。旧版受管文件会在启动或解锁后转换为分离的配置，升级前请备份 data。
- 确认删除后会清除对应的受管配置文件。删除有隧道关联的服务器时，可选择保留隧道并解除绑定，或一并删除。强制删除会停止相关进程。原始导入文件仍在原位置。
- 内核页支持导入可信 ZIP 中的 Windows x64 客户端。选择默认版本后，内容与根目录一致的版本标为「当前默认」。
- 两种包均带 frpc v0.72.1。cloudflared 在内核页按需下载。默认内核与程序同目录，其他版本位于 cores/内核名/版本号。仅当上游提供 SHA-256 且比对成功时安装。
- 设置支持主题、强调色、窗口材质、显示语言、启动与托盘行为。「开机自启动」控制登录 Windows 后是否打开客户端，「自动启动」控制打开客户端或解锁后是否连接已启用的隧道。默认最小化至任务栏，关闭至托盘。彻底退出请使用托盘菜单。移动目录后请重新设置登录自启动。

## 数据与安全

客户端通过 Windows 作业对象管理内核进程。强制结束客户端时，Windows 会清理已托管的内核进程。

连接配置、偏好和锁文件位于 data 下。请勿将运行目录上传到公开仓库或在多人可写目录中运行程序。默认使用明文，应用锁只限制界面访问。主密码使用 Argon2id 派生密钥和 AES-GCM 保护受管配置，启用前请备份。密码丢失无法恢复。外部引用、原始文件、导出和旧副本不在保护范围内。运行时 frpc 短暂读取明文文件，异常退出后可能残留，重新启动时会尝试清理。日志只保留最近 500 行，关键字遮盖不能保证消除所有敏感数据。

更新器从本仓库正式 Releases 获取清单，用内置 ECDSA P-256 公钥验证签名、架构、版本、包类型和文件摘要。安装前需停止隧道。升级保留 data、cores 和默认内核。正式签名私钥在发行维护者的 Windows 当前用户密钥库中，不在仓库内。签名覆盖更新清单，并非 EXE 的 Authenticode 签名。

## 构建和测试

使用 Windows x64、PowerShell 7、Windows SDK 26100、支持 .NET 10 的 SDK。以下脚本从仓库根目录执行，GUI 测试需要交互桌面。测试数据位于独立的 artifacts 子目录。

| 命令 | 用途 |
| --- | --- |
| ./preview.ps1 | 构建两种 ZIP 并核对上游 frp 压缩包摘要 |
| ./smoke.ps1 | 两种 ZIP 的本机 frps 双向回环测试 |
| ./smoke.ps1 -Encrypted -AppLock -Navigation | 测试临时凭据、应用锁、单隧道、导航及运行时配置清理 |
| ./formats-smoke.ps1 | 对比三种格式并通过 frpc verify 检查导出 |
| dotnet run --project tests/UpdateChecks | 验证签名和错误发行包拒绝逻辑 |
| ./update-smoke.ps1 | 隔离测试密钥、模拟主程序、升级和失败回滚 |

## 已知限制

尚未覆盖原版的所有高级代理与 Visitor 表单、下载镜像、持久化日志和完整翻译。用户数据目前采用 JSON 索引与独立配置文件。还需验证干净 Windows 环境、真实 Cloudflare 连接、多种缩放比例、磁盘中断恢复与正式更新。未提供 INI、旧数据库迁移和 frp:// 分享。

## 上游项目

功能参考 [frpc-desktop](https://github.com/luckjiawei/frpc-desktop)。发行包包含 [frp](https://github.com/fatedier/frp) 的客户端与许可文件。[cloudflared](https://github.com/cloudflare/cloudflared) 单独下载。
