# LaneFight

[![Core CI](https://github.com/Tff27/LaneFight/actions/workflows/core.yml/badge.svg)](https://github.com/Tff27/LaneFight/actions/workflows/core.yml)

**A multiplayer, lane-based 3D game in the spirit of Pokémon Unite.**

LaneFight is a pet project about building a real-time, team-based game with a
deterministic simulation at its core, an authoritative host, and a Unity client
that renders what the simulation says is true.

The foundation is in place and replay-tested: an engine-free 30 Hz simulation, an
authoritative host, UDP and Steam transports, and a Unity 6 client that hosts or
joins a match over Steam. Heroes are still primitives and the lobby is a debug
HUD, but a real match runs end to end.

## Status

**M1 - networking: complete**

- 30 Hz fixed-tick match loop
- Movement, arena bounds, basic attacks, cooldowns, kills and deaths
- Deterministic RNG and replay-safe state hashing
- Versioned binary snapshots
- Loopback and LiteNetLib UDP transports behind one `ITransport` boundary
- Console host and client exchanging inputs and snapshots over UDP

**M2 - Steam lobby and SDR: complete**

- Steam session, lobby creation/join, and metadata handshake on App ID 480
- Steam Datagram Relay (SDR) transport behind the same `ITransport` boundary
- Console host and client that play over Steam instead of raw UDP
- Matched Windows, Linux, and macOS Steam binaries vendored under
  `third_party/facepunch`
- Actionable SDR failure messages, including the single-account limitation
- RTT shown by both console tools

**M3 - Unity client and prediction: in progress**

- Unity 6 (6000.6.12f1) URP project with a Steam lobby, host/join flow, and a
  primitive arena
- Listen-server host: the hosting player owns hero 0 and drives it with local
  input instead of watching an idle hero
- Remote heroes rendered from an interpolation buffer; the local hero predicted
  from unacknowledged input and reconciled against each snapshot
- Arena feedback: billboard health bars, a white hit flash and scale punch on
  damage, and dead heroes hidden, driven by snapshot health drops (no extra wire
  message)
- Headless verification: a Windows player build plus an in-player loopback
  self-test (`tools/unity-player-check.ps1`)
- Next: authored content and the real two-account Steam run

132 tests cover determinism, replays, snapshots, combat, message codecs,
transports, live sessions, listen-server slots, interpolation, prediction,
damage tracking, lobby metadata, ping parsing, diagnostics, and SDR peer routing.

Linux, macOS, and Steam Deck builds are prepared but have not been run on those
platforms yet, and the real Steam handshake still needs two accounts or two
machines.

## Technology

| Layer | Choice |
| --- | --- |
| Simulation | C# on .NET Standard 2.1 |
| Server and tests | .NET 11 |
| Client | Unity 6 (6000.6.12f1) + URP |
| Multiplayer (development) | LiteNetLib over UDP and Steam P2P + SDR |
| Multiplayer (release, planned) | Steam P2P + SDR via Facepunch.Steamworks |
| Distribution (planned) | Steam |

Shared gameplay code targets .NET Standard 2.1 and C# 9 so Unity and IL2CPP can
consume it unchanged. The simulation never references `UnityEngine`.

## Repository layout

```
src/
  LaneFight.Core/          Pure simulation: math, RNG, match loop, snapshots
  LaneFight.Net/           Message codec, protocol constants, transports
  LaneFight.Host/          Authoritative match loop, network host and client
  LaneFight.Steam/         Steam session, lobby, and SDR transport
  LaneFight.Server/        Console entry point: host and loopback demo
  LaneFight.Client.Console/  Console client that plays over UDP or Steam
  LaneFight.Client.Unity/  Unity 6 URP client: lobby, input, arena view
tests/
  LaneFight.Core.Tests/    xUnit tests for the simulation
  LaneFight.Net.Tests/     xUnit tests for codecs, transports, sessions
  LaneFight.Steam.Tests/   xUnit tests for lobby, relay routing, diagnostics
tools/
  build-core.ps1           Builds shared DLLs for the Unity project
  unity-player-check.ps1   Builds a Windows player and runs the in-player test
  publish-steam.ps1        Publishes self-contained Steam host/client folders
third_party/
  facepunch/               Vendored Facepunch.Steamworks 2.5.2 (Windows/Linux/macOS)
docs/
  adrs/                    Architecture decision records
  steam-manual-testing.md  Two-account and two-machine checklist
  unity-integration.md     Unity plugin layout and transport wiring
```

Dependencies flow one way: `Core` → `Net` → {`Host`, `Steam`} → {`Server`,
`Client.Console`, Unity client}. The client never talks to `Core` directly; it
exchanges snapshots and inputs with the host, exactly as a remote player would.

## Getting started

### Prerequisites

- .NET SDK **11.0.100** (pinned by `global.json`)
- PowerShell 7+ for the shared-DLL and Unity check scripts
- Steam running and logged in for the Steam transport (App ID 480)
- Unity 6 (6000.6.12f1) with a Personal license for the client; the pinned
  editor is recorded in `src/LaneFight.Client.Unity/ProjectSettings/ProjectVersion.txt`

### Build and test

```powershell
dotnet build LaneFight.sln
dotnet test LaneFight.sln
```

### Run a UDP host

```powershell
dotnet run --project src/LaneFight.Server -- --host --port 7777
```

The host advances a match at 30 Hz, prints a state hash once per second, and
accepts clients on the chosen UDP port. Stop it with Ctrl+C.

### Connect a console client

In a second terminal:

```powershell
dotnet run --project src/LaneFight.Client.Console -- --connect 127.0.0.1:7777 --seconds 10
```

The client walks its hero in a circle, attacks every 45 ticks, and prints the
position and health it receives from the host.

### Try the loopback demo

```powershell
dotnet run --project src/LaneFight.Server -- --loopback
```

This runs a host and client in one process over the in-memory transport, which is
useful on machines without network access and as a quick smoke check.

### Host and join over Steam

Start Steam and log in, then host a lobby:

```powershell
dotnet run --project src/LaneFight.Server -- --steam-host --lobby-name "Test match"
```

The host prints a numeric lobby id. Join it from another account or machine:

```powershell
dotnet run --project src/LaneFight.Client.Console -- --steam-join <lobbyId> --seconds 20
```

Both sides print the round-trip time reported by Steam. Development uses App ID
**480 (Spacewar)**, so `steam_appid.txt` contains `480` and Steam must already be
running.

To exercise the Steam lobby and SDR transport with a single account, run the
in-process Steam loopback:

```powershell
dotnet run --project src/LaneFight.Server -- --steam-loopback
```

Steam refuses a P2P connection between two processes signed in as the same user,
so use two accounts or two machines for the real host/client flow. When that
happens, the client now prints the reason and the same-account hint instead of a
bare `Invalid Connection`. See
[docs/steam-manual-testing.md](docs/steam-manual-testing.md) for the full
two-account checklist.

To test on a second machine without the .NET SDK, publish both sides:

```powershell
.\tools\publish-steam.ps1                  # Windows x64: artifacts/publish/win-x64
.\tools\publish-steam.ps1 -Runtime linux-x64
.\tools\publish-steam.ps1 -Runtime osx-arm64
```

Each target gets a `server` and a `client` folder with the runtime, the Steam
wrapper, the right native library, and `steam_appid.txt`. Copy a whole folder to
its machine and run the executables inside it.

### Play in Unity

```powershell
.\tools\build-core.ps1      # stage the shared DLLs into the Unity project
.\tools\unity-player-check.ps1   # optional: build a player and self-test it
```

Open `src/LaneFight.Client.Unity` with Unity Hub and press Play. **Host a lobby**
creates a Steam lobby and puts you in control of hero 0; **Join lobby** takes a
numeric lobby id from the host's HUD. Because Steam rejects P2P connections
between two processes signed in as the same account, pair a Unity host with the
console client or a second machine.

Shared assemblies land at `Assets/Plugins/LaneFight`; `win-x64`, `linux-x64`, and
`osx` each get a `LaneFight.Steam.dll`, the matching Facepunch wrapper, and the
matching `steam_api` native library. See
[docs/unity-integration.md](docs/unity-integration.md) for import settings,
headless commands, and wiring.

## How the simulation works

Each tick is a pure function of the previous state and a set of player inputs:
movement is clamped to the arena, attacks resolve in hero-id order, and the
deterministic RNG is the only source of randomness. Running the same match twice
with the same seed and inputs produces the same state hash — and the test suite
checks exactly that.

Snapshots are written as a small, versioned little-endian binary format and sent
to clients inside `Snapshot` messages. Clients smooth them with an interpolation
buffer and predict their own hero between snapshots; delta compression is still
future work.

## How networking works

The host owns the match. Clients send `Hello` with a protocol version, receive a
`Welcome` with their player id, and then send `Input` messages at 30 Hz. The host
validates each packet, advances one fixed tick, and broadcasts a `Snapshot` to
every assigned player.

Player ids are assigned by the host, never chosen by the client, and always map to
a hero slot. A listen host reserves slot 0 for itself and feeds it local input, so
the hosting player is a player rather than a spectator; a dedicated server leaves
every slot to peers. Inputs carrying the wrong player id, unknown message types,
truncated packets, and corrupt snapshots are dropped instead of being applied or
throwing.

For Steam play, `SteamSession` initializes App ID 480, the host creates a lobby
and publishes the protocol version plus its SteamID as lobby metadata, and
`SteamSdrTransport` carries the same messages over Valve's relay network. SDR
hides peer IPs and removes port forwarding; the host still assigns player ids and
validates every input. The console host and client print the Steam-reported RTT
once per second.

## Roadmap

| # | Milestone | State |
| --- | --- | --- |
| M0 | Deterministic simulation, snapshots, replay tests | Done |
| M1 | Loopback and LiteNetLib transports, console client and host | Done |
| M2 | Steam lobby and SDR handshake with App ID 480 | Done |
| M3 | Unity client, listen-server input, interpolation and prediction | In progress |
| M4 | Ten-bot soak test with RTT and bandwidth metrics | Planned |
| M5 | Authored presentation: arena, heroes, UI, VFX | Planned |

M0-M2 are the go/no-go gate. No art production starts before networking works
across a LAN, a VPN, and two separate networks.

## Versioning

Every successful push to `main` creates an annotated tag: `v0.0.0` first, then
`v0.0.1`, `v0.0.2`, and so on. Tags are only created after the Release build and
tests pass, and re-runs of the same commit are skipped.

The project stays on `0.x` during beta. `1.0.0` is deliberately not automated: it
will only be published after an explicit decision that the game is out of beta.

## Design notes

Architecture decisions live in [docs/adrs](docs/adrs). Start with
[ADR-1: Base Structure and Technology Stack](docs/adrs/adr-1-base-structure.md),
which covers the engine choice, repository layout, netcode model, costs, and
milestones. [ADR-2: Steam Lobby and SDR Transport](docs/adrs/adr-2-steam-transport.md)
records the M2 integration choices.

`AGENTS.md` contains working notes for AI-assisted development; it is not part
of the player-facing documentation.

## Contributing

This is a personal project, but questions, bug reports, and suggestions are
welcome. For anything larger than a small fix, open an issue first so the design
can be discussed before code is written.

## License

No license has been chosen yet. Until one is added, all rights are reserved.
