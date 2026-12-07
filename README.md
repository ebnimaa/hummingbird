# Hummingbird

Hummingbird is a Windows x64 client for VLESS and VMess share links. It includes encrypted local profiles, per-profile split tunneling, a live traffic graph, a latency test, and system tray controls.

## Get started

Hummingbird is currently unsigned. Download it only from the official GitHub release below, verify the published SHA-256 checksum when possible, and do not approve a Windows administrator or SmartScreen prompt for a file from another source.

1. Download the **Windows x64 Bundled** ZIP from the latest release and extract it. The ZIP includes sing-box and Xray.
2. Open **Hummingbird.exe** and accept the Windows administrator prompt. The bundled build includes the .NET 8 runtime and needs administrator privileges to start the virtual network adapter.
3. Add your own share link under **Saved profiles**. Select a split mode and apps if needed, then click **Connect**.

Closing the window sends Hummingbird to the tray. Right-click the tray icon and choose **Exit** to disconnect and quit.

Choose **فارسی** or **English** in the title area to switch the app language while disconnected. Hummingbird remembers your choice on this Windows account.

Open **Subscriptions** to import a plain-text or Base64 feed of VLESS and VMess links. Choose a saved subscription and **Refresh** to update its profiles. Subscription URLs are stored with your encrypted profiles. Use HTTPS when your provider offers it.

[GitHub releases](https://github.com/ebnimaa/hummingbird/releases/latest) · [Download the .NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)

Choose **App menu → Check for updates** to compare the installed version with the official GitHub release. Hummingbird checks that the ZIP matches the published GitHub file, asks before disconnecting an active tunnel, then installs and restarts automatically. This confirms consistency with the official GitHub release and the repository publishing account; it is not a substitute for a trusted code-signing signature. The updater keeps saved profiles in Windows Local AppData and restores the previous installation if the update fails. For a manual ZIP install, exit the old app before replacing its files; that instruction does not apply to the in-app updater.

For controlled customer distribution, use the [customer beta checklist](docs/CUSTOMER-BETA.md). Current releases are unsigned, so distribute the GitHub release checksum and disclose possible SmartScreen or antivirus reputation warnings.

## Profiles and traffic


On **Routing**, the **Gemini over WARP uses IPv6 only** option is saved per profile. Turn it off to allow both IPv4 and IPv6 through WARP. Changing it while connected with WARP enabled reconnects the tunnel.

TCP REALITY links with VLESS ML-KEM/X25519 encryption or a REALITY ML-DSA-65 verifier automatically use the bundled Xray engine. App routing still runs through sing-box.

Profiles and their settings are stored locally using Windows Data Protection under the current Windows account. Use **Edit** to rename a profile or replace its link while keeping its app selection and split mode. A replacement link that is incompatible with Low latency turns that feature off for the profile.

In split modes, the Windows resolver uses the tunnel while application connections follow their app rules. App discovery covers Windows app registrations, shortcuts, common game libraries and running programs. Independently installed services may require separate selection.

## WARP for AI sites and Spotify

Hummingbird can chain Cloudflare WARP after the active VLESS/VMess proxy. When enabled, selected AI domains—including Gemini, Google Antigravity, and Google Flow—and the Windows Spotify processes use the WARP exit for apps covered by the profile's tunnel rules.

In Hummingbird, select a saved profile and connect normally first. While connected, open **WARP setup**, click **Register automatically**, and confirm Cloudflare's terms. Hummingbird runs its bundled wgcf helper through the active VPN connection, saves the WARP profile, and reconnects with the WARP chain enabled. Manual import remains available as a fallback: run `wgcf register --accept-tos`, then `wgcf generate`, and paste `wgcf-profile.conf`.

While WARP is active, **WARP setup** shows the current WARP exit IP and a **Find working WARP IP** button. The button tests Gemini through WARP, reconnects up to five times while rotating Cloudflare WARP ingress addresses, and stops as soon as Gemini responds without Google's `/sorry/` block. The working ingress is saved to the profile. Consumer WARP uses shared exits, so all five can still be blocked.

When the profile's Gemini IPv6-only option is enabled, Hummingbird requests only IPv6 addresses for Gemini and rejects IPv4 Gemini connections on the WARP route. Google can still block shared WARP IPv6 addresses.

Google's shared authentication and asset services, plus Cloudflare challenge services, follow the same WARP route as the configured AI sites. The WARP credentials are stored encrypted with the local profile data. The proxy server must relay the UDP traffic required by WireGuard; if UDP is blocked, the WARP route will not establish even though the normal proxy still works.

## Proton VPN

1. Sign in to your Proton VPN account and open [Downloads → WireGuard configuration](https://account.protonvpn.com/downloads).
2. Create a WireGuard configuration for a server or country supported by the services you want to use, then download the `.conf` file. Free Proton accounts can also create WireGuard configurations.
3. In Hummingbird, select the VLESS or VMess profile you want to chain with Proton and open **Routing**.
4. Choose **Proton VPN**, click **Import .conf…**, and select the downloaded file.
5. Leave the **Proton VPN** toggle enabled, then click **Connect**. If Hummingbird is already connected, it reconnects automatically after the import.

To change the exit location, download another WireGuard configuration and import it over the saved one. To use WARP instead, disable Proton or enable Cloudflare WARP; each profile can use only one second-hop provider at a time.

Each profile can save both configurations and use one provider at a time. Proton routes the built-in AI sites—including Gemini, Google Antigravity, and Google Flow—and Spotify, including Google's shared authentication and asset services and Cloudflare challenge services, through the imported WireGuard exit, subject to your app split rules. Windows shares DNS across apps, so queries for those domains use the DNS server from the imported file. The base proxy must relay UDP. Traffic assigned to Proton stays on that route if the second hop fails.

On **Routing**, use the provider selector to inspect WARP or Proton settings. **Allow IPv6 through Proton** is saved per profile and is available when the imported config includes IPv6 addresses and routes. IPv4 is used by default. Changing this setting while Proton is connected reconnects the tunnel.

If Proton does not open sites, first confirm that the selected VLESS or VMess profile works without Proton. The base proxy must relay UDP for Proton's WireGuard tunnel. A handshake or timeout message in **App menu → Engine logs** usually means the base proxy or network is blocking UDP. Gemini error 1060 means the selected Proton exit is in a region Gemini does not support; import a configuration for another region and reconnect.


The traffic chart shows separate download and upload rates. Hover over the chart to inspect a sample. Missing traffic updates are displayed as unavailable. Use Ctrl+1 through Ctrl+3 to switch screens, Ctrl+L to open engine logs, and Ctrl+Enter to connect or disconnect.

The dashboard shows separate download and upload rates, and traffic totals for the current session. In Low latency mode, relays that close between samples can leave extra bytes in the estimate. The Google test shows the median of successful probes and the failure count over the last six attempts.

## Build

Build from a Windows machine with the .NET 8 SDK.

    dotnet publish src/LinkTunnel.csproj -c Release

Run Install-Engines.ps1 with the publish folder as Destination and launch the executable there. The installers download the official engines separately from this repository. [sing-box 1.13.14](https://github.com/SagerNet/sing-box/releases/tag/v1.13.14) · [Xray 26.7.11](https://github.com/XTLS/Xray-core/releases/tag/v26.7.11) · [wgcf 2.3.1](https://github.com/ViRb3/wgcf/releases/tag/v2.3.1)

## License

Hummingbird source code is available under the [MIT License](LICENSE). The bundled engines and their dependencies are distributed under their respective licenses. [Third-party notices](THIRD-PARTY-NOTICES.md)

## Code signing policy

Current customer beta builds are unsigned. The signing application was not approved, so Hummingbird must be distributed with that limitation disclosed and with the SHA-256 checksum from its GitHub release. Trusted signing can be added only after an approved signing provider and release-verification policy are configured. The repository maintainer is responsible for authoring, reviewing, and approving releases. Bundled engines are distributed as supplied by their upstream projects.

## Privacy

Hummingbird stores saved profiles and their settings locally under the current Windows account. During a connection, the engines use the selected proxy server and the configured DNS route. The built-in latency test contacts Google when you start it. Opening WARP setup while connected checks Cloudflare's trace endpoint through WARP to display the exit IP. Hummingbird has no analytics or crash-reporting service.
