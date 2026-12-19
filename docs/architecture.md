# PersonalDeck — Architecture & Implementation Plan

## 1. System Architecture Overview

PersonalDeck uses a **decentralized, zero-cloud, hub-per-laptop topology**:

1. **Each Windows laptop** (Office and Personal) runs an independent instance of **`PersonalDeck.Desktop`**, which hosts an embedded **ASP.NET Core Kestrel + SignalR server** (default port `5190`, configurable via settings) alongside a lightweight Windows system-tray agent, allowlisted OS action engine, and **the hosted Blazor Web Dashboard (`PersonalDeck.Web`)** for normal local usage.
2. **`PersonalDeck.Mobile` (.NET MAUI 10 Android)** maintains **persistent SignalR/WebSocket connections** directly to the selected paired laptop's Windows Agent for button execution (<100ms LAN target), enabling instant execution and zero-reconnect switching between laptops.
3. **`PersonalDeck.Web` (Blazor Web App + PWA)** + **`PersonalDeck.Server` (ASP.NET Core Web API)** provide the drag-and-drop button designer, profile/macro editor, device management, mobile layout preview, and **versioned configuration synchronization** between paired laptops. Normal usage is hosted directly inside `PersonalDeck.Desktop`, with `PersonalDeck.Server` available as an optional standalone host.

```mermaid
flowchart LR
    subgraph Android["Android Phone (PersonalDeck.Mobile - .NET MAUI 10)"]
        UI["60 FPS Deck Grid UI"]
        Cache["Local SQLite + Icon Cache"]
        ConnMgr["Multi-Host SignalR Manager"]
        UI --> Cache
        UI --> ConnMgr
    end

    subgraph Transport["Direct Encrypted Transports (Priority Order)"]
        USB["1. USB: adb reverse localhost:5190"]
        LAN["2. Wi-Fi LAN: wss://<lan-ip>:5190"]
        VPN["3. Private VPN: wss://<vpn-ip>:5190"]
    end

    subgraph Office["Office Laptop (PersonalDeck.Desktop)"]
        K1["Kestrel + SignalR Hub"]
        E1["Allowlisted Action Engine"]
        S1["SQLite + DPAPI Secrets"]
        K1 --> E1
        K1 --> S1
    end

    subgraph Personal["Personal Laptop (PersonalDeck.Desktop)"]
        K2["Kestrel + SignalR Hub"]
        E2["Allowlisted Action Engine"]
        S2["SQLite + DPAPI Secrets"]
        K2 --> E2
        K2 --> S2
    end

    subgraph Web["PersonalDeck.Web (Blazor Web App / PWA)"]
        Designer["Drag-and-Drop Designer & Preview"]
        API["ASP.NET Core Web API"]
        Designer --> API
    end

    ConnMgr <-->|"Persistent MessagePack/WSS"| USB
    ConnMgr <-->|"Persistent MessagePack/WSS"| LAN
    ConnMgr <-->|"Persistent MessagePack/WSS"| VPN

    USB <--> K1
    LAN <--> K1
    VPN <--> K1
    LAN <--> K2
    VPN <--> K2

    API <-->|"HTTPS REST / Sync"| K1
    API <-->|"HTTPS REST / Sync"| K2
```

### Key Architectural Properties
- **Direct 1-hop execution:** Mobile communicates directly with the selected Windows Agent's SignalR Hub—no cloud relay, no central broker bottleneck.
- **Multi-laptop native & versioned sync:** `PersonalDeck.Mobile` holds a dictionary of `HostConnection` objects keyed by `HostId`. Switching from *Office Laptop* to *Personal Laptop* changes the active route pointer in memory (`O(1)`), with zero handshake delay. Paired laptops support **versioned configuration synchronization** (monotonically versioned profile/action bundles with ETag/content-hash conflict detection).
- **Portable configurations:** Profiles, folders, button grids, and action definitions are stored in SQLite and exported/imported as versioned JSON bundles (`personaldeck-config.v1.json`).

---

## 2. Solution & Project Structure

All projects live in the repository root in a single `PersonalDeck.sln` (`.slnx` or `.sln`) with strict Clean Architecture dependency rules:

```text
Personal-Steam-Deck\
├── PersonalDeck.sln
├── Directory.Build.props              # Shared .NET 10, Nullable, ImplicitUsings, Analyzers
├── Directory.Packages.props           # Central Package Management (CPM)
├── src\
│   ├── PersonalDeck.Core\             # net10.0 | Zero external dependencies
│   │   ├── Entities\                  # DeckProfile, DeckFolder, DeckButton, DeckAction, PairedDevice, LaptopHost
│   │   ├── ValueObjects\              # GridSize, ButtonAppearance, ActionTemplateId, TransportEndpoint
│   │   ├── Enums\                     # ActionKind, TransportType, ConnectionState, ExecutionStatus
│   │   └── Interfaces\                # IProfileRepository, IDeviceStore, IActionExecutor, IClock
│   │
│   ├── PersonalDeck.Contracts\        # net10.0 | Wire DTOs & SignalR Hub interfaces
│   │   ├── Hubs\                      # IPersonalDeckHub, IPersonalDeckClient
│   │   ├── Messages\                  # ExecuteButtonRequest, ExecuteButtonAck, ActionResultEvent, HostStatusSnapshot
│   │   ├── Pairing\                   # PairingQrPayload, PairingHandshakeRequest, PairingHandshakeResponse
│   │   ├── Profiles\                  # ProfileBundleDto, SyncProfilesRequest
│   │   └── Serialization\             # System.Text.Json SourceGenerationContext + MessagePack attributes
│   │
│   ├── PersonalDeck.Application\      # net10.0 | Use cases, validation, allowlist, debounce
│   │   ├── Actions\                   # AllowlistValidator, ActionDispatchService, IdempotencyRingBuffer
│   │   ├── Profiles\                  # ProfileService, ConfigPortabilityService, DefaultProfileSeeder
│   │   ├── Pairing\                   # PairingOrchestrator, SasCodeGenerator
│   │   └── Telemetry\                 # LatencyTracker (P50/P95/P99 ring buffer)
│   │
│   ├── PersonalDeck.Infrastructure\   # net10.0 | SQLite, JSON, mDNS discovery, Crypto
│   │   ├── Persistence\               # SqliteConnectionFactory, SqliteProfileRepository, SqliteDeviceRepository, Migrations
│   │   ├── Discovery\                 # MdnsHostAdvertiser, MdnsHostBrowser
│   │   ├── Security\                  # Ed25519TokenService, TlsCertificateManager, CertFingerprintHelper
│   │   └── Portability\               # JsonConfigSerializer
│   │
│   ├── PersonalDeck.Desktop\          # net10.0-windows | Tray Agent + Embedded Kestrel/SignalR + OS Executors
│   │   ├── Host\                      # Program.cs (Kestrel + SignalR + Worker), TrayApplicationContext
│   │   ├── Hubs\                      # PersonalDeckHub.cs
│   │   ├── Api\                       # Local REST endpoints (Pairing, Profiles, Devices, Health)
│   │   ├── Executors\                 # Win32SendInputExecutor, AppLaunchExecutor, AllowlistedScriptExecutor, AudioControlExecutor
│   │   ├── Security\                  # DpapiSecretProtector, DeviceAuthMiddleware
│   │   └── UI\                        # TrayMenu, PairingQrWindow, AllowlistEditorForm
│   │
│   ├── PersonalDeck.Mobile\           # net10.0-android | .NET MAUI 10 Android App
│   │   ├── Services\                  # MultiHostSignalRManager, EndpointSelector, LocalCacheService, QrPairingService
│   │   ├── ViewModels\                # DeckViewModel, HostSwitcherViewModel, PairingViewModel, SettingsViewModel
│   │   ├── Views\                     # DeckPage.xaml, HostsPage.xaml, PairingPage.xaml
│   │   └── Controls\                  # FastDeckGrid (optimized 60 FPS button grid)
│   │
│   ├── PersonalDeck.Server\           # net10.0 | Standalone/Hosted ASP.NET Core Web API (for Web Dashboard)
│   │   ├── Controllers\               # ProfilesController, DevicesController, DiscoveryController
│   │   └── Services\                  # HostProxySyncService
│   │
│   └── PersonalDeck.Web\              # net10.0 | Blazor Web App + PWA
│       ├── Components\
│       │   ├── Designer\              # Drag-and-drop GridDesigner, ButtonInspector, MobilePreviewFrame
│       │   ├── Profiles\              # ProfileManager, MacroEditor, ImportExportPanel
│       │   └── Devices\               # PairedDevicesPanel, QrPairingModal
│       └── wwwroot\                   # manifest.json, service-worker.js (PWA)
│
├── tests\
│   ├── PersonalDeck.Core.Tests\
│   ├── PersonalDeck.Application.Tests\
│   ├── PersonalDeck.Infrastructure.Tests\
│   └── PersonalDeck.Desktop.IntegrationTests\
│
└── docs\
    ├── architecture.md
    ├── build-and-install.md
    └── security-model.md
```

### Dependency Direction
- `PersonalDeck.Core` → *(no project references)*
- `PersonalDeck.Contracts` → *(no project references, or only primitive/MessagePack attributes)*
- `PersonalDeck.Application` → `Core`, `Contracts`
- `PersonalDeck.Infrastructure` → `Core`, `Contracts`, `Application`
- `PersonalDeck.Desktop`, `PersonalDeck.Mobile`, `PersonalDeck.Server` → `Core`, `Contracts`, `Application`, `Infrastructure`
- `PersonalDeck.Web` → `Core`, `Contracts`, `Application` (communicates with `PersonalDeck.Server` / `PersonalDeck.Desktop` via HTTP/SignalR)

---

## 3. Architecture Decision Records (ADRs)

### ADR-001: Decentralized Embedded Kestrel + SignalR in `PersonalDeck.Desktop`
- **Context:** The user has two independent Windows laptops (office and personal), requires <100ms LAN latency, and wants zero mandatory cloud dependencies.
- **Decision:** Embed ASP.NET Core Kestrel + SignalR directly inside `PersonalDeck.Desktop` on each laptop. `PersonalDeck.Server` + `PersonalDeck.Web` can run locally or connect to any paired desktop agent for configuration/management.
- **Consequences:**
  - *Pros:* 1-hop LAN/USB/VPN communication (~2–15ms), zero central point of failure, works offline on office/home networks.
  - *Cons:* Each laptop manages its own paired-device list and local SQLite DB (mitigated by JSON profile export/import and Web Dashboard sync).

### ADR-002: SignalR with MessagePack over Persistent WebSockets
- **Context:** Button presses must feel instantaneous (<100ms) and support rapid presses without connection overhead.
- **Decision:** Use SignalR over persistent WebSockets (`HttpTransportType.WebSockets`) with **MessagePack binary serialization** (`AddMessagePackProtocol()`) as primary protocol and source-generated `System.Text.Json` as fallback.
- **Consequences:**
  - *Pros:* Typical action frame is ~45–90 bytes; no HTTP header overhead per press; built-in keep-alive and automatic reconnect hooks.
  - *Cons:* Requires matching contract versions between Mobile and Desktop (mitigated by `ProtocolVersion` in `PersonalDeck.Contracts` and handshake version check).

### ADR-003: Strict Allowlisted Action Engine (Zero Arbitrary Shell)
- **Context:** Exposing remote execution over Wi-Fi/VPN to a laptop—especially an office laptop—carries high security risk if compromised.
- **Decision:** `PersonalDeck.Desktop` never accepts raw shell strings, paths, or arbitrary keystrokes from the network. Instead, Mobile sends an **`ActionId` (and optional validated typed parameters)**. Desktop looks up the `ActionId` in its locally-stored, user-approved **`AllowlistCatalog`** (e.g., `teams.toggle_mute`, `app.launch.vscode`, `git.status`, `docker.compose.up`) and executes only pre-registered handlers.
- **Consequences:**
  - *Pros:* Even a compromised mobile token cannot execute arbitrary commands (`rm -rf`, `powershell -enc`, etc.).
  - *Cons:* New custom scripts/apps must be registered/approved locally on the Desktop Agent (or signed/approved via local Desktop UI) before Mobile can trigger them.

### ADR-004: QR Code Pairing with TLS Certificate Pinning & Asymmetric Device Tokens
- **Context:** Self-signed LAN HTTPS certificates trigger browser/mobile trust errors, while plain HTTP exposes tokens on shared Wi-Fi.
- **Decision:** Each `PersonalDeck.Desktop` generates a local ECDSA P-256 self-signed TLS certificate on first run (stored in Windows Certificate Store / DPAPI). The QR code embeds the **SHA-256 certificate fingerprint** (`certFp`) alongside a short-lived `pairingNonce` (120s TTL). `PersonalDeck.Mobile` pins `certFp` per `HostId` during TLS validation and exchanges its own ECDSA P-256 public key for a signed `DeviceToken`.
- **Consequences:**
  - *Pros:* Full TLS encryption + MITM protection on any Wi-Fi without external CAs or paid certificates.
  - *Cons:* Requires `HttpClientHandler.ServerCertificateCustomValidationCallback` / SignalR `HttpMessageHandlerFactory` pinning on Mobile.

### ADR-005: SQLite (`Microsoft.Data.Sqlite`) + Versioned JSON Config
- **Context:** Need fast local caching on Android, minimal RAM on Windows Desktop Agent, and portable/exportable configurations.
- **Decision:** Use `Microsoft.Data.Sqlite` with lightweight repositories (no heavy EF Core runtime overhead in Desktop/Mobile hot paths) and `System.Text.Json` source-generated serialization for `.json` profile export/import.
- **Consequences:**
  - *Pros:* Sub-millisecond local reads, tiny memory footprint, deterministic schema migrations, human-readable portable JSON exports.
  - *Cons:* Hand-written parameterized SQL queries (mitigated by clean repository unit tests).

### ADR-006: Multi-Transport Endpoint Priority (`USB` → `LAN` → `Hybrid Wi-Fi+BT` → `Bluetooth` → `VPN`)
- **Context:** User wants Wi-Fi, USB where practical, Bluetooth / hybrid Wi-Fi + Bluetooth fallback, and optional private VPN for remote access.
- **Decision:** Each `LaptopHost` stores an ordered list of endpoints via the platform-agnostic `ITransportChannel` and `ITransportSelector` abstractions:
  1. `Usb`: `wss://127.0.0.1:5190` (tunneled via `adb reverse tcp:5190 tcp:5190`)
  2. `LanWifi`: `wss://<lan-ip>:5190` (discovered via mDNS `_personaldeck._tcp` or QR IP)
  3. `HybridWifiBluetooth`: Wi-Fi + Bluetooth control/discovery fallback
  4. `Bluetooth`: `bt://<bt-addr>/hubs/deck`
  5. `PrivateVpn`: `wss://<tailscale-or-wireguard-ip>:5190`
  The Mobile connection manager probes/connects in priority order and automatically fails over on network changes.

### ADR-007: Lightweight Windows Tray Host (`net10.0-windows` Worker + `NotifyIcon`)
- **Context:** Desktop Agent must run continuously on office and personal laptops with minimal CPU/RAM.
- **Decision:** Build `PersonalDeck.Desktop` as a `net10.0-windows` WinForms-enabled `HostApplicationBuilder` (`UseWindowsForms` only for `NotifyIcon` and minimal pairing/allowlist dialogs—no heavy WebView2 or WinUI3 shell).
- **Consequences:**
  - *Pros:* Idle RAM ~30–45 MB, <0.1% CPU, native tray icon, clean Windows shutdown/sleep handling.

---

## 4. Real-Time Communication Protocol

### 4.1 Transport & Endpoints
- **SignalR Hub Route:** `/hubs/deck`
- **Transport:** WebSockets only (`HttpTransportType.WebSockets`), `SkipNegotiation = true` for direct LAN/USB connections (saves 1 RTT on connect).
- **Serialization:** MessagePack (`[MessagePackObject]`) with integer keys (`[Key(0)]`, `[Key(1)]`, ...) for minimal payload size.
- **Authentication:** `Authorization: Bearer <DeviceToken>` header during WebSocket upgrade, validated against the host's SQLite `PairedDevices` table + revocation list.

### 4.2 Hub & Client Contracts (`PersonalDeck.Contracts`)

```csharp
public interface IPersonalDeckHub
{
    // Hot path: < 100ms target
    ValueTask<ExecuteButtonAck> ExecuteButtonAsync(ExecuteButtonRequest request);

    // Sync & status
    ValueTask<HostStatusSnapshot> GetHostStatusAsync();
    ValueTask<ProfileSyncPayload> GetProfilesIfChangedAsync(string? currentETag);
    ValueTask PingAsync(long clientTimestampTicks);
}

public interface IPersonalDeckClient
{
    Task OnActionCompleted(ActionResultEvent result);
    Task OnHostStatusChanged(HostStatusSnapshot status);
    Task OnProfilesUpdated(ProfileSyncPayload payload);
    Task OnPong(long clientTimestampTicks, long serverTimestampTicks);
    Task OnDeviceRevoked(string reason);
}
```

### 4.3 Core Message Payloads

| Message | Key Fields | Approx Size | Purpose |
| :--- | :--- | :--- | :--- |
| `ExecuteButtonRequest` | `CommandId` (Guid/ULID), `ButtonId` (string), `ActionId` (string), `ClientSentUtcTicks` (long) | ~65 bytes | Trigger allowlisted action |
| `ExecuteButtonAck` | `CommandId`, `Accepted` (bool), `RejectReason` (enum), `ServerReceivedUtcTicks` | ~40 bytes | Immediate hub receipt (<5ms) |
| `ActionResultEvent` | `CommandId`, `Status` (`Succeeded`/`Failed`/`Debounced`), `DurationMs`, `Message` | ~55 bytes | Async completion feedback |
| `HostStatusSnapshot` | `HostId`, `HostName`, `ActiveWindowTitle`, `ActiveProcessName`, `IsMuted`, `BatteryPercent` | ~120 bytes | Live context & status |
| `PairingQrPayload` | `HostId`, `HostName`, `Endpoints[]`, `CertFingerprintSha256`, `PairingNonce`, `ExpiresUtc` | ~260 bytes (JSON in QR) | Secure phone pairing |

### 4.4 Latency & Duplicate-Press Guarantees
1. **Client Debounce:** Button tap checks `LastPressedUtc` per `ButtonId` (default 120ms cooldown, configurable per button, e.g., 30ms for volume +/-).
2. **Immediate Ack + Async Execution:** `ExecuteButtonAsync` validates `DeviceToken`, checks `AllowlistCatalog` (O(1) `FrozenDictionary`), checks `IdempotencyRingBuffer` (last 256 `CommandId`s), enqueues work to a bounded `Channel<ActionWorkItem>`, and returns `ExecuteButtonAck` immediately without waiting for `Process.Start` or `SendInput`.
3. **End-to-End Telemetry:** Every press records `t0` (mobile tap) → `t1` (hub receive) → `t2` (executor start) → `t3` (executor end) → `t4` (mobile ack) → `t5` (mobile receives `ActionResultEvent` completion). **P50/P95/P99 latency is measured and reported for both hub acknowledgement AND actual end-to-end action completion.**

---

## 5. Security Architecture

1. **Allowlist-Only Execution:**
   - Action types are strictly bounded:
     - `KeyboardShortcut` (validated Win32 `VirtualKey` + modifiers `Ctrl`/`Alt`/`Shift`/`Win` via `SendInput`)
     - `LaunchApp` (exact executable path registered in local allowlist, e.g., `code.exe`, `devenv.exe`, optional fixed working directory)
     - `RunAllowlistedScript` (local `.ps1`/`.cmd` script whose path and optional SHA-256 hash are registered in the local allowlist—never inline script strings from the network)
     - `SystemControl` (built-in safe handlers: `VolumeUp`, `VolumeDown`, `VolumeMute`, `MediaPlayPause`, `ScreenshotRegion`, `LockScreen`)
     - `MultiStepMacro` (sequence of allowlisted `ActionId`s with bounded delays ≤ 5000ms)
2. **QR Pairing Flow:**
   - Desktop generates `PairingNonce` (32 random bytes, 120s TTL, single-use).
   - Mobile scans QR, connects over TLS pinning `CertFingerprintSha256`, sends `DeviceId`, `DeviceName`, `DevicePublicKey`, and `PairingNonce`.
   - Desktop displays a 6-digit confirmation / tray approval prompt (optional auto-approve toggle for rapid setup), issues `DeviceToken`, and stores `PairedDevice` in SQLite (secrets encrypted with Windows **DPAPI** `ProtectedData.Protect`).
3. **Revocation & Isolation:**
   - Revoking a phone in `PersonalDeck.Desktop` or `PersonalDeck.Web` immediately marks the device revoked in SQLite and calls `Context.Abort()` on its active SignalR connection.
   - Office laptop and personal laptop maintain separate keys, certificates, and allowlists.

---

## 6. Initial Profiles Specification

Seeded automatically on first run (and editable/exportable via `PersonalDeck.Web`):

| Profile | Buttons / Actions |
| :--- | :--- |
| **Microsoft Teams** | Toggle Mute (`Ctrl+Shift+M`), Toggle Camera (`Ctrl+Shift+O`), Raise Hand (`Ctrl+Shift+K`), Share Screen (`Ctrl+Shift+E`), Leave Call (`Ctrl+Shift+H`) |
| **Development** | Launch Visual Studio, Launch VS Code, Launch Claude Code (terminal profile), Launch Antigravity |
| **Git / GitHub** | `git status`, `git pull`, `git commit` (opens prompt/staged template), `git push` (allowlisted scripts in repo/workspace) |
| **Docker** | `docker compose up -d`, `docker compose down`, `docker compose logs -f`, `docker compose restart` |
| **My Project** | Open a project folder/IDE, `dotnet build`, `dotnet test` |
| **Web API** | Open a local API, its Swagger UI and a dashboard |
| **Windows** | Screenshot (`Win+Shift+S`), Volume Up, Volume Down, Mute, Media Play/Pause, Lock Screen |

---

## 7. Phased Implementation Plan

> [!IMPORTANT]
> Implementation will proceed incrementally **only after your review and approval of this architecture**. Every phase ends with automated tests and verification.

### Phase 0: Solution Scaffolding & Tooling Baseline
- Create `PersonalDeck.sln`, `Directory.Build.props`, and `Directory.Packages.props` targeting `.NET 10`.
- Verify/locate Android SDK & `adb.exe` on Windows for physical device deployment and USB `adb reverse` testing.
- Initialize `graphify` knowledge graph once the initial project structure is in place.

### Phase 1: Shared Libraries (`Core`, `Contracts`, `Application`, `Infrastructure`)
- Implement domain entities, value objects, interfaces, and allowlist models in `PersonalDeck.Core`.
- Define SignalR Hub/Client contracts and MessagePack + `System.Text.Json` source-generated DTOs in `PersonalDeck.Contracts`.
- Implement `AllowlistValidator`, `IdempotencyRingBuffer`, `ActionDispatchService`, `ProfileService`, `ConfigPortabilityService`, and `LatencyTracker` in `PersonalDeck.Application`.
- Implement SQLite repositories (`Microsoft.Data.Sqlite`), migrations, JSON import/export, TLS cert generation/pinning helpers, and mDNS discovery in `PersonalDeck.Infrastructure`.
- **Verification:** Unit tests for allowlist enforcement, idempotency ring buffer, JSON round-trip portability, and SQLite persistence.

### Phase 2: `PersonalDeck.Desktop` (Windows Tray Agent + Embedded Server)
- Build `net10.0-windows` host with Kestrel + SignalR Hub (`/hubs/deck`) + REST API (`/api/*`).
- Implement Win32 `SendInput` keyboard/media/volume executor, `AppLaunchExecutor`, and `AllowlistedScriptExecutor` with bounded `Channel` async dispatch.
- Implement QR Pairing window, DPAPI-protected device store, and lightweight Tray UI (`NotifyIcon` with status, pairing QR, open Web UI, revoke devices, exit).
- **Verification:** Integration tests using `WebApplicationFactory` / real SignalR client verifying pairing, token auth, allowlist rejection of unknown actions, and P95 hub ack latency.

### Phase 3: `PersonalDeck.Mobile` (.NET MAUI 10 Android App)
- Implement `MultiHostSignalRManager` (persistent WebSockets, `USB -> LAN -> VPN` endpoint failover, `ConnectivityManager` instant reconnect).
- Implement local SQLite + icon cache so profile/folder navigation is 100% local and instantaneous.
- Build 60 FPS `FastDeckGrid` with compiled `x:DataType` bindings, client-side debounce, haptic feedback, live host switcher, and QR code scanner for pairing.
- **Verification:** Deploy to Android device (over USB `adb reverse` and LAN Wi-Fi), test multi-laptop switching, measure end-to-end tap-to-ack latency.

### Phase 4: `PersonalDeck.Web` & `PersonalDeck.Server` (Blazor Web App + PWA)
- Build Blazor Web App + PWA manifest/service worker.
- Implement drag-and-drop grid designer, mobile layout preview, profile/folder/macro editor, paired devices manager, and JSON import/export.
- **Verification:** End-to-end profile creation in Web UI → sync to Desktop Agent → instant render & execution on Mobile.

### Phase 5: Initial Profiles, Performance Profiling & Documentation
- Seed all 7 initial profiles (Teams, Development, Git/GitHub, Docker, My Project, Web API, Windows).
- Run latency benchmark suite (100+ rapid presses over USB and Wi-Fi) and verify P95 < 100ms, Desktop idle RAM/CPU, and Android 60 FPS rendering.
- Write `docs/build-and-install.md` (Windows Desktop Agent startup/tray install, Android APK build/install, USB `adb reverse`, Tailscale/WireGuard VPN setup).

---

## Approved Amendments Summary
1. Port `5190` used by default, configurable through settings.
2. `PersonalDeck.Web` (Blazor Web Dashboard) hosted inside `PersonalDeck.Desktop` for normal local usage; `PersonalDeck.Server` standalone hosting kept optional.
3. `PersonalDeck.Mobile` communicates directly with the selected Windows Agent for button execution.
4. Versioned configuration synchronization implemented between paired laptops.
5. Persistent connections, local caching, asynchronous execution, and minimal resource consumption prioritized.
6. P50/P95/P99 latency measured including actual action completion (`t0` → `t5`), not just acknowledgement.
7. Android SDK, MAUI workload, and ADB verified before starting Android implementation (Phase 3).

---

## Implementation Status
- **Phase 0 (Complete):** Solution scaffolding (`PersonalDeck.slnx`), Central Package Management, `.NET 10` + MAUI Android + ADB verification.
- **Phase 1 (Complete):** `PersonalDeck.Core`, `PersonalDeck.Contracts`, `PersonalDeck.Application`, `PersonalDeck.Infrastructure`, and unit/architecture/security tests implemented and verified.
- **Phase 2 (Complete):** `PersonalDeck.Desktop` Windows Tray Agent, embedded Kestrel + MessagePack SignalR (`/hubs/deck`), DPAPI secret protection, QR pairing, allowlisted Windows executors (`SendInput`, `SystemControl`, `LaunchApp`, `RunAllowlistedScript`, `MultiStepMacro`), bounded `ActionExecutionChannel` + `ActionExecutionWorker`, LAN UDP discovery beacon, and unit/integration/security/latency tests implemented and verified.
- **Phase 3 (Complete):** `PersonalDeck.Mobile` (.NET MAUI 10 Android) 60 FPS Deck Grid UI, `MultiHostSignalRManager` (persistent WebSockets + MessagePack, O(1) active-host switching), `QrPairingService` + `PinnedTlsHandlerFactory` + Android Keystore `MauiSecureTokenVault`, `MobileProfileCacheService` (SQLite + in-memory hot cache + ETag sync), and `PersonalDeck.Mobile.Tests` implemented and verified. Physical Android device verification pending device attachment via ADB/Wi-Fi.
- **Phase 4 (Complete):** `PersonalDeck.Web` (Blazor InteractiveServer + PWA, Dark/Light themes, Drag-and-Drop Designer + Mobile Preview, Actions/Macros Manager, Devices/QR Pairing, Versioned Sync/Import/Export) hosted inside `PersonalDeck.Desktop` (normal mode with `LocalAdminOrDevice` policy + Antiforgery) and `PersonalDeck.Server` (optional standalone host), verified via integration and security tests.
- **Phase 5 (Complete):** Idempotent `DefaultProfileSeeder` (all 7 initial profiles), `BluetoothRfcommHostService` + `BluetoothRfcommTransportChannel` + `RfcommFrameCodec` (MessagePack over length-prefixed RFCOMM), Wi-Fi/Bluetooth failover inside `HostConnectionSession`, and full solution verification.

---

## Bluetooth & Hybrid Transport Feasibility Findings (Phase 2)
- **Bluetooth RFCOMM (SPP / Custom UUID):** Technically feasible between Windows (`Windows.Devices.Bluetooth.Rfcomm` or `32feet.NET`) and Android (`BluetoothSocket`), providing a raw stream (~15–40ms typical latency). Requires OS-level Bluetooth pairing, Android `BLUETOOTH_CONNECT` runtime permission (API 31+), and a custom SignalR `ConnectionContext` stream adapter (SignalR does not run over RFCOMM out of the box).
- **BLE GATT:** Unsuitable for general SignalR/MessagePack framing due to 20–512 byte MTU limits and request/response overhead.
- **Current Status:** `TransportKind` (`Usb`, `LanWifi`, `HybridWifiBluetooth`, `Bluetooth`, `PrivateVpn`) and `ITransportSelector` are implemented in `Core`/`Application`. `LanWifi`, `Usb` (`127.0.0.1` via `adb reverse`), and `PrivateVpn` are supported in Phase 2 Kestrel/SignalR; `Bluetooth` and `HybridWifiBluetooth` remain abstracted until an Android-side RFCOMM PoC in Phase 3.
