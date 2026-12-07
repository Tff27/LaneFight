# Unity client integration

The Unity project lives at `src/LaneFight.Client.Unity` and is pinned to the
installed editor in `ProjectSettings/ProjectVersion.txt`. The current install is
**Unity 6.6 (6000.6.12f1)**, a tech-stream build rather than an LTS. It is fine
for integration work; pin an LTS (`6000.3.x` or newer LTS) before content
production so the whole team shares a support window.

The project uses the Universal 3D (URP) template. Lobby and match state are plain
.NET objects from `LaneFight.Steam` and `LaneFight.Host`; the scene only renders
the newest snapshot with primitives.

## 1. Build and stage the plugins

```powershell
.\tools\build-core.ps1
```

The script builds the shared libraries, stages them into
`Assets/Plugins/LaneFight`, and also copies `steam_appid.txt` to the project root
(the Unity editor's working directory). The generated layout is:

```text
Assets/Plugins/LaneFight/
  LaneFight.Core.dll
  LaneFight.Net.dll
  LaneFight.Host.dll
  LiteNetLib.dll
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

The binaries are ignored by git (only `.meta` files are committed) so the folder
can always be regenerated. `LaneFight.Steam.dll` is built twice because
Facepunch ships a separate managed wrapper per native library name.

## 2. Open the project

Open `src/LaneFight.Client.Unity` with Unity Hub/Editor. On first open Unity
imports the URP packages and compiles the client. The editor script
`Assets/Editor/LaneFightPluginSettings.cs` applies the per-platform plugin
settings on every domain reload, because the three `LaneFight.Steam.dll` copies
share an assembly name and only the folder matching the host platform may be
active. Use **LaneFight → Reapply Plugin Import Settings** to force it.

The client spawns itself from any scene through
`LaneFightBootstrap` (`RuntimeInitializeOnLoadMethod`), so `SampleScene` needs no
hand editing. Press Play to get the debug lobby.

## 3. Lobby and match flow

`LaneFightGame` owns the Steam session, lobby, transport and host/client loop:

- **Host a lobby** creates a Steam lobby with the protocol/host metadata and a
  `SteamSdrTransport` host, then ticks `NetworkMatchHost` at 30 Hz. The host is a
  **listen server**: it reserves hero 0 for itself and feeds it through
  `SubmitLocalInput`, so the hosting player plays instead of watching.
- **Join lobby** takes a lobby id, rejects a protocol mismatch, resolves the host
  SteamID from metadata (falling back to the lobby owner), and polls
  `NetworkMatchClient` until the host sends `Welcome`.
- The status line shows `SteamSdrTransport.ConnectionFailure` verbatim, so the
  same-account hint from `SteamConnectionDiagnostics` appears in the HUD.

Controls while playing: **WASD/arrows** move, **Space** basic attack, **Q**/**E**
abilities. The same keys drive the host's own hero. The IMGUI lobby is a milestone
scaffold, not final UI.

The host's capsule is drawn 25% larger so you can tell your hero apart from remote
players. Peers get the lowest free slot, so a joined client is usually player 1.

Remote heroes are drawn from `SnapshotTimeline`, a client-side buffer that renders
about two ticks behind the newest snapshot and lerps between packets. The local
hero is drawn from `LocalHeroPredictor`, which replays inputs the host has not
acknowledged yet, so movement responds immediately; each new snapshot re-bases
the prediction. A hosting player is authoritative and renders directly.

Each hero has a billboarded health bar that turns from green to red as health
drops. `DamageTracker` diffs health between snapshots; the affected capsule
flashes white and scales up briefly, and a hero hides when its health reaches
zero. This is presentation only: no extra network message is sent.

## 4. Headless checks

These run without a human in the editor. They need an activated Unity license.

```powershell
# Stage plugins, build the Windows player and run the self-test
.\tools\unity-player-check.ps1
```

The script finds the newest Hub editor, so pass `-UnityPath` to pin one. The
individual steps are:

```powershell
# Apply plugin import settings headlessly
& "C:\Program Files\Unity\Hub\Editor\6000.6.12f1\Editor\Unity.exe" -batchmode -nographics -quit `
  -projectPath "C:\Repos\LaneFight\src\LaneFight.Client.Unity" `
  -executeMethod LaneFight.UnityClient.EditorTools.LaneFightPluginSettings.ApplyFromCommandLine `
  -logFile "C:\Repos\LaneFight\artifacts\unity-plugins.log"

# Build a Windows development player
& "C:\Program Files\Unity\Hub\Editor\6000.6.12f1\Editor\Unity.exe" -batchmode -nographics -quit `
  -projectPath "C:\Repos\LaneFight\src\LaneFight.Client.Unity" `
  -executeMethod LaneFight.UnityClient.EditorTools.LaneFightBuild.BuildWindows64FromCommandLine `
  -logFile "C:\Repos\LaneFight\artifacts\unity-build.log"

# Run the in-player smoke test (no Steam required)
.\artifacts\unity-build\LaneFight.exe -batchmode -nographics -lanefight-selftest `
  -logFile .\artifacts\unity-selftest.log
```

The self-test builds a listen-server host and one loopback client inside Unity,
waits for `Welcome`, moves both the host hero and the remote hero, and expects
snapshots to reach the client. It also samples `SnapshotTimeline`, replays an
input through `LocalHeroPredictor`, and asserts that a landed basic attack
produces a `DamageEvent`, so all three new layers are proven inside the engine.
Success prints `LaneFight self-test OK` and exits with code 0. This is the check
that proves the shared DLLs load, the local-input path works, and the netcode
loop runs inside the engine.

The Windows Mono build includes only the `win-x64` Steam trio; Linux and macOS
builds pick their own folder. IL2CPP is not installed yet.

## 5. Threading and lifetime rules

- Pump Steam from the Unity main thread only (`host.Tick()`/`client.Poll()` call
  `SteamClient.RunCallbacks`). Do not create a background Steam thread.
- Dispose the match before the transport, and the transport before the session;
  `LaneFightGame.Leave`/`OnDestroy` already follow that order.
- Call `SteamSession.Initialize()` once per process. The bootstrap does it in
  `Awake` and reports failure in the HUD instead of throwing.
- Keep `MatchConfig` and the seed consistent; the host is authoritative.

## 6. IL2CPP and packaging notes

- Keep the API compatibility level at .NET Standard 2.1; the shared libraries
  target `netstandard2.1` and C# 9.
- `steam_appid.txt` must not ship in a release build. Steam supplies the app id
  to the installed game.
- Test a Windows IL2CPP build first, then Linux, then macOS. A Mono editor run
  does not prove IL2CPP marshaling.
- Do not add `com.unity.steamworks-api` or Steamworks.NET: the vendored
  Facepunch 2.5.2 binaries are the supported integration.

## 7. Remaining work

- Replace the IMGUI lobby with the real UI and add lobby discovery.
- Author the arena, heroes, camera rig and VFX.
- Install Linux/macOS build modules and run the two-account test in
  [steam-manual-testing.md](steam-manual-testing.md) from the player build.
