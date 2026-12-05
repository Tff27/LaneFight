# ADR-2: Steam Lobby and SDR Transport

- **Status:** Accepted
- **Date:** 2026-12-05
- **Deciders:** Project owner
- **Supersedes:** -
- **Superseded by:** -

## 1. Context

M2 needs a Steam lobby and a Steam Datagram Relay (SDR) handshake so a host and
client can connect without port forwarding. The simulation, protocol, and host
loop must stay engine-agnostic (`netstandard2.1`, C# 9) because the Unity client
will consume the same assemblies. Development uses App ID **480 (Spacewar)**.

The existing `ITransport` boundary already supports loopback and LiteNetLib UDP.
M2 should add Steam without letting Steam types leak into `Core`, `Net`, or
`Host`.

## 2. Decision

1. **Separate project.** Add `src/LaneFight.Steam` (`netstandard2.1`, C# 9),
   referencing `LaneFight.Net` and the vendored Facepunch.Steamworks 2.5.2
   binaries. Keeping the Steam dependency out of `Net` lets non-Steam builds and
   tests stay free of native Steam libraries.
2. **Manual callback pump.** `SteamSession.Initialize` calls
   `SteamClient.Init(480, false)` and exposes `Pump()`. The session does not start
   a callback thread; `SteamSdrTransport.Poll()` pumps Steam and then the relay
   endpoint. The game loop remains single-threaded.
3. **Lobby metadata handshake.** The host publishes:
   - `lanefight.protocol` - protocol version (currently 1)
   - `lanefight.host` - host SteamID
   - `lanefight.name` - human-readable lobby name

   The client joins by lobby id, rejects a protocol mismatch, and connects to the
   published host id (falling back to the lobby owner).
4. **SDR transport.** `SteamSdrTransport` implements `ITransport` and
   `IPeerMetrics`. The host opens a relay socket on virtual port 0 and assigns
   peer ids in connection order; the client sees the host as peer 1.
   Host peers are keyed by Steam connection id because `ConnectionInfo.Identity`
   is an IP placeholder at `OnConnected` time; the SteamID only appears on
   messages. Relay connections are accepted explicitly in `OnConnecting`.
5. **Console proof.** `LaneFight.Server --steam-host` creates the lobby and runs
   the authoritative match. `LaneFight.Client.Console --steam-join <id>` joins
   and plays. Both print Steam-reported RTT once per second.
6. **Single-account smoke mode.** `LaneFight.Server --steam-loopback` runs a
   Steam host and client in one process. Steam rejects P2P connections between
   two processes signed in as the same user, so the cross-process flow needs two
   accounts or two machines.
7. **App ID and development file.** `steam_appid.txt` contains `480` and is
   copied next to the console executables. A purchased app id replaces it before
   any release build.
8. **Cross-platform binaries.** The official NuGet package ships only the
   Windows managed wrapper and `steam_api64.dll`. The matched official 2.5.2
   release files for Windows, Linux, and macOS are vendored under
   `third_party/facepunch` (see its `README.md` for provenance and hashes).
   `Directory.Build.props` selects the Win64 or Posix wrapper from the build
   host; `tools/build-core.ps1` cross-builds both `LaneFight.Steam.dll` flavors
   and stages one folder per Unity target platform.
9. **Actionable diagnostics.** `ConnectP2P` returning handle `0` makes Facepunch
   throw `ArgumentException("Invalid Connection")`. `RelayClientEndpoint`
   catches it and exposes `SteamSdrTransport.ConnectionFailure` with the
   same-account explanation; later disconnects are mapped from
   `ConnectionInfo.EndReason` by `SteamConnectionDiagnostics`. The console client
   prints the reason and stops instead of waiting out its timeout.

## 3. Consequences

### Positive

- Steam support is isolated in one optional assembly; `Core`, `Net`, and `Host`
  remain engine- and Steam-free.
- The host/client protocol and authoritative loop are unchanged; only the
  transport and lobby discovery differ from UDP.
- Lobby metadata rules, SDR peer routing, and failure diagnostics are unit-tested
  without a Steam client (86 tests total, 45 in `LaneFight.Steam.Tests`).
- RTT is visible in both console tools, satisfying the M2 diagnostic goal.

### Negative / risks

- The vendored binaries are official release artifacts, but Linux, macOS, and
  Steam Deck builds have not been executed on real hardware yet. The Windows
  path is verified; the other platforms are prepared, not proven.
- A Steam client must be running and logged in; CI only runs the non-Steam unit
  tests.
- RTT is parsed from `Connection.DetailedStatus()`, because Facepunch exposes no
  typed ping value. Replace this if a typed API becomes available.
- The Unity lobby UI and in-client transport wiring are still pending; M2 is not
  finished until those exist and a two-account cross-network test passes.
- Upgrading Facepunch requires re-vendoring the managed wrappers plus their
  natives; the hashes in `third_party/facepunch/README.md` make that deliberate.
- Listen-server P2P remains cheat-prone and is still the accepted prototype
  tradeoff from ADR-1.

## 4. Alternatives considered

| Alternative | Why rejected |
|---|---|
| Put Steam code inside `LaneFight.Net` | Forces native Steam dependencies and Windows-only assets on every consumer and test run. |
| Steamworks.NET instead of Facepunch | Works, but the project already selected Facepunch and its relay API is a closer fit; switching adds churn without removing the native-binary constraint. |
| Direct P/Invoke to the Steamworks SDK | More control, but reimplements lobby and relay plumbing that Facepunch already provides. |
| Unity Steamworks plugin only | Would tie the transport to Unity and break the engine-agnostic host and console tools. |
| Keep LiteNetLib for M2 | Does not satisfy the Steam lobby/SDR requirement or the no-port-forwarding goal. |

## 5. Validation

- `dotnet test LaneFight.sln`: 86 tests pass.
- `dotnet run --project src/LaneFight.Server -- --steam-loopback --ticks 180`:
  host and client exchange inputs and snapshots over SDR in one process.
- A same-account cross-process attempt is rejected by Steam and now prints the
  same-account hint instead of `Invalid Connection`.
- Remaining manual gate: host and client on two Steam accounts (or two machines)
  across the internet, with RTT displayed on both sides. The checklist lives in
  [steam-manual-testing.md](../steam-manual-testing.md).
