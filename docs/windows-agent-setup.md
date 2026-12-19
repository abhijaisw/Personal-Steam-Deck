# PersonalDeck.Desktop — Setup, Security & Operations Guide

## 1. Prerequisites
- Windows 10/11 (x64) with **.NET 10 Desktop Runtime** (`Microsoft.WindowsDesktop.App 10.0.x` & `Microsoft.AspNetCore.App 10.0.x`).
- Inbound TCP port **5190** (default, configurable) allowed on Private/Domain firewall profiles if using Wi-Fi LAN or Private VPN.
- Optional: Android `adb.exe` (`adb reverse tcp:5190 tcp:5190`) for USB-tethered operation without Wi-Fi.

## 2. Configuration Reference (`appsettings.json` -> `PersonalDeck`)

| Key | Default | Description |
| :--- | :--- | :--- |
| `Port` | `5190` | HTTPS/WSS listening port (`1024..65535`). |
| `HostName` | `Environment.MachineName` | Display name shown in QR pairing and Mobile host list. |
| `DataDirectory` | `%LocalAppData%\PersonalDeck` | Stores `personaldeck.db`, `host.id`, and `server.pfx.dpapi`. |
| `QueueCapacity` | `128` | Bounded `ActionExecutionChannel` capacity (`8..4096`). |
| `ExecutionTimeoutMs` | `15000` | Per-action cancellation timeout in milliseconds. |
| `MaxConcurrentConnections` | `32` | Kestrel concurrent connection & WebSocket limit. |
| `BindAllInterfaces` | `true` | `true` binds `0.0.0.0` (LAN/VPN); `false` binds `127.0.0.1` only. |
| `EnableTrayUi` | `true` | Runs the Windows system tray icon and QR pairing dialog. |
| `EnableLanDiscovery` | `true` | Enables UDP LAN discovery responder on `DiscoveryBeaconPort`. |
| `DiscoveryBeaconPort` | `5191` | UDP port for LAN discovery probes (`PERSONALDECK_DISCOVER_V1`). |
| `EnableStartupRegistration` | `false` | Optional `HKCU\...\Run` auto-start registration. |

## 3. Supported Transport Matrix

| Transport | Status in Phase 2 | Endpoint Format | Notes |
| :--- | :--- | :--- | :--- |
| **USB (`adb reverse`)** | Ready (Kestrel loopback) | `wss://127.0.0.1:5190/hubs/deck` | Requires `adb reverse tcp:5190 tcp:5190` on host. |
| **Wi-Fi LAN** | Implemented & Verified | `wss://<lan-ip>:5190/hubs/deck` | Includes UDP discovery beacon (`5191`). |
| **Private VPN** | Ready (Tailscale/WireGuard IP) | `wss://<vpn-ip>:5190/hubs/deck` | Advertised automatically when VPN adapter is up. |
| **Bluetooth RFCOMM** | Implemented | `bt://<addr>/hubs/deck` | Pair phone and laptop in Windows Bluetooth settings first. The laptop's Bluetooth address is added to the pairing QR, so phones paired before this change must pair again. Pairing itself still needs Wi-Fi or USB once. |
| **Hybrid Wi-Fi + BT** | Implemented | Both links at once | The phone keeps Wi-Fi and Bluetooth connected together. Presses use Wi-Fi and fall back to Bluetooth with the same CommandId, so nothing runs twice. |

## 4. Security Controls
- **DPAPI At-Rest Encryption:** Self-signed ECDSA P-256 TLS private key (`server.pfx.dpapi`) is encrypted using Windows DPAPI (`DataProtectionScope.CurrentUser`).
- **Certificate Pinning:** QR pairing embeds `CertFingerprintSha256` for client-side TLS pinning.
- **Single-Use QR Pairing:** 32-byte cryptographic `PairingNonce` + 6-digit SAS code with 120-second TTL.
- **Device Revocation:** `POST /api/devices/{deviceId}/revoke` marks the device revoked in SQLite, sends `OnDeviceRevoked`, and immediately aborts active SignalR connections.
- **Allowlist-Only Executors:** No raw shell commands or arbitrary paths are accepted from the network; scripts require `.ps1`/`.cmd`/`.bat` extension and SHA-256 verification.

## 5. Build & Test Commands
```powershell
dotnet restore
dotnet build PersonalDeck.slnx
dotnet test PersonalDeck.slnx --no-build
```
