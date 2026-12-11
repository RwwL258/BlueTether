# BlueTether

English | [简体中文](README.md)

> **Turn your phone's Bluetooth into an automatic, low-power secondary network for Windows.** A ~26 KB zero-dependency daemon that wakes Android on startup/resume to enable Bluetooth Tethering and silently connects Windows PAN — no more clicking *"Connect using → Access point"*.

## Who is this for?

- **Campus / Corporate Networks with Split Routing**: Keep Ethernet or Wi-Fi connected to your campus/office intranet while using your phone's Bluetooth PAN as an independent secondary interface for AI tools, GitHub, or docs — without disconnecting your primary network.
- **Cool, Battery-Friendly Alternative to Wi-Fi Hotspots**: 5G Wi-Fi hotspots quickly heat up your phone, drain battery, and take over your PC's Wi-Fi adapter. Bluetooth PAN (`2–3 Mbps`) is plenty for AI chat, coding, docs, SSH, and messaging with minimal battery drain.
- **Hands-Free Startup & Sleep Resume**: Windows lacks a native CLI for Bluetooth PAN, and Android 11–16 does not keep Bluetooth Tethering on permanently. BlueTether bridges both sides automatically with zero root required.
- **Seamless USB / Bluetooth Switching**: Automatically yields when USB tethering (`Remote NDIS`) is plugged in, falls back to Bluetooth when unplugged, and optionally syncs Clash Verge Rev / Mihomo outbound `interface-name`.

## Features

- **Zero external dependencies**: Single-file C# (~26 KB binary) compiled with built-in Windows `.NET Framework 4.x` (`csc.exe`) — no AHK or closed-source `btcom`.
- **Two-stage Android wake & connect**: Opens a Classic Bluetooth RFCOMM connection (`AF_BTH`) to trigger Android's `ACL_CONNECTED` event (so Automate toggles Bluetooth Tethering ON), holds the link while waiting, and silently invokes Windows' Shell *"Connect using → Access point"* verb.
- **Silent without breaking handshakes**: Hides progress dialogs without cancelling them; automatically dismisses `IDOK` error dialogs without stealing focus.
- **Low overhead**: Event-driven (`NetworkChange` + `PowerModeChanged`), checks Bluetooth radio readiness on boot, progressive backoff (`5s → 15s → 30s → 60s → 120s`), and skips Shell COM polling when the phone is unreachable or USB tethering is active.
- **Android 11–16 No-Root Companion Script**: One-click ADB helper to enable Wi-Fi-free `adb tcpip 5555`, background exemptions, and hiding Automate's notification & Recents card on aggressive ROMs.
- **Optional Clash Verge Rev / Mihomo sync**: Opt-in (`clash_verge_sync=true`) outbound `interface-name` switching between USB and Bluetooth PAN.

## Quick Start (Windows)

1. Pair your phone with Windows via Bluetooth.
2. Run the interactive installer in PowerShell:
   ```powershell
   Set-ExecutionPolicy -Scope Process Bypass
   .\scripts\install.ps1
   ```
   This lets you pick your paired device, writes `config.ini`, compiles `BlueTether.exe`, and registers a logon Scheduled Task (`BlueTether`).

### Manual Controls & Uninstall
- Manual one-shot reconnect: `scripts\reconnect-once.cmd` (`BlueTether.exe --once`)
- Stop background daemon: `scripts\stop-daemon.cmd` (`BlueTether.exe --stop`)
- Remove Scheduled Task: `.\scripts\uninstall.ps1`

## Configuration (`config.ini`)

See `config.example.ini`:
- `device`: Paired phone Bluetooth name (case-insensitive substring match, required).
- `adapter`: Optional Windows PAN adapter name (blank = auto-detect `Personal Area Network`).
- `rfcomm_trigger`: `true` to initiate Classic BT RFCOMM before PAN connect (recommended with Automate).
- `automate_delay_sec`: Wait seconds after RFCOMM trigger (default `3`).
- `retry_delay_sec`: Quick follow-up PAN retry delay in seconds (default `3`).
- `skip_when_usb_tether`: `true` to yield when USB tethering is active.
- `clash_verge_sync`: `false` by default; enable to sync Clash Verge Rev outbound interface.

## Android Side (No-Root Automate Setup)

1. In **Automate**, create a loop: `Flow beginning` → `Bluetooth device connected?` (your PC, *When changed*) → `Bluetooth tethering set state` (On) → loop back.
2. In Automate `Settings`, set **Privileged service start method** to **Android Debug Bridge (ADB)**.
3. Connect your phone via USB once and run:
   ```powershell
   .\scripts\android-setup-adb.ps1 -HideRecentsCard
   ```
   This enables `adb tcpip 5555` (works without Wi-Fi once unplugged), grants persistent `WRITE_SECURE_SETTINGS` and battery/background exemptions, and optionally hides Automate's Recents card while keeping `AutomateService` running.

See [docs/android-automate-setup.md](docs/android-automate-setup.md) for full details and Chinese ROM keep-alive tips.

## License

[MIT License](LICENSE)
