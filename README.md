# Hummingbird

Hummingbird is a Windows x64 client for VLESS and VMess share links. It includes encrypted local profiles, per-profile split tunneling, a live traffic graph, a latency test, and system tray controls.

## Get started

1. Download the **Windows x64 Bundled** ZIP from the latest release and extract it. The ZIP includes sing-box and Xray.
2. Open **Hummingbird.exe** and accept the Windows administrator prompt. The app uses the Microsoft .NET 8 Desktop Runtime (x64) and needs administrator privileges to start the virtual network adapter.
3. Add your own share link under **Saved profiles**. Select a split mode and apps if needed, then click **Connect**.

Closing the window sends Hummingbird to the tray. Right-click the tray icon and choose **Exit** to disconnect and quit.

Choose **فارسی** or **English** in the title area to switch the app language while disconnected. Hummingbird remembers your choice on this Windows account.

Open **Subscriptions** to import a plain-text or Base64 feed of VLESS and VMess links. Choose a saved subscription and **Refresh** to update its profiles. Subscription URLs are stored with your encrypted profiles. Use HTTPS when your provider offers it.

[GitHub releases](https://github.com/ebnimaa/hummingbird/releases/latest) · [Download the .NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)

## Profiles and traffic

Open **Diagnostics** and choose **Compare routes** to check Gemini through the base tunnel and the active WARP route. The checks are signed out and report HTTP results, redirects, and connection failures. The browser traffic section shows the last Gemini connection identified by the engine.

On **Routing**, the **Gemini over WARP uses IPv6 only** option is saved per profile. Turn it off to allow both IPv4 and IPv6 through WARP. Changing it while connected with WARP enabled reconnects the tunnel.

TCP REALITY links with VLESS ML-KEM/X25519 encryption or a REALITY ML-DSA-65 verifier automatically use the bundled Xray engine. App routing still runs through sing-box.

Profiles and their settings are stored locally using Windows Data Protection under the current Windows account. Use **Edit** to rename a profile or replace its link while keeping its app selection and split mode. A replacement link that is incompatible with Low latency turns that feature off for the profile.

In split modes, the Windows resolver uses the tunnel while application connections follow their app rules. App discovery covers Windows app registrations, shortcuts, common game libraries and running programs. Independently installed services may require separate selection.

## WARP for AI sites and Spotify

Hummingbird can chain Cloudflare WARP after the active VLESS/VMess proxy. When enabled, selected AI domains and the Windows Spotify processes use the WARP exit, while other traffic keeps following the profile's normal split-tunnel settings.

In Hummingbird, select a saved profile and connect normally first. While connected, open **WARP setup**, click **Register automatically**, and confirm Cloudflare's terms. Hummingbird runs its bundled wgcf helper through the active VPN connection, saves the WARP profile, and reconnects with the WARP chain enabled. Manual import remains available as a fallback: run `wgcf register --accept-tos`, then `wgcf generate`, and paste `wgcf-profile.conf`.

While WARP is active, **WARP setup** shows the current WARP exit IP and a **Find working WARP IP** button. The button tests Gemini through WARP, reconnects up to five times while rotating Cloudflare WARP ingress addresses, and stops as soon as Gemini responds without Google's `/sorry/` block. The working ingress is saved to the profile. Consumer WARP uses shared exits, so all five can still be blocked.

Gemini stays on WARP but uses IPv6 only: Hummingbird returns no Gemini IPv4 addresses and rejects stale Gemini IPv4 connections. This avoids WARP's frequently flagged shared IPv4 exit, but Google can still block shared WARP IPv6 addresses, so it is a best-effort fix rather than a guarantee.

The WARP credentials are stored encrypted with the local profile data. The proxy server must relay the UDP traffic required by WireGuard; if UDP is blocked, the WARP route will not establish even though the normal proxy still works.

The dashboard shows separate download and upload rates, and traffic totals for the current session. In Low latency mode, relays that close between samples can leave extra bytes in the estimate. The Google test shows the median of successful probes and the failure count over the last six attempts.

## Build

Build from a Windows machine with the .NET 8 SDK.

    dotnet publish src/LinkTunnel.csproj -c Release

Run Install-Engines.ps1 with the publish folder as Destination and launch the executable there. The installers download the official engines separately from this repository. [sing-box 1.13.14](https://github.com/SagerNet/sing-box/releases/tag/v1.13.14) · [Xray 26.7.11](https://github.com/XTLS/Xray-core/releases/tag/v26.7.11) · [wgcf 2.3.1](https://github.com/ViRb3/wgcf/releases/tag/v2.3.1)

## License

Hummingbird source code is available under the [MIT License](LICENSE). The bundled engines and their dependencies are distributed under their respective licenses. [Third-party notices](THIRD-PARTY-NOTICES.md)

## Code signing policy

Hummingbird is applying for free code signing through [SignPath.io](https://signpath.io/), with a certificate from the [SignPath Foundation](https://signpath.org/). The repository maintainer is responsible for authoring, reviewing, and approving releases. The signing scope is the Hummingbird application built from this repository. Bundled engines are distributed as supplied by their upstream projects.

## Privacy

Hummingbird stores saved profiles and their settings locally under the current Windows account. During a connection, the engines use the selected proxy server and the configured DNS route. The built-in latency test contacts Google when you start it. Opening WARP setup while connected checks Cloudflare's trace endpoint through WARP to display the exit IP. Hummingbird has no analytics or crash-reporting service.
