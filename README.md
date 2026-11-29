# Hummingbird

Hummingbird is a Windows x64 client for VLESS and VMess share links. It includes encrypted local profiles, per-profile split tunneling, a live traffic graph, a latency test, and system tray controls.

## Get started

1. Download the **Windows x64 Bundled** ZIP from the latest release and extract it. The ZIP includes sing-box and Xray.
2. Open **Hummingbird.exe** and accept the Windows administrator prompt. The app uses the Microsoft .NET 8 Desktop Runtime (x64) and needs administrator privileges to start the virtual network adapter.
3. Add your own share link under **Saved profiles**. Select a split mode and apps if needed, then click **Connect**.

Closing the window sends Hummingbird to the tray. Right-click the tray icon and choose **Exit** to disconnect and quit.

Choose **فارسی** or **English** in the title area to switch the app language while disconnected. Hummingbird remembers your choice on this Windows account.

[GitHub releases](https://github.com/ebnimaa/hummingbird/releases/latest) · [Download the .NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)

## Profiles and traffic

Profiles and their settings are stored locally using Windows Data Protection under the current Windows account. Use **Edit** to rename a profile or replace its link while keeping its app selection and split mode. A replacement link that is incompatible with Low latency turns that feature off for the profile.

In split modes, the Windows resolver uses the tunnel while application connections follow their app rules. App discovery covers Windows app registrations, shortcuts, common game libraries and running programs. Independently installed services may require separate selection.

The dashboard shows connection time, separate download and upload rates, and traffic totals for the current session. In Low latency mode, relays that close between samples can leave extra bytes in the estimate. The Google test shows the median of successful probes and the failure count over the last six attempts.

## Build

Build from a Windows machine with the .NET 8 SDK.

    dotnet publish src/LinkTunnel.csproj -c Release

Run Install-Engines.ps1 with the publish folder as Destination and launch the executable there. The installers download the official engines separately from this repository. [sing-box 1.13.14](https://github.com/SagerNet/sing-box/releases/tag/v1.13.14) · [Xray 26.7.11](https://github.com/XTLS/Xray-core/releases/tag/v26.7.11)

## License

Hummingbird source code is available under the [MIT License](LICENSE). The bundled engines and their dependencies are distributed under their respective licenses. [Third-party notices](THIRD-PARTY-NOTICES.md)

## Code signing policy

Hummingbird is applying for free code signing through [SignPath.io](https://signpath.io/), with a certificate from the [SignPath Foundation](https://signpath.org/). The repository maintainer is responsible for authoring, reviewing, and approving releases. The signing scope is the Hummingbird application built from this repository. Bundled engines are distributed as supplied by their upstream projects.

## Privacy

Hummingbird stores saved profiles and their settings locally under the current Windows account. During a connection, the engines use the selected proxy server and the configured DNS route. The built-in latency test contacts Google when you start it. Hummingbird has no analytics or crash-reporting service.
