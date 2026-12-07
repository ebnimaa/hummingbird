# Hummingbird v1.4.8

- Bind update verification and extraction to one protected, non-reopenable archive stream.
- Keep the previous installation until the updated app remains running, and restore it if startup fails immediately.
- Added a visible download cancel button, timeout handling, explicit install results, and plain-language update errors.
- Improved English and Persian first-run/update guidance for users without technical experience.
- Added English/Persian WinForms layout smoke tests plus tampered archive, unsafe path, startup rollback, and teardown-gating coverage.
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

This release is unsigned. The in-app updater exits and restarts Hummingbird automatically. For a manual ZIP update, exit the old app from its tray menu before replacing its files. Existing profiles remain stored locally under your Windows account.

[Engine source and notices](https://github.com/ebnimaa/hummingbird/blob/v1.4.8/THIRD-PARTY-NOTICES.md)
