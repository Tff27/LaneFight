# AGENTS.md

LaneFight is a multiplayer, lane-based 3D game (Pokémon Unite-like). The game client
will be Unity 6; gameplay lives in engine-agnostic .NET libraries. Read
`docs/adrs/adr-1-base-structure.md` before changing project structure, targets, or
netcode — it is the accepted design and records the Unity/Godot/MonoGame tradeoffs.

## Commands

- Build: `dotnet build LaneFight.sln`
- Test: `dotnet test LaneFight.sln`
- One test class: `dotnet test tests/LaneFight.Core.Tests --filter "FullyQualifiedName~MatchDeterminismTests"`
- Release tests (closer to IL2CPP behaviour): `dotnet test -c Release`
- Server smoke run: `dotnet run --project src/LaneFight.Server`
- Copy shared DLLs for Unity: `.\tools\build-core.ps1`

Warnings are errors (`TreatWarningsAsErrors`); a successful build must have 0 warnings.
No formatter, linter, or typecheck step is configured — build + test is the verification.

## Layout

- `src/LaneFight.Core` — pure simulation: `Vec2`, `Rng`, `Match` tick loop, snapshots.
- `src/LaneFight.Net` — protocol constants and `ITransport`; no engine types.
- `src/LaneFight.Host` — authoritative `MatchHost` facade used by listen and dedicated modes.
- `src/LaneFight.Server` — console entrypoint (`net11.0`).
- `tests/LaneFight.Core.Tests` — xUnit (`net11.0`); `TestWorld` builds configs and scripted inputs.
- Dependency direction is `Core <- Net <- Host <- {Server, Unity client}`.
- `src/LaneFight.Client.Unity` does not exist yet and Unity Hub is not installed; do not
  attempt Unity builds. `build-core.ps1` falls back to `artifacts/unity-plugins/LaneFight`.

## Hard constraints

- `Core`, `Net`, `Host` target `netstandard2.1` + **C# 9** for Unity/IL2CPP compatibility.
  No `UnityEngine`/`Godot` types, no file-scoped namespaces, no `init`/positional records
  (netstandard2.1 has no `IsExternalInit`), no `System.Random`.
- Determinism is a tested contract. Use `LaneFight.Core.Math.Rng`; keep iteration order
  stable; avoid wall-clock time and allocations inside `Match.Step`.
- Inputs are untrusted. `Match.Step` clamps movement, ignores unknown player ids, and maps
  NaN/Inf to zero. Preserve these checks when adding input.
- `global.json` pins SDK 11.0.100; server/tests target `net11.0` because no .NET 8 runtime
  is installed. Do not retarget the shared libraries away from `netstandard2.1`.
- `LangVersion 9.0` is set in each shared csproj because a `TargetFramework` condition in
  `Directory.Build.props` is evaluated before the project sets `TargetFramework`.
- `Directory.Build.props` disables implicit usings; add explicit `using` directives.

## Netcode and snapshots

- Fixed 30 Hz tick (`Match.TickRate`); `Match.FixedDeltaTime` is the only time step.
- Snapshot codec is hand-rolled little-endian (`SnapshotWriter`/`SnapshotReader`), magic
  `0x4E53464C`, version 1. MessagePack is planned for messages but not implemented.
- Adding a snapshot field means updating writer, reader, `MaxSizeFor`, and the round-trip
  tests together. Bump `Version` for incompatible layout changes.
- Dead heroes are skipped entirely (no movement, no attacks); respawn is not implemented.

## Testing

- Determinism tests run 600 ticks and compare exact hashes/floats. Do not relax them to
  approximate equality; a mismatch is a real replay bug.
- `TestWorld.CloseRangeConfig()` spawns teams 4 units apart so basic attacks land; reuse it
  for combat tests instead of adding position setters to `Hero`.
- `LaneFight.Core.Tests` must stay engine-free; simulation tests run without Unity.
- Snapshot tests expect `InvalidDataException` for bad magic and truncation.

## Repo and ops

- Public GitHub repo: `https://github.com/Tff27/LaneFight`, branch `main`.
- CI is `.github/workflows/core.yml` (push to `main` and every PR): restore, Release
  build, Release test, TRX artifact. On pushes to `main`, a `tag` job runs after tests and
  creates the next `v0.0.x` tag. `1.0.0` is only allowed after an explicit beta exit.
- `bin/`, `obj/`, and `artifacts/` are ignored. Unity's generated `.csproj`/`.sln` are
  ignored only under `src/LaneFight.Client.Unity`; the root `LaneFight.sln` is tracked.
- git-lfs is not installed; LFS rules in `.gitattributes` are commented out.
