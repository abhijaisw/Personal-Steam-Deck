# PersonalDeck

Turn your Android phone into a stream-deck-style control pad for your Windows laptop.
Tap a button on the phone and the laptop runs it: mute in Teams, open your IDE, run a
script, control music, move the mouse, and more.

Everything stays on your own devices. There is no cloud service and no account: the phone
talks straight to the laptop over Wi-Fi, USB or Bluetooth, encrypted with a certificate the
phone checks on every connection.

> Built for personal use. Free and open source under the [MIT License](LICENSE).

<p align="center">
  <img src="docs/images/deck-light.png" alt="Deck tab in light mode: Microsoft Teams buttons with icons" width="240">
  <img src="docs/images/deck-dark.png" alt="Deck tab in dark mode" width="240">
  <img src="docs/images/deck-edit.png" alt="Edit mode: pencil on each button and plus tiles on empty spots" width="240">
</p>

## What you get

The phone app has five tabs:

| Tab | What it does |
| :--- | :--- |
| **Deck** | Grids of buttons with icons, grouped into profiles (Teams, Development, Git, Docker, Windows controls, ...). Folders, colours, a short vibration on each press, and a landscape layout. Tap **Edit** to add, change or remove buttons right on the phone. |
| **Trackpad** | Use the phone as a touchpad and keyboard: move, click, scroll, drag, type text, send shortcuts (Alt+Tab, Win+D, Ctrl+C, ...). Copy the clipboard in either direction. |
| **Monitor** | Live CPU, GPU, memory, network and disk use, plus the busiest apps. Lock, sleep, restart or shut down the laptop. |
| **Media** | What is playing, play/pause/next/previous, volume, mute speakers and microphone. |
| **Laptops** | Pair several laptops (for example work and home) and switch between them instantly. **Wake** a sleeping laptop (Wake-on-LAN; most laptops only wake this way over a network cable). |

The phone follows its light or dark theme and works in portrait and landscape. Any button can
be pinned to the phone's home screen (**Edit** → button → **Add to home screen**), so one tap on
the home screen runs it without opening the deck first.

On the laptop, a small tray app hosts the connection, a web dashboard for editing buttons
and profiles (`https://localhost:5190`), and the QR code for pairing.

## How it connects

| Connection | How |
| :--- | :--- |
| **Wi-Fi** | Phone and laptop on the same network. The phone finds the laptop automatically. |
| **USB** | `adb reverse tcp:5190 tcp:5190`, no network needed. |
| **Bluetooth** | Pair the phone in Windows Bluetooth settings. Deck buttons work over Bluetooth alone. |
| **Wi-Fi + Bluetooth** | Both at once: presses go over Wi-Fi and fall back to Bluetooth, and a press never runs twice. |
| **VPN** | Tailscale or WireGuard addresses are added to the pairing QR automatically. |

Trackpad, Monitor and Media need Wi-Fi, USB or VPN; Bluetooth carries deck buttons only.

## Requirements

- **Laptop:** Windows 10 or 11 (x64). Nothing else to install when you use the download.
- **Phone:** Android 5.0 or newer.
- **Only to build from source:** the [.NET 10 SDK](https://dotnet.microsoft.com/download), the
  `maui-android` workload (`dotnet workload install maui-android`) and the Android SDK with `adb`.

## Quick start

### 1. Run the laptop app

Download `PersonalDeck-laptop-<version>-win-x64.zip` from the
[latest release](https://github.com/abhijaisw/Personal-Steam-Deck/releases/latest), unzip it
anywhere and run `PersonalDeck.Desktop.exe`. It includes .NET, so nothing else is needed.

From source instead:

```powershell
git clone https://github.com/abhijaisw/Personal-Steam-Deck.git
cd Personal-Steam-Deck
dotnet run --project src\PersonalDeck.Desktop\PersonalDeck.Desktop.csproj -c Release
```

A PersonalDeck icon appears in the Windows tray. The first time, allow it through Windows
Firewall on **Private** networks (TCP 5190 for the connection, UDP 5191 for discovery).

### 2. Install the phone app

Open the [latest release](https://github.com/abhijaisw/Personal-Steam-Deck/releases/latest) on
the phone, download `PersonalDeck-phone-<version>.apk` and open it. Android asks once to allow
installs from your browser.

From source instead: turn on **USB debugging** on the phone, connect it by USB, then:

```powershell
dotnet build src\PersonalDeck.Mobile\PersonalDeck.Mobile.csproj -f net10.0-android -c Release -t:Run
```

### 3. Pair

1. On the laptop, right-click the tray icon and choose **Pair Android Phone (QR)**.
2. On the phone, open the **Laptops** tab, tap **Pair new laptop** and scan the code.
3. Check that the 6-digit code matches on both screens and tap **Confirm & Pair**.

The Deck tab now shows your buttons. Repeat for every laptop you want to control.

### 4. Allow remote control (optional)

The trackpad, keyboard, clipboard and power buttons are **off by default**. To use them,
right-click the tray icon and tick **Allow remote control from phones**. Untick it at any time.
Monitor, Media and Deck buttons work without it.

## Make it yours

- **Edit buttons and profiles** in the dashboard at `https://localhost:5190` (Designer page).
  Your browser will warn about the self-signed certificate; that is expected for a local app.
- **Edit buttons on the phone:** tap **Edit** on the Deck tab, then a button to change its
  label, action, icon and colour, or a **+** tile to add one.
- **Use the example scripts:** the starter profiles (My Project, Web API, Git, Docker) run the
  scripts in [`scripts/`](scripts). Run `scripts\install-examples.ps1` (in the zip too) to copy
  them to `C:\PersonalDeck\Scripts\`, set your project folder and URLs in `settings.json` there,
  then press **Enable** next to each one on the dashboard's Actions page.
- **Run your own scripts:** put `.ps1`, `.cmd` or `.bat` files in `C:\PersonalDeck\Scripts\`
  and add them on the Actions page. Only scripts you allowlist can run, and **Enable** records
  the file's SHA-256 hash, so a script that changes afterwards will not run until you enable it
  again. The phone can never send a raw command or a path.
- **Settings** such as the port live in `src/PersonalDeck.Desktop/appsettings.json`
  (see [docs/windows-agent-setup.md](docs/windows-agent-setup.md)).

## Security

- The connection uses TLS with a self-signed certificate. The phone pins the certificate's
  fingerprint from the QR code, so another machine can't pretend to be your laptop.
- Pairing codes are single-use and expire after two minutes.
- Each phone gets its own device token. Revoke a phone from the dashboard and it is
  disconnected immediately.
- The certificate's private key and stored secrets are encrypted with Windows DPAPI.
- Remote control (mouse, keyboard, clipboard, power) stays off until you turn it on.

Only pair phones you own, and only run the agent on networks you trust.

## Project layout

```
src/
  PersonalDeck.Core            Domain types
  PersonalDeck.Contracts       Messages shared by phone and laptop (MessagePack)
  PersonalDeck.Application     Pairing, profiles, action rules
  PersonalDeck.Infrastructure  SQLite storage, TLS certificates, Bluetooth framing
  PersonalDeck.Desktop         Windows tray agent: SignalR hub, Bluetooth host, PC control
  PersonalDeck.Web             Blazor dashboard (hosted by the desktop agent)
  PersonalDeck.Server          Optional standalone dashboard host
  PersonalDeck.Mobile          .NET MAUI Android app
tests/                         xUnit tests for every layer
scripts/                       Example scripts for the starter buttons
docs/                          Architecture, setup and build guides
```

## Build and test

```powershell
dotnet build PersonalDeck.slnx
dotnet test PersonalDeck.slnx
```

More detail: [docs/build-and-install.md](docs/build-and-install.md) and
[docs/architecture.md](docs/architecture.md).

## Contributing

Issues and pull requests are welcome. Please keep changes small, add a test for new logic,
and run `dotnet test` before opening a pull request.

## License

[MIT](LICENSE). Use it, change it, share it.
