# Third-party notices

Lumen includes or derives from the following open-source components.

## colordwm / dwm_lut

- Project: <https://github.com/suborned/colordwm>
- Upstream: <https://github.com/ledoge/dwm_lut>
- License: GNU General Public License v3.0 (full text in [LICENSE](LICENSE) and `LICENSE-colordwm-GPL-3.0.txt` in binary packages)
- Files: `native/lumen_filter/dllmain.cpp` and related Lumen filter source are a modified derivative. Lumen adds a shared-memory live 3D LUT channel, multi-monitor flags, real-time invalidation/refresh, SDR/HDR paths, compare/identity transitions and diagnostics.

Lumen as a whole is distributed under GPL-3.0. Corresponding source for release binaries is this repository at the release tag.

## MinHook and Hacker Disassembler Engine

- Project: <https://github.com/TsudaKageyu/MinHook>
- License: BSD 2-Clause for MinHook; HDE portions include their own permissive terms.
- Files: `native/lumen_filter/minhook/`
- Full notice: [LICENSE-MinHook.txt](LICENSE-MinHook.txt) (also included as `LICENSE-MinHook.txt` in binary packages).

## .NET / WPF / Windows SDK

Lumen builds against Microsoft .NET 10 and the Windows SDK 10.0.26100. Those components are not redistributed as source here; framework-dependent application packages require the matching Microsoft runtime installed by the user.

