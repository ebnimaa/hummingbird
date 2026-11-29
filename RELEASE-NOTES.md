# Hummingbird v1.3.0

- **Ready-to-run Windows x64 Bundled ZIP:** Now self-contained (no separate .NET 8 Desktop Runtime install required) and bundles `sing-box` 1.13.14 and `Xray` 26.7.11. Just download, extract, and open **Hummingbird.exe**.
- **LAN & private network bypass:** Local routers, NAS devices, printers, dev servers, and LAN addresses now route directly while connected.
- **More reliable connection startup:** Uses the system's local DNS resolver for server bootstrap (fixing networks where `1.1.1.1` is blocked/throttled), reserves loopback ports atomically, suppresses console flashes, and tears down the Wintun adapter cleanly on Windows shutdown/restart and sleep/wake.
- **Wider VLESS/VMess link support:** Accepts `xtls-rprx-vision-udp443`, non-hyphenated UUIDs, `allowInsecure=1`/`true`, and REALITY `spx` (`spiderX`) in Low latency mode.
- **Custom app & folder browsing:** Added **Browse .exe…** and **Browse folder…** buttons to the split-tunnel app picker for portable apps and custom launchers.
- **Live engine logs:** View, copy, and clear live `sing-box` and `Xray` output from the window header or tray menu (English & Persian).

To update, choose **Exit** from the old Hummingbird tray menu before opening the new build. Your existing profiles load from your Windows account.

[Engine source and notices](https://github.com/ebnimaa/hummingbird/blob/v1.3.0/THIRD-PARTY-NOTICES.md)
