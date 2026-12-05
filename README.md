# LaneFight

[![Core CI](https://github.com/Tff27/LaneFight/actions/workflows/core.yml/badge.svg)](https://github.com/Tff27/LaneFight/actions/workflows/core.yml)

**A multiplayer, lane-based 3D game in the spirit of Pokémon Unite.**

LaneFight is a pet project about building a real-time, team-based game with a
deterministic simulation at its core, an authoritative host, and a Unity client
that renders what the simulation says is true.

The Unity client does not exist yet. What exists is the foundation that is
painful to retrofit later: a fast, engine-free match simulation with tests that
prove it replays exactly, plus a working UDP host and console client.

## Status

**M1 - networking: complete**

- 30 Hz fixed-tick match loop
- Movement, arena bounds, basic attacks, cooldowns, kills and deaths
- Deterministic RNG and replay-safe state hashing
- Versioned binary snapshots
- Loopback and LiteNetLib UDP transports behind one `ITransport` boundary
- Console host and client exchanging inputs and snapshots over UDP
- 41 tests covering determinism, replays, snapshots, combat, message codecs,
  transports, and live sessions

**M2 - Steam lobby and SDR: in progress**

- Steam session, lobby creation/join, and metadata handshake on App ID 480
- Steam Datagram Relay (SDR) transport behind the same `ITransport` boundary
- Console host and client that play over Steam instead of raw UDP
- Matched Windows, Linux, and macOS Steam binaries vendored under
  `third_party/facepunch`
- Actionable SDR failure messages, including the single-account limitation
- 86 tests, including lobby metadata, ping parsing, diagnostics, and SDR peer
  routing
- RTT shown by both console tools

The Steam path is implemented in the engine-agnostic libraries. The remaining
M2 work is the Unity lobby UI and in-client transport wiring, which needs Unity
installed. Linux, macOS, and Steam Deck builds are prepared but have not been run
on those platforms yet.

## Technology

| Layer | Choice |
| --- | --- |
| Simulation | C# on .NET Standard 2.1 |
| Server and tests | .NET 11 |
| Client (planned) | Unity 6 + URP |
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
  LaneFight.Client.Console/  Console client that plays over UDP
tests/
  LaneFight.Core.Tests/    xUnit tests for the simulation
  LaneFight.Net.Tests/     xUnit tests for codecs, transports, sessions
tools/
  build-core.ps1           Builds shared DLLs for the Unity project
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
- PowerShell 7+ for the shared-DLL helper script
- Steam running and logged in for the Steam transport (App ID 480)
- Unity 6 LTS later; it is not needed for the M0-M2 console work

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

### Prepare DLLs for Unity

```powershell
.\tools\build-core.ps1
```

While `src/LaneFight.Client.Unity` does not exist, the script writes the DLLs to
`artifacts/unity-plugins/LaneFight`. Once the Unity project is created, it copies
them into `Assets/Plugins/LaneFight` instead. Shared assemblies land at the root;
`win-x64`, `linux-x64`, and `osx` each get a `LaneFight.Steam.dll`, the matching
Facepunch wrapper, and the matching `steam_api` native library. See
[docs/unity-integration.md](docs/unity-integration.md) for import settings and
wiring.

## How the simulation works

Each tick is a pure function of the previous state and a set of player inputs:
movement is clamped to the arena, attacks resolve in hero-id order, and the
deterministic RNG is the only source of randomness. Running the same match twice
with the same seed and inputs produces the same state hash — and the test suite
checks exactly that.

Snapshots are written as a small, versioned little-endian binary format and sent
to clients inside `Snapshot` messages. Delta compression and interpolation arrive
with M3.

## How networking works

The host owns the match. Clients send `Hello` with a protocol version, receive a
`Welcome` with their player id, and then send `Input` messages at 30 Hz. The host
validates each packet, advances one fixed tick, and broadcasts a `Snapshot` to
every assigned player.

Player ids are assigned by the host, never chosen by the client. Inputs carrying
the wrong player id, unknown message types, truncated packets, and corrupt
snapshots are dropped instead of being applied or throwing.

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
| M2 | Steam lobby and SDR handshake with App ID 480 | In progress (console path done; Unity pending) |
| M3 | Snapshot interpolation and local prediction | Planned |
| M4 | Ten-bot soak test with RTT and bandwidth metrics | Planned |
| M5 | Unity presentation over the same simulation | Planned |

M0–M2 are the go/no-go gate. No art production starts before networking works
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
