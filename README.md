# Hummingbird

Hummingbird is a Windows x64 client for VLESS and VMess share links. It includes encrypted local profiles, per-profile split tunneling, a live traffic graph, a latency test, and system tray controls.

## Get started

1. Download the Windows x64 ZIP from the latest release and extract it.
2. Run **Install-Engines.cmd** once from the extracted folder. It downloads pinned official sing-box and Xray releases and checks their SHA-256 hashes. This step needs access to GitHub.
3. Open **Hummingbird.exe** and accept the Windows administrator prompt. The app uses the Microsoft .NET 8 Desktop Runtime (x64) and needs administrator privileges to start the virtual network adapter.
4. Add your own share link under **Saved profiles**. Select a split mode and apps if needed, then click **Connect**.

Closing the window sends Hummingbird to the tray. Right-click the tray icon and choose **Exit** to disconnect and quit.

[Download the .NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)

## Profiles and traffic

Profiles and their settings are stored locally using Windows Data Protection under the current Windows account. In split modes, the Windows resolver uses the tunnel while application connections follow their app rules. The live graph shows routed traffic in Mbps. In Low latency mode, relays that close between samples can leave extra bytes in the estimate.

App discovery covers Windows app registrations, shortcuts, common game libraries and running programs. Independently installed services may require separate selection.

## Build

Build from a Windows machine with the .NET 8 SDK.

    dotnet publish src/LinkTunnel.csproj -c Release

Run Install-Engines.ps1 with the publish folder as Destination and launch the executable there. The installers download the official engines separately from this repository. [sing-box 1.13.14](https://github.com/SagerNet/sing-box/releases/tag/v1.13.14) · [Xray 26.7.11](https://github.com/XTLS/Xray-core/releases/tag/v26.7.11)
