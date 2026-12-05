# Facepunch.Steamworks 2.5.2 (vendored)

LaneFight uses Facepunch.Steamworks for the Steam lobby and SDR transport. The
official NuGet package (`Facepunch.Steamworks` 2.3.3) ships **only** the Windows
x64 managed assembly and `steam_api64.dll`. The managed assembly is not
platform-neutral: the Windows build P/Invokes `steam_api64`, while the Posix
build P/Invokes `libsteam_api` and uses a different struct pack size. Linux,
macOS, and Steam Deck therefore need a different managed wrapper as well as a
different native library.

To keep `dotnet build` offline and reproducible, the matched files from the
official 2.5.2 release are vendored here instead of being downloaded at build
time.

## Source

- Release: https://github.com/Facepunch/Facepunch.Steamworks/releases/tag/2.5.2
- Archive: `Facepunch.Steamworks.2.5.2.zip`
- License: MIT (see `LICENSE`), same as Facepunch.Steamworks.

## Contents

| File | Origin in the release archive |
|---|---|
| `Facepunch.Steamworks.Win64.dll` | `Release/netstandard2.1/Facepunch.Steamworks.Win64.dll` |
| `Facepunch.Steamworks.Win64.xml` | `Release/netstandard2.1/Facepunch.Steamworks.Win64.xml` |
| `Facepunch.Steamworks.Posix.dll` | `Release/netstandard2.1/Facepunch.Steamworks.Posix.dll` |
| `native/win-x64/steam_api64.dll` | `Release/Unity/redistributable_bin/win64/steam_api64.dll` |
| `native/linux-x64/libsteam_api.so` | `Release/Unity/redistributable_bin/linux64/libsteam_api.so` |
| `native/osx/libsteam_api.dylib` | `Release/Unity/redistributable_bin/osx/libsteam_api.dylib` |

The 2.5.2 `netstandard2.1` build is used because the shared libraries target
`netstandard2.1` and Unity 6 consumes them directly.

## How the projects use it

`src/LaneFight.Steam/LaneFight.Steam.csproj` selects a wrapper by build host:

- Windows builds reference `Facepunch.Steamworks.Win64.dll` and copy
  `steam_api64.dll` to the output.
- Linux/macOS builds reference `Facepunch.Steamworks.Posix.dll` and copy
  `libsteam_api.so` / `libsteam_api.dylib`.

`tools/build-core.ps1` cross-builds both flavors and writes one folder per
platform (`win-x64`, `linux-x64`, `osx`) for the Unity client.

## Updating

1. Download the matching official release zip.
2. Replace the files above and update the hashes below.
3. Rebuild and run `dotnet test LaneFight.sln` plus
   `dotnet run --project src/LaneFight.Server -- --steam-loopback --ticks 60`.
4. Bump the version note in `docs/adrs/adr-2-steam-transport.md` if the major
   or minor version changes.

## SHA-256

```
6AD80D8C677EABF7434164428C30A54A3CD95BFF5CAC0B629B6358E33C202BED  Facepunch.Steamworks.Posix.dll
893954A08BAE2B045FADB81FE4983B2575E52716D47E4C2DA1E24B208AD48535  Facepunch.Steamworks.Win64.dll
AD0C2F46F03127124DD2FF58D369DF1BEAC2BC66B06B9AB27F59F9E075C06FEE  Facepunch.Steamworks.Win64.xml
A7D359CFCDD3B3C7E2A1CF3E4320ECF91C95C827A08285B87603A8F4FA3EAD3F  LICENSE
B343F8BE18AD3B2DDB26F64F157F0CB6A8F84777F129160C7FB2CF83D6ABA787  native/linux-x64/libsteam_api.so
B2260D2B2FF6AC8D2D10770047967CEB18022FC5C27F94E3246BD7D2A1DA82C0  native/osx/libsteam_api.dylib
670D654AA3255C5061CF0236A1CDBB2F5076CBD5AE44F613B6F4921558E83E2D  native/win-x64/steam_api64.dll
```
