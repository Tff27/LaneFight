# Unity client integration

The Unity project (`src/LaneFight.Client.Unity`) does not exist yet; Unity Hub is
not installed. This page records the intended integration so the client can be
wired quickly once Unity is available. Nothing here requires a Unity build to
validate the engine-agnostic libraries.

## 1. Build and stage the plugins

```powershell
.\tools\build-core.ps1
```

Output while the Unity project is missing:

```text
artifacts/unity-plugins/LaneFight/
  LaneFight.Core.dll
  LaneFight.Net.dll
  LaneFight.Host.dll
  LiteNetLib.dll
  steam_appid.txt
  win-x64/
    LaneFight.Steam.dll
    Facepunch.Steamworks.Win64.dll
    steam_api64.dll
  linux-x64/
    LaneFight.Steam.dll
    Facepunch.Steamworks.Posix.dll
    libsteam_api.so
  osx/
    LaneFight.Steam.dll
    Facepunch.Steamworks.Posix.dll
    libsteam_api.dylib
```

`LaneFight.Steam.dll` is built twice because Facepunch ships a separate managed
wrapper per native library name. The Win64 wrapper P/Invokes `steam_api64`; the
Posix wrapper P/Invokes `libsteam_api`. A single assembly cannot cover both.

Copy the output to `Assets/Plugins/LaneFight` once the project exists (the script
does this automatically).

## 2. Unity import settings

Managed assemblies:

- `LaneFight.Core.dll`, `LaneFight.Net.dll`, `LaneFight.Host.dll`,
  `LiteNetLib.dll`: all platforms.
- `LaneFight.Steam.dll` and the Facepunch wrapper: include only the matching
  platform. Unity's plugin inspector stores this per file. Keep the `win-x64`,
  `linux-x64`, and `osx` folders separate so each platform's trio is selected
  together. The three `LaneFight.Steam.dll` files share an assembly name; only one
  may be active per target.

Native libraries:

- `steam_api64.dll`: platform Windows, CPU x86_64.
- `libsteam_api.so`: platform Linux, CPU x86_64.
- `libsteam_api.dylib`: platform macOS. The official release dylib is the one
  Facepunch ships; confirm its architecture slices cover the Macs you target
  (Intel and/or Apple silicon) before release.

`steam_appid.txt` must sit next to the player executable in development. Do not
ship it in a release build; the installed app id comes from Steam.

## 3. Transport wiring

Both the host and client are plain .NET objects. Pump them from a single thread;
the Steam callbacks are not thread-safe and the simulation is deterministic.

### Host

```csharp
using LaneFight.Core.Simulation;
using LaneFight.Host.Network;
using LaneFight.Steam;

SteamSession session = SteamSession.Initialize();
SteamLobby lobby = session.CreateLobby(maxMembers: 10, name: "LaneFight");
SteamSdrTransport transport = SteamSdrTransport.CreateHost(session);
NetworkMatchHost host = new NetworkMatchHost(transport, new MatchConfig(), seed);

// Every Unity Update (or a fixed 30 Hz accumulator):
host.Tick();
```

Show `lobby.Id` in the lobby UI so clients can join. `lobby.ProtocolVersion`
lets the UI reject mismatched builds before connecting.

### Client

```csharp
SteamSession session = SteamSession.Initialize();
SteamLobby lobby = session.JoinLobby(lobbyId);
if (lobby.ProtocolVersion != LaneFight.Net.Protocol.Version)
{
    // Show "different game version" and stop.
}

if (!lobby.TryGetHostId(out ulong hostId))
{
    hostId = lobby.OwnerId;
}

SteamSdrTransport transport = SteamSdrTransport.CreateClient(session, hostId);
NetworkMatchClient client = new NetworkMatchClient(transport);

// Every Update:
client.Poll();
if (client.IsAssigned)
{
    client.SendInput(move, buttons);
}
```

`client.IsAssigned` becomes true after the host's `Welcome`. Until then the UI
should show "connecting". If `transport.ConnectionFailure` is non-null, show that
text instead of a spinner; it already explains the same-account case.

### Snapshot presentation

`client.LatestSnapshot` is the newest authoritative state. `client.SnapshotReceived`
fires whenever a new snapshot arrives. M3 adds interpolation and local prediction;
until then, render the latest snapshot directly.

## 4. Threading and lifetime rules

- Call `SteamSdrTransport.Poll()` (through `host.Tick()` or `client.Poll()`) from
  the Unity main thread. Do not create a background Steam thread.
- Dispose `NetworkMatchHost`/`NetworkMatchClient` before the transport, and the
  transport before `SteamSession`. The console tools use `using` for this order.
- Call `SteamSession.Initialize()` once per process. It throws if Steam is already
  initialized.
- Keep `MatchConfig` and the seed identical on both sides; the host is
  authoritative, so a mismatch only affects presentation, not simulation.

## 5. IL2CPP notes

- The shared libraries target `netstandard2.1` and C# 9; keep the Unity API
  compatibility level at .NET Standard 2.1.
- The Facepunch assemblies are IL2CPP-compatible; the vendored 2.5.2 build is the
  official release.
- Native library names are resolved by `DllImport`. Confirm the matching
  `steam_api` file is included in the player build for each target.
- Test a Windows IL2CPP build first, then Linux, then macOS. A Mono editor run is
  useful for iteration but does not prove IL2CPP marshaling.

## 6. Remaining work

- Create the Unity project and a minimal lobby scene (host / join / status).
- Add the `.meta` platform settings for the per-platform Steam files.
- Replace the console input script with Unity input.
- Run the two-account test in
  [steam-manual-testing.md](steam-manual-testing.md) from inside the client.
