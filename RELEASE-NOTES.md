# Hummingbird v1.3.2

- **Overview and Routing:** New dashboard tabs with quick controls, live traffic, per-app routing, and WARP settings in English and Persian.
- **Quick WARP setup:** Turn WARP on from the dashboard, re-register when needed, see the active exit IP, and add custom WARP domains to each profile. The built-in rules cover AI domains and Spotify web.
- **WARP reliability:** Pending registration stays with the profile that requested it. A failed or cancelled IP search restores the saved setup, and exiting during a search stops the trial connection.
- **Windows x64 bundle:** Includes the .NET runtime, sing-box 1.13.14, Xray 26.7.11, and wgcf 2.3.1. This release is unsigned.

Consumer WARP uses shared exit addresses, so Google can still block all exits assigned during a five-attempt search. The proxy server must relay the UDP traffic required by WireGuard.

To update, choose **Exit** from the old Hummingbird tray menu before opening the new build. Your existing profiles load from your Windows account.

[Engine source and notices](https://github.com/ebnimaa/hummingbird/blob/v1.3.2/THIRD-PARTY-NOTICES.md)
