# BlueTether

[English](README_EN.md) | 简体中文

> **让手机蓝牙成为 Windows 开机即连的“低功耗隐形副网卡”** —— 26 KB 零依赖单文件守护进程，电脑开机/唤醒时自动唤醒手机开启蓝牙共享网络并静默连上接入点，告别手动点「连接方式 → 接入点」。

## 适合谁？（典型使用场景）

- **校园网 / 公司内网双线用 AI & 查资料**：主网卡（有线或 Wi-Fi）继续连校园网/公司内网，手机蓝牙作为**独立副网卡**承载海外 AI、GitHub 等轻流量请求——不断主网、互不干扰。
- **不想开 Wi-Fi 热点把手机烤成暖手宝**：5G Wi-Fi 热点半小时就发烫掉电，且会顶掉笔记本/台式机原本的 Wi-Fi；蓝牙共享网络（`2–3 Mbps`）对聊 AI、写代码、查文档、SSH、即时通讯完全够用，**几乎不发热、续航极长**。
- **受够 Windows 每次开机/开盖手动点 N 层菜单**：Windows 10/11 原生没有蓝牙 PAN 命令行接口，Android 11–16 也不会常开蓝牙共享网络；BlueTether 打通双端，实现**开机即连、合盖开盖秒恢复、手机端免 Root 隐身运行**。
- **USB / 蓝牙无缝切换与分流玩家**：插上数据线充电自动让路给高速 USB 共享网络，拔线出门自动切回蓝牙；可选开启 `clash_verge_sync`，自动同步 Clash Verge Rev / Mihomo 的出站网卡，全程不断流。

## 核心特性

- **零第三方依赖**：单文件 C#（仅 ~26 KB），纯 Win32 COM (`IShellFolder` / `IContextMenu`) + Winsock 经典蓝牙 (`AF_BTH` RFCOMM) + `BluetoothAPIs.dll`，使用系统自带 `.NET Framework 4.x` 即可编译，无需 AHK 或闭源 `btcom`。
- **两阶段联动唤醒手机**：先通过经典蓝牙 RFCOMM 主动连接手机并保持连接，触发手机端 Automate 自动打开「蓝牙共享网络」，等待数秒就绪后再静默调用「连接方式 → 接入点」。
- **真正静默不弹窗、不误杀握手**：仅隐藏连接进度框而不中断握手，只自动关闭带「确定」按钮的报错对话框，完全不抢焦点。
- **极低资源占用**：事件驱动监听网络变化与系统休眠唤醒（`PowerModeChanged`），断线后采用渐进退避（`5s → 15s → 30s → 60s → 120s`），手机不在附近时跳过重型 Shell 枚举。
- **USB 共享网络自动避让**：检测到手机已插线开启 USB 共享网络（Remote NDIS）时自动让路，拔线后自动接管。
- **手机端完整避坑方案**：内置一键 ADB 脚本与指南，解决 Android 11–16 免 Wi-Fi 拉起特权服务（`adb tcpip 5555`）、国产 ROM 防杀后台、隐藏状态栏常驻通知与隐藏多任务卡片。
- **可选代理出站网卡同步**：支持通过配置开关（默认关闭）自动同步 Clash Verge Rev / Mihomo 的出站 `interface-name`。

## 工作原理

```text
PC 开机登录 / 休眠唤醒 / 断线
  │
  ▼
检测蓝牙适配器就绪 & 非 USB 共享网络状态
  │
  ▼
[阶段一] Winsock AF_BTH RFCOMM 主动连接手机（保持连接）
  │  └──► 手机收到经典蓝牙连接事件 ──► Automate 自动开启「蓝牙共享网络」
  ▼
等待 automate_delay_sec（默认 3 秒）
  │
  ▼
[阶段二] 静默调用 Shell「连接方式 → 接入点 (Access point)」并释放 RFCOMM
  │  └──► 若首连未就绪，等待 retry_delay_sec 后自动补试一次
  ▼
Windows「蓝牙网络连接」状态 Up，守护进程进入零轮询休眠等待
```

## 快速开始（Windows 端）

### 前置条件
1. Windows 10 / 11（自带 `.NET Framework 4.x`，无需额外安装 SDK）；
2. 已将手机与电脑完成**蓝牙配对**。

### 一键安装与开机自启
在 PowerShell 中运行：

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\scripts\install.ps1
```

安装脚本会自动完成：
1. 列出已配对的经典蓝牙设备供你按序号选择；
2. 生成本地 `config.ini`；
3. 调用系统内置 `csc.exe` 编译 `BlueTether.exe`；
4. 注册名为 `BlueTether` 的 Windows 计划任务（登录延迟 5 秒启动、电池供电允许运行、异常自动重启）并立即启动。

### 手动控制与卸载
- **手动立刻重连一次**：双击 `scripts\reconnect-once.cmd`（等价于 `BlueTether.exe --once`）
- **停止后台守护进程**：双击 `scripts\stop-daemon.cmd`（等价于 `BlueTether.exe --stop`）
- **彻底卸载计划任务**：运行 `.\scripts\uninstall.ps1`

## 配置说明（`config.ini`）

参考 `config.example.ini`，所有项均可通过同名配置文件或命令行参数覆盖：

| 配置项 | 默认值 | 说明 |
| --- | --- | --- |
| `device` | *(必填)* | 手机蓝牙名称（支持不区分大小写的子串匹配） |
| `adapter` | *(留空自动识别)* | Windows 蓝牙 PAN 网卡名，留空自动匹配 `Personal Area Network` |
| `rfcomm_trigger` | `true` | 连接 PAN 前先发起经典蓝牙 RFCOMM 握手，唤醒手机 Automate |
| `automate_delay_sec` | `3` | RFCOMM 握手后等待手机开启蓝牙共享网络的秒数（`0–30`） |
| `retry_delay_sec` | `3` | 首次 PAN 连接未立即就绪时的快速补试等待秒数（`0–30`） |
| `skip_when_usb_tether` | `true` | 检测到 USB 共享网络（Remote NDIS）在线时自动跳过蓝牙重连 |
| `clash_verge_sync` | `false` | 可选：自动同步 Clash Verge Rev / Mihomo 的出站网卡名 |

命令行参数覆盖示例：
```powershell
.\BlueTether.exe --once --device="My Phone" --automate-delay=4
```

## Android 端联动配置（免 Root 自动开启蓝牙共享网络）

如果你希望**平时手机不开蓝牙共享网络，只在电脑开机/连蓝牙时自动打开**，可配合 Android 端 **Automate** 实现。

简要步骤（完整图文说明与国产 ROM 防杀、隐藏通知/多任务卡片技巧见 [docs/android-automate-setup.md](docs/android-automate-setup.md)）：

1. 在手机上安装 **Automate**，创建一个 3 块循环流程：
   `Flow beginning` → `Bluetooth device connected?`（选你的电脑，`When changed`）→ `Bluetooth tethering set state`（开启）→ 回到 `Bluetooth device connected?`。
2. 在 Automate `Settings` 中将 **Privileged service start method** 设为 **`Android Debug Bridge (ADB)`**。
3. 手机插一次 USB 连接电脑，运行本仓库提供的辅助脚本：
   ```powershell
   .\scripts\android-setup-adb.ps1 -HideRecentsCard
   ```
   该脚本会开启手机本地 `adb tcpip 5555`（拔线后不依赖 Wi-Fi，Automate 每次 <1 秒自动拉起特权服务）、授予 `WRITE_SECURE_SETTINGS` 权限与后台白名单，并可选隐藏 Automate 的多任务卡片。

## 常见问题

- **蓝牙共享网络速度大概多少？**
  受经典蓝牙 PAN 协议限制，速率通常在 `2–3 Mbps` 左右，适合轻度办公、刷网页、收发消息、远程终端或挂代理，且比 Wi-Fi 热点显著更省电。
- **手机重启后怎么办？**
  未 Root 的 Android 11–16 重启后 `5555` 端口会重置：
  - **免插线恢复**：连过一次 Wi-Fi 后，直接在 Automate `Settings` 点一下 **`Restart ADB in TCP/IP mode`**；
  - **插线恢复**：运行 `.\scripts\android-setup-adb.ps1 -TcpipOnly`。
- **日志在哪里看？**
  运行日志位于可执行文件同目录的 `bluetether.log`（超过 64 KB 自动轮转清空）。

## 开源协议

[MIT License](LICENSE)
