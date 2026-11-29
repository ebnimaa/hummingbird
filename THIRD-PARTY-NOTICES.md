# Bundled engines

The Windows x64 bundle includes the following unmodified upstream executables and library.

## sing-box 1.13.14

The package includes `engine/sing-box.exe` and its accompanying `engine/libcronet.dll` from the official Windows amd64 release. The upstream notice and GPL text are in `engine/LICENSE` and `engine/GPL-3.0.txt`. The bundled Cronet and Wintun notices are in the same directory.

[Official release](https://github.com/SagerNet/sing-box/releases/tag/v1.13.14) · [Corresponding sing-box source](https://github.com/SagerNet/sing-box/tree/v1.13.14) · [Windows build and Cronet revision selection](https://github.com/SagerNet/sing-box/blob/v1.13.14/.github/workflows/build.yml#L555-L604)

[Cronet build source and submodules](https://github.com/SagerNet/cronet-go/tree/98d539ce67568fb911654e66a14cf4247ed833ec) · [sing-tun source](https://github.com/SagerNet/sing-tun/tree/v0.8.11) · [Wintun source](https://git.zx2c4.com/wintun/)

## Xray 26.7.11

The package includes `engine/xray/xray.exe` from the official Windows x64 release, with its Mozilla Public License 2.0 text in `engine/xray/LICENSE`.

[Official release](https://github.com/XTLS/Xray-core/releases/tag/v26.7.11) · [Corresponding Xray source](https://github.com/XTLS/Xray-core/tree/v26.7.11)

## wgcf 2.3.1

The package includes `engine/wgcf/wgcf.exe` from the official Windows amd64 release. Hummingbird invokes it locally to register a Cloudflare WARP device and generate a WireGuard profile. Its MIT license is in `engine/wgcf/LICENSE`.

[Official release](https://github.com/ViRb3/wgcf/releases/tag/v2.3.1) · [Corresponding wgcf source](https://github.com/ViRb3/wgcf/tree/v2.3.1)
