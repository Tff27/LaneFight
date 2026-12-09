# AGENTS.md

LaneFight is a multiplayer, lane-based 3D game (Pokémon Unite-like). The game client
will be Unity 6; gameplay lives in engine-agnostic .NET libraries. Read
`docs/adrs/adr-1-base-structure.md` before changing project structure, targets, or
netcode — it is the accepted design and records the Unity/Godot/MonoGame tradeoffs.

## Commands

- Build: `dotnet build LaneFight.sln`
- Test: `dotnet test LaneFight.sln`
- One test class: `dotnet test tests/LaneFight.Core.Tests --filter "FullyQualifiedName~MatchDeterminismTests"`
- One network test: `dotnet test tests/LaneFight.Net.Tests --filter "FullyQualifiedName~NetworkSessionTests"`
- Release tests (closer to IL2CPP behaviour): `dotnet test -c Release`
- Server smoke run: `dotnet run --project src/LaneFight.Server`
- UDP host: `dotnet run --project src/LaneFight.Server -- --host --port 7777`
- Loopback host+client demo: `dotnet run --project src/LaneFight.Server -- --loopback`
- Steam host: `dotnet run --project src/LaneFight.Server -- --steam-host`
- Steam client: `dotnet run --project src/LaneFight.Client.Console -- --steam-join <lobbyId>`
- Single-account Steam smoke: `dotnet run --project src/LaneFight.Server -- --steam-loopback`
- Console client: `dotnet run --project src/LaneFight.Client.Console -- --connect 127.0.0.1:7777`
- Copy shared DLLs for Unity: `.\tools\build-core.ps1`
- Publish Steam test folders: `.\tools\publish-steam.ps1 [-Runtime win-x64|linux-x64|osx-x64|osx-arm64]`
- Unity build + player self-test: `.\tools\unity-player-check.ps1`
- Unity player build (headless): `& "C:\Program Files\Unity\Hub\Editor\6000.6.12f1\Editor\Unity.exe" -batchmode -nographics -quit -projectPath src\LaneFight.Client.Unity -executeMethod LaneFight.UnityClient.EditorTools.LaneFightBuild.BuildWindows64FromCommandLine -logFile artifacts\unity-build.log`
- Unity in-player smoke test: `.\artifacts\unity-build\LaneFight.exe -batchmode -nographics -lanefight-selftest -logFile artifacts\unity-selftest.log`

Warnings are errors (`TreatWarningsAsErrors`); a successful build must have 0 warnings.
No formatter, linter, or typecheck step is configured — build + test is the verification.

## Layout

- `src/LaneFight.Core` — pure simulation: `Vec2`, `Rng`, `Match` tick loop, snapshots.
- `src/LaneFight.Net` — `MessageCodec`, protocol constants, `ITransport`, loopback and
  LiteNetLib transports; no engine types.
- `src/LaneFight.Host` — authoritative `MatchHost` plus `NetworkMatchHost`/`NetworkMatchClient`.
- `src/LaneFight.Steam` — Steam session, lobby metadata, and SDR `ITransport`.
- `third_party/facepunch` — vendored Facepunch.Steamworks 2.5.2 managed wrappers and
  Windows/Linux/macOS `steam_api` natives (see its `README.md`).
- `src/LaneFight.Server` — console entrypoint (`net11.0`): smoke, UDP host, loopback demo.
- `src/LaneFight.Client.Console` — scripted console client (`net11.0`).
- `src/LaneFight.Client.Unity` — Unity 6.6 (6000.6.12f1) URP project: `Assets/Scripts`
  holds the lobby/transport loop and primitive arena view, `Assets/Editor` holds the
  plugin import settings and Windows build entry points. Unity-generated `Library/`,
  `.csproj`/`.sln`, and the staged `Assets/Plugins/LaneFight` binaries are ignored.
- `tests/LaneFight.Core.Tests` — xUnit (`net11.0`); `TestWorld` builds configs and scripted inputs.
- `tests/LaneFight.Net.Tests` — xUnit (`net11.0`): message codecs, loopback/UDP transports,
  in-process host/client sessions.
- Dependency direction is `Core <- Net <- {Host, Steam} <- {Server, Client.Console,
  Unity client}`. `Steam` depends on `Net`, not `Host`.
- The Unity project is pinned to editor `6000.6.12f1` (Unity 6.6 tech stream) in
  `ProjectSettings/ProjectVersion.txt`. Keep it in sync with the installed Hub editor; do
  not open it with a different major. `build-core.ps1` falls back to
  `artifacts/unity-plugins/LaneFight` only when the project folder is missing.
- The Unity editor scripts apply Steam plugin platform settings on every domain reload.
  If you replace the staged DLLs, rerun `tools/build-core.ps1`; do not hand-edit the
  generated `.meta` platform data.

## Hard constraints

- `Core`, `Net`, `Host`, `Steam` target `netstandard2.1` + **C# 9** for Unity/IL2CPP
  compatibility. No `UnityEngine`/`Godot` types, no file-scoped namespaces, no
  `init`/positional records (netstandard2.1 has no `IsExternalInit`), no `System.Random`.
  Steam types stay out of `Core`, `Net`, and `Host`.
- Determinism is a tested contract. Use `LaneFight.Core.Math.Rng`; keep iteration order
  stable; avoid wall-clock time and allocations inside `Match.Step`.
- Inputs are untrusted. `Match.Step` clamps movement, ignores unknown player ids, and maps
  NaN/Inf to zero. Preserve these checks when adding input.
- `global.json` pins SDK 11.0.100; server/tests target `net11.0` because no .NET 8 runtime
  is installed. Do not retarget the shared libraries away from `netstandard2.1`.
- `LangVersion 9.0` is set in each shared csproj because a `TargetFramework` condition in
  `Directory.Build.props` is evaluated before the project sets `TargetFramework`.
- `Directory.Build.props` disables implicit usings; add explicit `using` directives.
- `LaneFight.Steam` is optional; keep Steamworks types out of `Core`, `Net`, and `Host`.
  Facepunch ships separate managed wrappers per native library name: Win64
  (`steam_api64`) and Posix (`libsteam_api`). `Directory.Build.props` selects one from
  the build host; `-p:LaneFightSteamPlatform=Posix` cross-builds the Posix flavor.
  Do not reference the Facepunch NuGet package: it has the Windows wrapper only.
- Steam development uses App ID 480 (`steam_appid.txt`); a purchased app id is required
  before release uploads.

## Netcode and snapshots

- Fixed 30 Hz tick (`Match.TickRate`); `Match.FixedDeltaTime` is the only time step.
- Snapshot codec is hand-rolled little-endian (`SnapshotWriter`/`SnapshotReader`), magic
  `0x4E53464C`, version 1. MessagePack is planned for messages but not implemented.
- Adding a snapshot field means updating writer, reader, `MaxSizeFor`, and the round-trip
  tests together. Bump `Version` for incompatible layout changes.
- `SnapshotWriter.Write`/`SnapshotReader.Read` take `(buffer, offset, ...)` so a snapshot
  can follow the one-byte message type. `MaxSizeFor` does not include that byte; callers
  must allocate `1 + SnapshotWriter.MaxSizeFor(heroCount)`.
- M1 wire messages are in `LaneFight.Net.Messages`: `Hello` (1), `Welcome` (2), `Input` (3),
  `Snapshot` (4). Little-endian, fixed size for control messages, snapshot payload is the
  raw snapshot codec. Unknown types and malformed/truncated packets return `false` from
  `MessageCodec.TryRead*`; never throw on remote data.
- `NetworkMatchHost` assigns player ids to the lowest free hero slot (player id == hero
  index), sends `Welcome` reliably, and broadcasts one snapshot per tick unreliably. It
  drops input from unassigned peers, input whose `PlayerId` does not match the peer slot,
  and unknown message types. It keeps only the newest input per player per tick and drains
  at most 256 packets per tick. A disconnected peer frees its slot for reuse; slots are
  never handed out twice at once.
- Pass `localPlayerId` to `NetworkMatchHost` to run a listen server: the host reserves that
  hero slot and drives it with `SubmitLocalInput`, while peers fill the rest and
  `ConnectedPlayers` counts the local player. The default constructor is the dedicated
  server (no local hero), and `SubmitLocalInput` throws there. Local input gets the same
  clamping/sanitising as remote input because `Match.Step` is the only validator.
- `NetworkMatchClient` sends `Hello` on connect, stores the newest snapshot, and sends
  input for `Tick + 1` (returning that tick so a predictor can track it).
- `SnapshotTimeline` buffers client snapshots and samples a render cursor about two
  ticks behind the newest snapshot, so remote heroes lerp between packets instead of
  teleporting. Duplicate and out-of-order snapshots are dropped, and the cursor never
  extrapolates past the newest snapshot.
- `LocalHeroPredictor` replays inputs the host has not acknowledged yet from the newest
  snapshot, so the local hero responds before the round trip completes. A missing tick
  predicts as idle exactly like the host, prediction is capped at `MaxPredictedTicks`,
  and the next snapshot re-bases the prediction.
- `Match.Step` integrates movement through `HeroMotion` (`Velocity`/`Advance`), which
  sanitises NaN/Inf and clamps to the arena. Prediction shares that code, so change
  movement rules there rather than duplicating them.
- `DamageTracker` compares hero health between consecutive snapshots and queues
  `DamageEvent`s (hero id, amount, killing blow). It is the presentation contract for
  hit feedback and needs no wire change. The first snapshot is only a baseline;
  stale/duplicate ticks and healing do not emit damage.
- LiteNetLib is 2.1.5 with `EventBasedNetListener`; call `reader.Recycle()` after copying
  inbound bytes. `LiteNetLibTransport.LocalPort` exposes the bound port (use `0` in tests).
- `SteamSession.Initialize` calls `SteamClient.Init(480, false)`. Callbacks are pumped by
  `SteamSdrTransport.Poll`/`SteamSession.Pump`, never a background thread.
- Lobby metadata keys are `lanefight.protocol`, `lanefight.host`, and `lanefight.name`.
  The client rejects a protocol mismatch and connects to the published host id.
- SDR connections must be accepted in `OnConnecting`. The host keys peers by connection id,
  because `ConnectionInfo.Identity` is an IP placeholder at `OnConnected`; the SteamID only
  appears on messages. The client sees the host as peer 1.
- `SteamSdrTransport` implements `IPeerMetrics`; RTT is parsed from Steam's
  `DetailedStatus()` text because Facepunch exposes no typed ping value.
- `ConnectP2P` returns handle `0` on refusal, and Facepunch's `ConnectRelay` throws
  `ArgumentException("Invalid Connection")` before the endpoint is built.
  `RelayClientEndpoint` catches it and exposes `SteamSdrTransport.ConnectionFailure`
  with the same-account hint; later disconnects are mapped by
  `SteamConnectionDiagnostics.Describe(ConnectionInfo.EndReason)`. Keep both paths.
- Dead heroes are skipped entirely (no movement, no attacks); respawn is not implemented.

## Testing

- Determinism tests run 600 ticks and compare exact hashes/floats. Do not relax them to
  approximate equality; a mismatch is a real replay bug.
- `TestWorld.CloseRangeConfig()` spawns teams 4 units apart so basic attacks land; reuse it
  for combat tests instead of adding position setters to `Hero`.
- `LaneFight.Core.Tests` must stay engine-free; simulation tests run without Unity.
- Snapshot tests expect `InvalidDataException` for bad magic and truncation.
- `LaneFight.Net.Tests` includes one real UDP handshake/packet test on `127.0.0.1` with a
  5-second deadline; keep network tests bounded and polling-based, not `Sleep`-timed.
- Session tests must create `NetworkMatchHost` and `NetworkMatchClient` before calling
  `LoopbackTransport.Connect()`, otherwise the host misses the `PeerConnected` event.
  `HostLocalPlayerTests` covers listen-server slot reservation, local input, and slot
  reuse after a disconnect.
- `LaneFight.Steam.Tests` never initializes Steam; a fake `IRelayEndpoint` covers peer
  mapping, message routing, send slicing, ping delegation, connection state/failure,
  and disposal. `SteamConnectionDiagnosticsTests` covers the reason-to-text mapping.
- `--steam-loopback` is the single-account proof and runs in one process. Steam rejects a
  P2P connection between two processes signed in as the same user (`ConnectP2P` returns 0),
  so the cross-process host/client test is manual and needs two accounts or two machines.
- Unity checks are manual and require an activated editor license: stage plugins, build the
  Windows player, then run it with `-lanefight-selftest`. The self-test drives a loopback
  host/client inside Unity without Steam and prints `LaneFight self-test OK`.

## Repo and ops

- Public GitHub repo: `https://github.com/Tff27/LaneFight`, branch `main`.
- CI is `.github/workflows/core.yml` (push to `main` and every PR): restore, Release
  build, Release test, TRX artifact. On pushes to `main`, a `tag` job runs after tests and
  creates the next `v0.0.x` tag. `1.0.0` is only allowed after an explicit beta exit.
- `bin/`, `obj/`, and `artifacts/` are ignored. Unity's generated `.csproj`/`.sln` are
  ignored only under `src/LaneFight.Client.Unity`; the root `LaneFight.sln` is tracked.
- `third_party/facepunch` binaries are tracked directly. git-lfs is not installed, so LFS
  rules in `.gitattributes` stay commented out; keep that folder small (managed wrappers
  and the three `steam_api` natives only).
