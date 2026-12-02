# Hummingbird v1.4.1

- **VLESS encryption support:** TCP REALITY profiles using ML-KEM/X25519 or an ML-DSA-65 verifier automatically use the bundled Xray engine.
- **Subscriptions:** Import and refresh plain-text or Base64 VLESS and VMess feeds in a separate tab. Subscription URLs are stored with the encrypted profiles.

- **New Windows interface:** A sidebar connects the redesigned Connection, Routing, and Diagnostics screens in English and Persian.
- **Compare Gemini routes:** See what the base tunnel and WARP return, including HTTP status, sign-in or unusual-traffic redirects, and connection failures. The same screen shows Gemini browser traffic when sing-box can identify its route.
- **Optional IPv6-only WARP routing:** Turn off the per-profile Gemini IPv6 restriction to allow IPv4 and IPv6 through WARP. Existing profiles keep their previous setting.
- **Windows x64 bundle:** Includes the .NET runtime, sing-box 1.13.14, Xray 26.7.11, and wgcf 2.3.1. This release is unsigned.

Consumer WARP uses shared exit addresses, so Google can still block all exits assigned during a five-attempt search. The proxy server must relay the UDP traffic required by WireGuard.

To update, choose **Exit** from the old Hummingbird tray menu before opening the new build. Your existing profiles load from your Windows account.

[Engine source and notices](THIRD-PARTY-NOTICES.md)
