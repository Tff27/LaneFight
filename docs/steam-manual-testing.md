# Steam manual testing

The Steam path is covered by unit tests for lobby metadata, peer routing, ping
parsing, and diagnostics, but the real handshake needs a running Steam client.
This page is the checklist for the parts that cannot run in CI.

## Prerequisites

- Steam is running and signed in on every machine.
- The build uses App ID **480 (Spacewar)**; `steam_appid.txt` is copied next to
  the executables by `tools/build-core.ps1` and the project files.
- The same LaneFight commit and protocol version are used on both sides.
- No port forwarding is needed; SDR uses Valve's relays.

## The single-account limitation

Steam rejects a P2P connection between two processes signed in as the **same
account** (`ConnectP2P` returns handle `0`). That is expected, not a LaneFight
bug. The client now reports:

```text
Steam SDR connection failed: Steam refused the P2P connection to host <id>.
Steam rejects P2P connections between two processes signed in as the same
account. Use two Steam accounts (or two machines), or run the in-process
--steam-loopback smoke mode.
```

Use one of these instead:

1. **In-process smoke** (one account, one machine): `--steam-loopback`.
2. **Two accounts on one machine**: sign Steam into account A, host, then switch
   the Steam client to account B and join. Only one Steam client can be signed in
   at a time, so this is awkward; two machines is easier.
3. **Two machines**: the normal cross-network test.

## 1. In-process smoke test

```powershell
dotnet run --project src/LaneFight.Server -- --steam-loopback --ticks 180
```

Expected:

```text
Steam user <name> (<steamId>).
LaneFight Steam loopback OK - player 0, tick 180, snapshots 180, host hash 0x...
```

This proves initialization, lobby-free SDR socket creation, the client
connection, input delivery, and snapshot delivery in one process. It does **not**
prove cross-account P2P.

## 2. Two-account / two-machine test

On **machine A**:

```powershell
dotnet run --project src/LaneFight.Server -- --steam-host --lobby-name "Manual test"
```

Copy the printed lobby id. On **machine B**, signed into a different Steam
account:

```powershell
dotnet run --project src/LaneFight.Client.Console -- --steam-join <lobbyId> --seconds 60
```

If machine B has no .NET SDK, publish both sides on the development machine:

```powershell
.\tools\publish-steam.ps1                    # Windows x64
.\tools\publish-steam.ps1 -Runtime linux-x64 # also osx-x64, osx-arm64
```

Copy `artifacts/publish/<runtime>/server` to machine A and
`artifacts/publish/<runtime>/client` to machine B, then run
`LaneFight.Server.exe --steam-host` and
`LaneFight.Client.Console.exe --steam-join <lobbyId> --seconds 60` inside those
folders. Each folder is self-contained: the .NET runtime, the matching Facepunch
wrapper, the matching `steam_api` native, and `steam_appid.txt` are all included.
Copy the whole folder, not just the executable. On Linux or macOS, run
`chmod +x` on both binaries if the folder was copied from Windows.

Checklist:

- [ ] Host prints `Steam lobby <id> created` and `LaneFight Steam host ready`.
- [ ] Client prints `Steam user <name> (<steamId>)` with a different SteamID.
- [ ] Client receives a `Welcome` (no `Waiting for a Welcome` after 2 seconds).
- [ ] Client prints `tick N hero ... pos (...) hp ...` once per second.
- [ ] Both sides print a plausible `rtt Nms` (SDR relay latency, not zero).
- [ ] Host prints `players 1` (and more with additional clients).
- [ ] Client hero moves in a circle and its health changes as the host simulates.
- [ ] Stopping the client returns the host to `players 0` without crashing.
- [ ] No `Steam SDR connection failed` line appears.

Run the same test across two networks (for example home + mobile hotspot) to
exercise relay selection. A LAN-only test can succeed through a direct path and
hide relay problems.

### Unity client

The Unity client is an alternative host or client once the plugin staging is done
(see [unity-integration.md](unity-integration.md)):

- **Host in Unity**: open `src/LaneFight.Client.Unity`, press Play and choose
  **Host a lobby**. The lobby id is shown in the HUD and can be copied. You play
  hero 0 (drawn 25% larger) and move with WASD, so a solo host is playable.
- **Join from Unity**: enter the lobby id and choose **Join lobby**. The arena
  view draws one capsule per hero from the newest snapshot.
- The player build (`LaneFight → Build Windows 64`) copies `steam_appid.txt`
  beside `LaneFight.exe` for development runs. Remove it from a release upload.

Because the same account cannot connect to itself, pair the Unity client with the
console tool or a second machine/account:

```powershell
dotnet run --project src/LaneFight.Server -- --steam-host
dotnet run --project src/LaneFight.Client.Console -- --steam-join <lobbyId> --seconds 60
```

Expected in the Unity host HUD: connected players includes you (2 once the guest
joins), the tick advances at 30 Hz, your own capsule moves when you press WASD,
and the guest capsule moves as the console client circles. Every hero has a
health bar; pressing Space near a guest makes its bar drop and its capsule flash
white. The console host is a dedicated server, so with `--steam-host` its own
hero correctly stays idle.

## 3. Diagnostics reference

| Message | Meaning | Action |
|---|---|---|
| `Steam initialization failed` | Steam is not running, not signed in, or App ID 480 is unavailable | Start Steam, sign in, retry |
| `Steam refused the P2P connection ... same account` | Both processes use one Steam account | Use two accounts or two machines |
| `Steam P2P rendezvous failed ... same account` | Relay rendezvous failed; often the same-account case | Check accounts, retry |
| `Steam has no relay session for this client` | Relay session not ready yet | Retry after a few seconds |
| `The remote peer did not respond (timeout)` | Host offline, wrong lobby, or blocked network | Check the host and firewall |
| `Lobby protocol N does not match client protocol M` | Mixed builds | Run the same commit on both sides |

## 4. Platform notes

- **Windows**: the default build uses `Facepunch.Steamworks.Win64.dll` and
  `steam_api64.dll`.
- **Linux / Steam Deck**: the Posix wrapper (`libsteam_api.so`) is vendored.
  Build on Linux (or cross-build with `-p:LaneFightSteamPlatform=Posix`) and make
  sure the native library sits beside the executable. The Steam Deck needs Steam
  running in Game Mode or Desktop Mode with the same App ID.
- **macOS**: the Posix wrapper and `libsteam_api.dylib` are vendored. Gatekeeper
  may quarantine downloaded binaries; build locally when possible.

These platforms are prepared but have not been executed on real Linux, macOS, or
Steam Deck hardware yet. Record the result here when that changes.

## 5. Result log

| Date | Build | Machines / accounts | Network | Result | Notes |
|---|---|---|---|---|---|
| 2026-12-05 | `v0.0.2` + M2 caveats | 1 machine, 1 account | local | Loopback OK (180 snapshots) | Same-account cross-process correctly rejected with a clear message |
