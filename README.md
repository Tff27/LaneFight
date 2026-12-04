# LaneFight

[![Core CI](https://github.com/Tff27/LaneFight/actions/workflows/core.yml/badge.svg)](https://github.com/Tff27/LaneFight/actions/workflows/core.yml)

**A multiplayer, lane-based 3D game in the spirit of Pokémon Unite.**

LaneFight is a pet project about building a real-time, team-based game with a
deterministic simulation at its core, an authoritative host, and a Unity client
that renders what the simulation says is true.

The playable client does not exist yet. What exists is the foundation that is
painful to retrofit later: a fast, engine-free match simulation with tests that
prove it replays exactly.

## Status

**M0 — simulation core: complete**

- 30 Hz fixed-tick match loop
- Movement, arena bounds, basic attacks, cooldowns, kills and deaths
- Deterministic RNG and replay-safe state hashing
- Versioned binary snapshots
- 20 tests covering determinism, replays, snapshots, and combat rules

The next milestone is M1: real UDP networking between a console host and client.

## Technology

| Layer | Choice |
| --- | --- |
| Simulation | C# on .NET Standard 2.1 |
| Server and tests | .NET 11 |
| Client (planned) | Unity 6 + URP |
| Multiplayer (planned) | Steam P2P + SDR via Facepunch.Steamworks |
| Distribution (planned) | Steam |

Shared gameplay code targets .NET Standard 2.1 and C# 9 so Unity and IL2CPP can
consume it unchanged. The simulation never references `UnityEngine`.

## Repository layout

```
src/
  LaneFight.Core/      Pure simulation: math, RNG, match loop, snapshots
  LaneFight.Net/       Protocol constants and the transport abstraction
  LaneFight.Host/      Authoritative match loop used by host and server
  LaneFight.Server/    Console entry point
tests/
  LaneFight.Core.Tests/  xUnit tests for the simulation
tools/
  build-core.ps1       Builds shared DLLs for the Unity project
docs/
  adrs/                Architecture decision records
```

Dependencies flow one way: `Core` → `Net` → `Host` → `{Server, Unity client}`.
The client never talks to `Core` directly; it exchanges snapshots and inputs with
the host, exactly as a remote player would.

## Getting started

### Prerequisites

- .NET SDK **11.0.100** (pinned by `global.json`)
- PowerShell 7+ for the shared-DLL helper script
- Unity 6 LTS later; it is not needed for M0

### Build and test

```powershell
dotnet build LaneFight.sln
dotnet test LaneFight.sln
```

### Run the headless host

```powershell
dotnet run --project src/LaneFight.Server
```

The server advances a match for ten idle ticks and prints its tick, hero count,
and state hash.

### Prepare DLLs for Unity

```powershell
.\tools\build-core.ps1
```

While `src/LaneFight.Client.Unity` does not exist, the script writes the DLLs to
`artifacts/unity-plugins/LaneFight`. Once the Unity project is created, it copies
them into `Assets/Plugins/LaneFight` instead.

## How the simulation works

Each tick is a pure function of the previous state and a set of player inputs:
movement is clamped to the arena, attacks resolve in hero-id order, and the
deterministic RNG is the only source of randomness. Running the same match twice
with the same seed and inputs produces the same state hash — and the test suite
checks exactly that.

Snapshots are written as a small, versioned little-endian binary format. The
wire format will grow into delta-compressed snapshots once networking exists.

## Roadmap

| # | Milestone | State |
| --- | --- | --- |
| M0 | Deterministic simulation, snapshots, replay tests | Done |
| M1 | Loopback and LiteNetLib transports, console client and host | Next |
| M2 | Steam lobby and SDR handshake with App ID 480 | Planned |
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
milestones.

`AGENTS.md` contains working notes for AI-assisted development; it is not part
of the player-facing documentation.

## Contributing

This is a personal project, but questions, bug reports, and suggestions are
welcome. For anything larger than a small fix, open an issue first so the design
can be discussed before code is written.

## License

No license has been chosen yet. Until one is added, all rights are reserved.
