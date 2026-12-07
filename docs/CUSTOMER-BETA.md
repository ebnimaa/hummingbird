# Customer beta checklist

Hummingbird v1.4.7 and later customer beta builds are currently unsigned. Do not describe the executable as signed or imply that Microsoft/Windows has verified it. SmartScreen or antivirus reputation warnings can therefore appear even when the SHA-256 checksum matches the GitHub release.

## Before sending a build

1. Confirm the release workflow and all Windows regression tests passed.
2. Download the ZIP and checksum from the GitHub release page.
3. Verify the SHA-256 file locally before distribution.
4. Confirm the package contains only `Hummingbird.exe`, license notices, and the approved engine files. `Verify-Release.ps1` performs this check in CI.
5. Run the executable on a clean supported Windows x64 machine, approve the administrator prompt, and complete the first-run guide.
6. Confirm a base VLESS/VMess connection, then test one optional second hop if the customer needs WARP or Proton.
7. Confirm saved profiles remain encrypted under the current Windows account and remove any customer-specific profile before packaging.

## Customer handoff

Tell customers that:

- Hummingbird currently needs Windows administrator access to create its virtual network adapter.
- The beta executable is unsigned and warnings can be expected.
- The ZIP must remain intact with its `engine` directory.
- They should compare the ZIP SHA-256 checksum against the value published with the release.
- Proton and WARP require the base VLESS/VMess server to relay UDP.
- Support requests should use **App menu → Setup guide** and **Engine logs**, and connection errors can be copied as a support report.

## Signing status

Trusted signing requires an approved signing provider and an external signing identity. If signing becomes available later, integrate it before ZIP creation, then run:

```powershell
pwsh -File Verify-Release.ps1 -Directory portable -ExpectedVersion 1.4.7 -RequireSignature
```

Do not enable signature enforcement until the signer and its release approval policy are configured. A failed signer application is not evidence that an executable is safe or signed.
