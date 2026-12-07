# ADR-1: Base Structure and Technology Stack

- **Status:** Accepted
- **Date:** 2026-12-03
- **Deciders:** Project owner
- **Supersedes:** —
- **Superseded by:** —

## 1. Context

LaneFight is a multiplayer, lane-based 3D game in the vein of Pokémon Unite. It is a
pet project built by a senior .NET developer, so cost sensitivity is high and the
architecture should lean on the owner's existing strengths.

Targets and constraints:

- **Platforms:** desktop first (Windows, macOS, Linux, Steam Deck), with mobile and
  console explicitly kept open for later.
- **Distribution:** Steam first, possibly other stores later.
- **Hosting:** start with player-hosted matches over Steam P2P with Steam Datagram
  Relay (SDR); keep the door open for dedicated servers.
- **Team:** effectively solo, part-time.
- **Budget:** near-zero until release. The only unavoidable spend is Steam Direct.

The main risks are scope (a Unite-like is content-heavy) and netcode (5v5 real-time
multiplayer is the hardest part of the project), not the choice of language.

## 2. Decision

Adopt **Unity 6 LTS (Personal)** as the client engine and **a set of engine-agnostic
.NET libraries** for simulation, protocol, and the authoritative host loop.

Summary of decisions:

1. **Client engine:** Unity 6 LTS with URP. Free under the Personal revenue
   threshold; no runtime/install fee.
2. **Shared code:** `LaneFight.Core`, `LaneFight.Net`, and `LaneFight.Host` target
   `netstandard2.1` and **C# 9**, the intersection Unity 6 and Godot 4 can consume.
   No `UnityEngine` or `Godot` types in these projects.
3. **Authoritative host:** one match loop used both in-process (listen server) and
   standalone (dedicated server). The loop is transport-agnostic.
4. **Netcode model:** server-authoritative simulation at a fixed tick, input
   messages upstream, delta-compressed snapshots downstream, client-side prediction
   for the local hero and interpolation for everyone else.
5. **Transport:** abstract `ITransport`. First implementation is Steam P2P/SDR via
   Facepunch.Steamworks; a LiteNetLib implementation exists for offline/LAN tests
   and as the migration path.
6. **Steam development:** App ID **480 (Spacewar)**, Valve's public test app, for
   all development and P2P/SDR proof-of-concept. Switch to a purchased app ID before
   release builds can be uploaded.
7. **Serialization:** MessagePack-CSharp with the `mpc` AOT code generator. Chosen
   for IL2CPP safety; MemoryPack is avoided.
8. **Content authoring:** gameplay data is authored as ScriptableObjects in Unity
   and baked to JSON in `StreamingAssets/content/`, which both client and server
   load. `Core` never references Unity.
9. **Toolchain:** free/open-source tools throughout (Blender, Mixamo, Kenney,
   Krita, GitHub Actions, GameCI, steamcmd).
10. **Version control:** Git + GitHub, text serialization, visible meta files, LFS
    for binary assets, UnityYAMLMerge for scene/prefab conflicts.

## 3. Repository layout

```
LaneFight/
├─ LaneFight.sln
├─ global.json                     # pin .NET SDK
├─ Directory.Build.props           # nullable, warnings-as-errors, LangVersion 9
├─ src/
│  ├─ LaneFight.Core/              # netstandard2.1 — no engine types
│  │  ├─ Simulation/               # Match, Tick, Hero, Minion, Lane, Objective
│  │  ├─ Combat/                   # abilities, cooldowns, damage pipeline
│  │  ├─ Math/                     # Vec2/Vec3, deterministic Rng
│  │  └─ Snapshots/                # state layout, delta writer/reader
│  ├─ LaneFight.Net/               # netstandard2.1 — wire + transport
│  │  ├─ Messages/                 # Hello, Join, InputBatch, Snapshot, Ack
│  │  ├─ Serialization/            # MessagePack formatters (AOT-safe)
│  │  └─ Transport/                # ITransport, Loopback, LiteNetLib, SteamSdr
│  ├─ LaneFight.Host/              # netstandard2.1 — authoritative match loop
│  ├─ LaneFight.Server/            # net11.0 console — entrypoint + Game Server API
│  │  └─ Steam/                    # anonymous logon, hosted SDR socket
│  └─ LaneFight.Client.Unity/      # Unity project (3D URP)
│     ├─ Assets/
│     │  ├─ Plugins/LaneFight/     # built Core/Net/Host DLLs + PDBs
│     │  ├─ Plugins/Steamworks/    # Facepunch.Steamworks + native steam_api libs
│     │  ├─ Scripts/               # asmdef: LaneFight.Client
│     │  │  ├─ Bootstrap/          # Steam init, lobby UI, match start
│     │  │  ├─ Net/                # SteamSdrTransport, HostTransport
│     │  │  ├─ Presentation/       # view registry, interpolation, camera
│     │  │  └─ Input/
│     │  ├─ Scenes/
│     │  └─ StreamingAssets/content/  # baked gameplay data
│     ├─ Packages/manifest.json
│     └─ ProjectSettings/
├─ tests/
│  └─ LaneFight.Core.Tests/        # xUnit: tick, replay hash, bot soak
├─ tools/
│  ├─ build-core.ps1               # build → copy DLLs into Unity
│  └─ steam/                       # app_build.vdf, depot_build.vdf
├─ .github/workflows/
│  ├─ core.yml                     # dotnet build + test on push
│  ├─ server.yml                   # publish linux-x64
│  └─ steam.yml                    # steamcmd upload on tag
└─ docs/adrs/
```

## 4. Project responsibilities

| Project | Target | Responsibilities |
|---|---|---|
| `LaneFight.Core` | netstandard2.1 | Pure simulation: world state, fixed-tick update, abilities, damage, lanes, objectives, deterministic RNG, snapshot layout. |
| `LaneFight.Net` | netstandard2.1 | Wire protocol, message types, serialization, `ITransport` and adapters. |
| `LaneFight.Host` | netstandard2.1 | Authoritative loop: validates inputs, advances `Core`, broadcasts snapshots, owns match lifecycle. |
| `LaneFight.Server` | net11.0 | Console entrypoint, Steam Game Server API, hosted SDR socket, headless Linux deployment. |
| `LaneFight.Client.Unity` | Unity 6 | Rendering, input, camera, UI, Steam client/lobby, presentation of snapshots, local prediction. |
| `LaneFight.Core.Tests` | net11.0 | Engine-free tests: tick behaviour, replay hashes, bot soak, protocol round-trips. |

Dependency direction is strictly `Core ← Net ← Host ← {Server, Client}`. `Core` has no
dependencies beyond the BCL.

## 5. Key constraints

- **Language ceiling:** C# 9, `netstandard2.1`. Godot's support for newer C# is not
  used, because the Unity option must remain available per-project.
- **Runtime baseline:** `LaneFight.Server` and the test project target `net11.0`,
  the SDK/runtime installed on the development machine. Shared libraries stay
  `netstandard2.1`, so the runtime choice does not affect Unity.
- **No engine types in shared code.** `Vec2`/`Vec3` are project structs; no
  `UnityEngine.Vector3`, no `Transform`, no coroutines.
- **IL2CPP stripping:** release builds strip managed code, so serializers must be
  AOT-generated. M1 uses a hand-rolled little-endian codec that is AOT-safe; MessagePack's
  `mpc` tool can replace it later without changing gameplay code.
- **Float determinism is not required.** The server is authoritative, so client
  results are always reconciled against server snapshots. Fixed-point math is a
  future decision only if rollback netcode is ever added for a 1v1 mode.
- **No allocation in the hot loop.** Snapshots and inputs are written into pooled
  buffers; entities use IDs, not object references.
- **No `UnityEngine` types on the wire.** DTOs live in `LaneFight.Net` and use
  project types only.

## 6. Networking model

### 6.1 Tick and message flow

- Server/host tick: **30 Hz** fixed step. Client render: 60+ Hz.
- Upstream: `InputBatch` (tick number, sequence, input bitflags, facing/aim).
- Downstream: `Snapshot` (server tick, acknowledged input sequence, delta-compressed
  entity state) at 30 Hz.
- Handshake: `Hello` → `Join` → `Joined` → stream. All messages carry a protocol
  version; mismatches are rejected with a clear reason.
- Clients predict only their own hero; remote heroes are interpolated between
  snapshots. Reconciliation replays unacknowledged inputs.

**M1 implementation:** `MessageCodec` carries `Hello`, `Welcome`, `Input`, and
`Snapshot` messages. `NetworkMatchHost` assigns player ids, validates input, advances
the match, and broadcasts a snapshot each tick; `NetworkMatchClient` stores the newest
snapshot and sends input for the next tick. Since M3 the host can also reserve a hero
slot for itself (`NetworkMatchHost(..., localPlayerId)` plus `SubmitLocalInput`), which
is how the Unity listen server lets the hosting player play. `SnapshotTimeline`
interpolates remote heroes about two ticks behind the newest snapshot, and
`LocalHeroPredictor` replays unacknowledged input for the local hero, sharing
`HeroMotion` with `Match.Step`. The snapshot payload still uses the raw snapshot
codec; delta compression remains future work. Hand-rolled wire messages keep the
shared libraries AOT-safe until a serializer generator is adopted.

### 6.2 Listen server vs dedicated server

- **Listen server (initial):** the hosting player runs `LaneFight.Host` in-process.
  Steam client P2P is used: host calls `CreateListenSocketP2P(0)`, publishes its
  SteamID through the lobby, clients call `ConnectP2P(hostId, 0)`. SDR hides IPs and
  removes port forwarding. Host advantage is accepted for the prototype.
- **Dedicated server (later):** `LaneFight.Server` logs on anonymously with the Steam
  Game Server API and exposes a hosted SDR socket. Clients connect to the server's
  SteamID. Same `ITransport` contract; only the adapter and entrypoint change.
- **Development transport:** `LiteNetLibTransport` and `LoopbackTransport` allow
  offline, LAN, and CI testing without Steam.

### 6.3 Security posture

Never trust the client. The host validates input ranges, ability cooldowns, movement
speed, and match state; clients receive only what they are allowed to see. Rate-limit
messages per peer. Cheat resistance is deliberately limited in the P2P phase and is
the primary reason to move to dedicated servers.

### 6.4 Steam development App ID

- Use **480 (Spacewar)** for local development: lobbies, P2P, and SDR all work.
- 480 cannot receive depot uploads; a purchased app ID is required for SteamPipe.
- `steam_appid.txt` contains `480` and lives next to the executable (and in the
  project root for editor play); Steam must be running for initialization.

## 7. Content pipeline

1. Designers author heroes, abilities, lanes, and tuning as ScriptableObjects in
   `LaneFight.Client.Unity`.
2. An editor script bakes them to JSON under `Assets/StreamingAssets/content/`.
3. The same folder is copied to the server build; `Core` loads it at match start.
4. Balance changes are data-only, with no code changes on either side.

This keeps the single source of truth in Unity's editor without leaking Unity types
into the simulation.

## 8. Toolchain (all free)

| Layer | Choice |
|---|---|
| Engine | Unity 6 LTS (Personal) |
| IDE | Visual Studio 2022 Community / VS Code + C# Dev Kit / Rider (non-commercial) |
| 3D | Blender, Mixamo |
| Models/props | Kenney, Quaternius, Poly Pizza |
| Textures | Krita, GIMP, Material Maker |
| Audio | Audacity, LMMS, freesound, Kenney audio |
| VCS | Git + GitHub, Git LFS (1 GB free) |
| CI | GitHub Actions + GameCI (`unity-builder`), `dotnet test` |
| Steam | steamcmd, GameCI `steam-deploy` |
| Diagnostics | Unity Profiler, RenderDoc, Sentry free tier |
| Task tracking | GitHub Issues/Projects |

## 9. Cost model

| Item | Cost |
|---|---|
| Unity Personal | $0 while revenue/funding < $200k/yr; ~$2,200/seat/yr above |
| Core .NET libraries and server | $0 |
| Steam App ID 480 (development) | $0 |
| Steam Direct (release) | $100 per app, recoupable after $1,000 revenue |
| Steamworks SDK, SDR, lobbies, leaderboards, Playtest, demo | $0 |
| P2P + relay hosting (initial) | $0 |
| Dedicated servers (later) | ~$5–40/mo per region; free tiers available |
| Art, animation, music | The real budget; placeholders first |
| Git LFS beyond 1 GB | ~$5/mo for 50 GB |

## 10. Milestones

| # | Deliverable | Exit criteria |
|---|---|---|
| M0 | Solution, `Core` tick loop, replay-hash tests | `dotnet test` green; two runs of the same inputs produce identical snapshot hashes |
| M1 | Loopback/LiteNetLib transport, console client + host, two capsules | Two processes move capsules in sync over UDP |
| M2 | Steam lobby + SDR handshake in Unity (App ID 480) | Host and client connect across the internet; RTT displayed |
| M3 | Snapshots, interpolation, local prediction | Local input feels immediate; remote heroes are smooth |
| M4 | 10-bot soak test and metrics | 10 simulated peers for 10k ticks; RTT, loss, bandwidth recorded |
| M5 | Unity presentation over the same sim | Arena, camera, abilities, HUD running against `LaneFight.Host` |

M0–M2 are the go/no-go gate. No art production begins before M2 passes across four
network scenarios: same machine, same LAN, one peer on a VPN, one peer on a
different network.

## 11. Consequences

### Positive

- The simulation is testable, headless, and engine-independent; most gameplay work
  runs in fast xUnit tests.
- Moving from listen server to dedicated server is a transport/entrypoint change,
  not a rewrite.
- Near-zero cost until release; the $100 Steam fee is the only mandatory spend.
- The owner's .NET experience is applied to the hardest part (netcode) rather than
  to engine-specific glue.
- The Unity choice maximizes the mobile/console path, which Godot cannot match
  without a paid porting partner.

### Negative / risks

- Unity licensing and the mandatory Personal splash; the ~$200k threshold forces a
  paid tier.
- C# 9 / `netstandard2.1` caps language features in shared code.
- IL2CPP stripping can break reflection-based code; mitigated by AOT serializers
  and by testing release builds early.
- Listen-server P2P is cheat-prone and gives the host an advantage; accepted for the
  pet-project phase.
- A Unite-like is content-heavy; art, animation, and VFX are the dominant cost and
  schedule risk, not the engine.
- Steam SDR ties the initial multiplayer experience to Steam; other stores will need
  a second transport or a relay service.

## 12. Alternatives considered

| Alternative | Why rejected |
|---|---|
| **Godot 4 + C#** | Truly free and no license risk, but weaker 3D/mobile ecosystem, no official console path, and GodotSteam's C# bindings are the weak link for a Steam multiplayer game. |
| **MonoGame** | Cheapest runtime and pure .NET, but no editor, no 3D tooling; rebuilds too much for a content-heavy 3D game. |
| **Unity with Netcode for GameObjects / Mirror** | Faster to start, but couples gameplay to Unity and conflicts with the engine-agnostic authoritative sim. Custom netcode is the point. |
| **Photon Fusion/Quantum** | Convenient, but free tiers cap CCU and add recurring cost; Steam SDR is free and sufficient initially. |
| **Rollback netcode (GGPO-style)** | Strong for 1v1 fighting games, unnecessary complexity for team-based authoritative play. |
| **Stride / Flax** | Attractive C# engines with too small an ecosystem for a commercial multiplayer title. |

## 13. Open questions

- Player count per match: 5v5 (Unite-like) or smaller, which directly affects
  bandwidth, map design, and tuning.
- Match length and objective design.
- Whether a future 1v1 mode justifies deterministic rollback.
- Timing for mobile and console ports.
- Art direction and the placeholder-to-production asset plan.

## 14. Immediate next steps

1. Install Unity 6 LTS via Unity Hub; create a 3D URP project at
   `src/LaneFight.Client.Unity`; pin the version.
2. Create the solution and projects with the targets and constraints above.
3. Add `Directory.Build.props`, `.editorconfig`, `.gitignore`, `.gitattributes`.
4. Implement `tools/build-core.ps1` to copy built DLLs and PDBs into
   `Assets/Plugins/LaneFight/`.
5. Start M0: tick loop, `PlayerInput`, snapshot writer/reader, replay-hash test.
