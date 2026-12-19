# PersonalDeck — Build, Deployment & Installation Guide

## 1. Prerequisites
- **Windows Laptops (Office & Personal):** .NET 10 SDK (`10.0.402+`) or .NET 10 Desktop & ASP.NET Core Runtimes.
- **Android Build Machine:** .NET 10 `android` and `maui-windows` workloads + Android SDK (`android-35`/`android-36`) + `adb.exe`.

## 2. Building the Solution
```powershell
dotnet restore PersonalDeck.slnx
dotnet build PersonalDeck.slnx --no-restore
dotnet test PersonalDeck.slnx --no-build
```

## 3. Running `PersonalDeck.Desktop` (Windows Tray Agent + Dashboard)
```powershell
dotnet run --project src\PersonalDeck.Desktop\PersonalDeck.Desktop.csproj -c Release
```
- **Tray Icon:** Appears in the Windows notification area (`Listening :5190 | 0 device(s)`).
- **Web Dashboard:** Open `https://localhost:5190` in your browser on the laptop.
- **QR Pairing:** Right-click the tray icon -> **Pair Android Phone (QR)...** (or open `/devices` in the Web Dashboard).
- **Optional Auto-Start:** Toggle **Start with Windows** in the tray menu.

## 4. Building & Installing `PersonalDeck.Mobile` (Android)
Connect your Android phone with **USB Debugging** enabled, then run:
```powershell
# Optional: forward port 5190 over USB cable
adb reverse tcp:5190 tcp:5190

# Build and deploy to connected Android device
dotnet build src\PersonalDeck.Mobile\PersonalDeck.Mobile.csproj -t:Run -f net10.0-android -c Release
```

## 5. Transport Modes
1. **Wi-Fi LAN:** Ensure TCP `5190` (HTTPS/WSS) and UDP `5191` (discovery) are allowed on Private/Domain Windows Firewall profiles.
2. **USB (`adb reverse`):** Run `adb reverse tcp:5190 tcp:5190` on the laptop; Mobile connects via `wss://127.0.0.1:5190/hubs/deck`.
3. **Private VPN (Tailscale / WireGuard):** `PersonalDeck.Desktop` automatically advertises VPN IPv4 endpoints in QR pairing payloads.
4. **Bluetooth RFCOMM / Hybrid:** Pair the phone and laptop in Windows Bluetooth settings; `BluetoothRfcommHostService` advertises service UUID `d4e5f6a7-8b9c-4d1e-9f2a-112233445566`.

## 6. Optional Standalone `PersonalDeck.Server`
```powershell
dotnet run --project src\PersonalDeck.Server\PersonalDeck.Server.csproj -c Release
```
