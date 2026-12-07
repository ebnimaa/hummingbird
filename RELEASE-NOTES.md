# Hummingbird v1.4.7

- Harden the self-updater by running its embedded script directly instead of writing a replaceable elevated script to disk.
- Abort installation when tunnel teardown fails, and relaunch the previous app after any updater failure.
- Added updater integration tests for replacement, checksum tampering, missing engines, relaunch, and tunnel-teardown gating.
- The verified update button can now disconnect an active tunnel with confirmation, replace the installation, and relaunch Hummingbird automatically.
- Failed self-updates roll back to the previous installation and relaunch it.
- Added an in-app update check with official GitHub release notes, exact asset selection, size validation, and SHA-256 verification before the ZIP is exposed in Downloads.
- Route Google Antigravity and Google Flow through the active WARP or Proton second hop.

- Added a bilingual first-run setup guide and a setup-guide command in the app menu.
- Added actionable connection recommendations and copyable support reports with engine logs.
- Added regression tests for first-run behavior, diagnostics, and WARP/Proton Gemini routing.
- Added release-package manifest, version, checksum, and unsigned-signature checks for controlled customer beta distribution.
- Keep Google authentication, API, asset, and Cloudflare challenge traffic on the same WARP or Proton second-hop route as Gemini and other AI services.
- Improve Gemini reliability by preventing supporting Google requests from leaking to the base proxy IP.
- Windows x64 bundle includes the .NET runtime, sing-box 1.13.14 with Cronet, Xray 26.7.11, and wgcf 2.3.1. No personal profiles, subscription URLs, or WireGuard configurations are included.

This release is unsigned. Exit the old app from its tray menu before opening the new version. Existing profiles remain stored locally under your Windows account.

[Engine source and notices](https://github.com/ebnimaa/hummingbird/blob/v1.4.7/THIRD-PARTY-NOTICES.md)
