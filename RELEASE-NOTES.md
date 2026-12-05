# Hummingbird v1.4.1

- Polished deep-blue interface with subtle button and toggle animations, solid keyboard focus, and improved English and Persian layouts.
- Proton VPN WireGuard import as an optional second hop, with encrypted per-profile settings and optional IPv6. WARP and Proton configurations can both be saved; one provider is active at a time.
- Improved app selection, selected-app filtering, profile recovery, and readable connection error details.
- More responsive traffic graph with separate download/upload rates, sample inspection, and stale-data handling.
- VLESS ML-KEM/X25519 encryption and REALITY ML-DSA-65 support through bundled Xray; subscription import and refresh.
- Public navigation includes Connection, Routing, and Subscriptions. Diagnostics and the Test Proton shortcut have been removed.
- Windows x64 bundle includes the .NET runtime, sing-box 1.13.14 with Cronet, Xray 26.7.11, and wgcf 2.3.1. No personal profiles, subscription URLs, or WireGuard configurations are included.

This release is unsigned. Exit the old app from its tray menu before opening the new version. Existing profiles remain stored locally under your Windows account.

[Engine source and notices](https://github.com/ebnimaa/hummingbird/blob/v1.4.1/THIRD-PARTY-NOTICES.md)
