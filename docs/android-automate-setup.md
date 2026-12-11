# Android 端 Automate 联动与防杀指南（免 Root / Android 11–16）

本指南介绍如何在未 Root 的 Android 11–16 手机上配置 **Automate**，使其在检测到电脑经典蓝牙连接时**免 Wi-Fi 自动打开「蓝牙共享网络」**，并解决国产 ROM（vivo OriginOS / 小米 HyperOS / OPPO ColorOS 等）的杀后台、通知碍眼与多任务卡片占位问题。

## 1. 创建 Automate 流程

在手机上安装 **Automate**（LlamaLab），新建一个流程（例如命名为 `Bluetooth shared network`），包含 3 个模块并连成循环：

```text
[1] Flow beginning
        │
        ▼
[2] Bluetooth device connected?  ◄──────────┐
    - Proceed: When changed                 │
    - Device: 选择你的 Windows 电脑          │
        │                                   │
        ├── YES ──► [3] Bluetooth tethering set state
        │               - State: On（开启）  │
        │               └── OK ─────────────┤
        │                                   │
        └── NO ─────────────────────────────┘
```

保存后先勾选该流程下方的权限项（包括特权访问、连接已配对蓝牙设备、忽略电池优化等）。

## 2. 配置免 Wi-Fi 特权服务（关键）

在 Android 11–16 上，`Bluetooth tethering set state` 必须通过 Automate 的 **Privileged Service** 调用系统接口：
- 如果不开启 `adb tcpip 5555`，Automate 默认走无线调试会报 `CancellationException: Awaiting Wi-Fi connectivity`（没连 Wi-Fi 时直接失败）；
- 如果走 `Manually` 手动脚本，在部分国产 ROM 上拔掉 USB 或空闲一段时间后特权进程会被清理。

**最佳实践：使用 `Android Debug Bridge (ADB)` + 本机 `adb tcpip 5555`**

1. 打开 Automate → 左上角菜单 → `Settings` → **Privileged service start method** → 选择 **`Android Debug Bridge (ADB)`**；
2. 手机开启「USB 调试」并用数据线连接电脑一次，在电脑 PowerShell 运行：
   ```powershell
   .\scripts\android-setup-adb.ps1
   ```
   脚本会自动执行：
   - `adb tcpip 5555`：开启手机本机 `127.0.0.1:5555` 监听（拔掉数据线不断、不需要 Wi-Fi，Automate 每次 <1 秒按需拉起特权服务）；
   - `pm grant com.llamalab.automate android.permission.WRITE_SECURE_SETTINGS`（永久生效，重启不掉）；
   - 加入系统 Doze 白名单、放开 `RUN_IN_BACKGROUND` / `RUN_ANY_IN_BACKGROUND` / `START_FOREGROUND` 并将待机桶设为 `active`。
3. 回到 Automate 流程页点击 **`START`** 启动流程。

## 3. 国产 ROM 防杀后台必做（以 OriginOS 为例）

仅靠系统原生电池优化白名单往往不够，国产系统自带后台冻结与 `single-cleaner`：

1. **耗电管理**：应用信息 → 耗电管理 / 电池 → 选择 **「允许后台高耗电」**（无限制）；
2. **自启动**：在系统权限管理 / i管家 中开启 Automate 的 **「自启动」**；
3. **不要手动上滑划掉 Automate 卡片**：在 OriginOS 等系统上，即使对卡片加了锁，**单独上滑划掉**依然会触发 `single-cleaner` 强杀整个前台服务（加锁只防底部的「一键清理」）。

## 4. 彻底“隐身”：隐藏状态栏通知 & 多任务卡片

### 隐藏左上角常驻通知（不影响保活）
1. 打开手机 `设置 → 应用 → Automate → 通知管理`（**保持最顶部的总通知开关开启**）；
2. 找到底部名为 **`Running`** 的单个通知渠道，点进去；
3. 单独关闭 **`Running`** 这一个渠道的「允许通知」（Android 8+ 允许关闭单个前台服务通知渠道，进程仍保持 `FOREGROUND_SERVICE` 优先级，状态栏和下拉栏都会彻底消失）。

### 隐藏多任务（最近任务）卡片（同时保活后台引擎）
Automate 采用双进程架构：界面是 `com.llamalab.automate:ui`，后台核心引擎是 `com.llamalab.automate`（`AutomateService`）。

通过 Android 底层 `am stack remove <taskId>` 移除界面任务，可绕过桌面 `single-cleaner`，让多任务里**彻底看不到 Automate 卡片**、同时后台引擎毫发无损：

```powershell
.\scripts\android-setup-adb.ps1 -HideRecentsCard
```

执行后：
- 多任务界面不再显示 Automate 卡片，也杜绝了误划；
- 平时只要不去点桌面图标打开 Automate，它就会一直无感运行在后台。

## 5. 手机重启后如何恢复 `5555` 端口

未 Root 的 Android 手机重启后，`service.adb.tcp.port` 会重置，可用以下任一方式恢复：

- **免插线恢复（推荐）**：手机连过一次 Wi-Fi 后，进 Automate `Settings` 点一下 **`Restart ADB in TCP/IP mode`**（由于已授予持久 `WRITE_SECURE_SETTINGS` 权限，首次通过无线调试配对信任后，以后点一下即可恢复 `5555`，恢复后关掉 Wi-Fi 照常生效）；
- **插线恢复**：连接电脑运行 `.\scripts\android-setup-adb.ps1 -TcpipOnly`。
