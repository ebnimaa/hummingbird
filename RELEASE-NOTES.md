# Hummingbird v1.3.1

- **Selective Cloudflare WARP chaining:** AI domains and the Windows Spotify processes can use WARP after the active VLESS/VMess proxy, while other traffic keeps following the profile's normal split-tunnel route.
- **Connect-first automatic registration:** Connect to the VPN first, then open **WARP setup** and choose **Register automatically**. Hummingbird runs the bundled wgcf helper through the active VPN, saves the WARP profile, and reconnects with the WARP chain enabled.
- **Encrypted WARP credentials:** WARP profiles are stored per Hummingbird profile using the existing Windows DPAPI protection.
- **WARP exit tools:** WARP setup shows the current WARP exit IP and includes **Find working WARP IP**, which tests Gemini through WARP, reconnects up to five times while rotating Cloudflare WARP ingress addresses, stops when Gemini responds without Google's `/sorry/` block, and saves the working ingress.
- **Gemini stays on WARP:** Gemini uses IPv6-only DNS and stale Gemini IPv4 connections are rejected. No Gemini exclusion or direct-route bypass was added.
- **Bundled wgcf 2.3.1:** The Windows x64 Bundled ZIP now includes the registration helper and its license.
- **Persian UI:** All WARP setup, registration, progress, success, and failure messages are translated.

Consumer WARP uses shared exit addresses, so Google can still block all exits assigned during a five-attempt search. The proxy server must relay the UDP traffic required by WireGuard.

To update, choose **Exit** from the old Hummingbird tray menu before opening the new build. Your existing profiles load from your Windows account.

[Engine source and notices](https://github.com/ebnimaa/hummingbird/blob/v1.3.1/THIRD-PARTY-NOTICES.md)
