# Contributing to PersonalDeck

Thanks for helping. Bug reports, ideas and pull requests are all welcome.

## Reporting a bug

Open an issue with the **Bug report** form. The most useful details are:

- what you did, what you expected, and what happened instead
- Windows version, phone model and Android version
- how the phone was connected (Wi-Fi, USB, Bluetooth, VPN)
- the agent's console output or the error the phone showed

**Security problems:** please don't open a public issue. See [SECURITY.md](SECURITY.md).

## Setting up

You need Windows 10/11, the [.NET 10 SDK](https://dotnet.microsoft.com/download) and, for the phone app, the
`maui-android` workload (`dotnet workload install maui-android`) plus the Android SDK.

```powershell
dotnet build PersonalDeck.slnx
dotnet test PersonalDeck.slnx
dotnet run --project src\PersonalDeck.Desktop\PersonalDeck.Desktop.csproj
dotnet build src\PersonalDeck.Mobile\PersonalDeck.Mobile.csproj -f net10.0-android -t:Run
```

[docs/architecture.md](docs/architecture.md) explains how the pieces fit, and its *Where to Start Reading* section
lists the four files to read first.

## Pull requests

- **Keep it small.** One change per pull request is much easier to review.
- **Add a test for new logic.** Tests live in `tests/`, one project per layer. Integration tests in
  `PersonalDeck.Desktop.IntegrationTests` talk to a real hub, so they're the best place to test anything the phone calls.
- **Run `dotnet test` before you push.** The CI check runs the same thing.
- **Keep the safety rules.** The phone must never be able to send the laptop a raw command, a file path or a script.
  New phone features reuse allowlisted actions or go through a validated hub method, and anything that controls the PC
  directly must check `RemoteControlGate`.
- **UI changes:** follow the tokens and styles in `src/PersonalDeck.Mobile/Resources/Styles/Theme.xaml`, and check
  light mode, dark mode, portrait and landscape.

By contributing you agree that your contribution is licensed under the [MIT License](LICENSE).

## Releases (maintainers)

Pushing a tag such as `v1.2.0` runs `.github/workflows/release.yml`. It tests everything, builds a self-contained laptop zip (scripts included) and a signed phone APK, and attaches both to a GitHub Release.

The APK needs a signing key, set up once. Keep the keystore file and its passwords backed up outside the repo: if they are lost, phones cannot update to new versions and everyone has to uninstall and re-pair.

```powershell
# keytool ships with the JDK that the Android tooling installs
keytool -genkeypair -v -keystore personaldeck.keystore -alias personaldeck -keyalg RSA -keysize 2048 -validity 10000
[Convert]::ToBase64String([IO.File]::ReadAllBytes("personaldeck.keystore")) | Set-Clipboard
```

Then add four repository secrets (Settings → Secrets and variables → Actions):

| Secret | Value |
|---|---|
| `ANDROID_KEYSTORE_BASE64` | the clipboard contents from above |
| `ANDROID_KEYSTORE_PASSWORD` | the keystore password |
| `ANDROID_KEY_ALIAS` | `personaldeck` |
| `ANDROID_KEY_PASSWORD` | the key password (same as the keystore password unless you chose another) |
