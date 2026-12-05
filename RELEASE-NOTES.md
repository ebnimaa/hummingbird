# Hummingbird v1.4.2

- Keep Google authentication, API, asset, and Cloudflare challenge traffic on the same WARP or Proton second-hop route as Gemini and other AI services.
- Improve Gemini reliability by preventing supporting Google requests from leaking to the base proxy IP.
- Windows x64 bundle includes the .NET runtime, sing-box 1.13.14 with Cronet, Xray 26.7.11, and wgcf 2.3.1. No personal profiles, subscription URLs, or WireGuard configurations are included.

This release is unsigned. Exit the old app from its tray menu before opening the new version. Existing profiles remain stored locally under your Windows account.

[Engine source and notices](https://github.com/ebnimaa/hummingbird/blob/v1.4.2/THIRD-PARTY-NOTICES.md)
