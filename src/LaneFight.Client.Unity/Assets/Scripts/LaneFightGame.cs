using System;
using System.Collections.Generic;
using LaneFight.Core.Math;
using LaneFight.Core.Simulation;
using LaneFight.Core.Snapshots;
using LaneFight.Host.Network;
using LaneFight.Net;
using LaneFight.Steam;
using UnityEngine;

namespace LaneFight.UnityClient
{
    /// <summary>
    /// Owns the Steam session, the lobby and the authoritative/remote match loop
    /// for the Unity client. Everything runs on the Unity main thread: Steam
    /// callbacks are pumped by the transport and the simulation stays
    /// deterministic at <see cref="Match.TickRate"/>.
    /// </summary>
    public sealed class LaneFightGame : MonoBehaviour
    {
        private const double FixedStep = 1.0 / Match.TickRate;
        private const int MaxCatchUpTicks = 4;

        /// <summary>Seconds a hero flashes white after taking damage.</summary>
        public const float DamageFlashDuration = 0.2f;

        private readonly MatchConfig _config = new MatchConfig();
        private readonly SnapshotTimeline _timeline = new SnapshotTimeline();
        private readonly DamageTracker _damage = new DamageTracker();
        private readonly Dictionary<int, float> _flashTimers = new Dictionary<int, float>();
        private readonly List<int> _flashKeys = new List<int>();

        private SteamSession _steam;
        private SteamLobby _lobby;
        private SteamSdrTransport _transport;
        private NetworkMatchHost _host;
        private NetworkMatchClient _client;
        private LocalHeroPredictor _predictor;

        private double _accumulator;
        private bool _wasConnected;

        public static LaneFightGame Instance { get; private set; }

        public LaneFightMode Mode { get; private set; }

        public string Status { get; private set; } = "Starting Steam...";

        public ulong LobbyId { get; private set; }

        public bool SteamReady => _steam != null;

        public string LocalName => _steam != null ? _steam.LocalName : "not signed in";

        public ulong LocalSteamId => _steam != null ? _steam.LocalSteamId : 0UL;

        public MatchSnapshot LatestSnapshot { get; private set; }

        /// <summary>
        /// The hero this process plays. A hosting client owns a reserved slot and
        /// drives it with local input; a joined client receives its id in Welcome.
        /// </summary>
        public int LocalPlayerId
        {
            get
            {
                if (_host != null)
                {
                    return _host.LocalPlayerId;
                }

                return _client != null ? _client.PlayerId : -1;
            }
        }

        public int Tick => LatestSnapshot != null ? LatestSnapshot.Tick : -1;

        public int SnapshotsReceived => _client != null ? _client.SnapshotsReceived : 0;

        public int ConnectedPlayers => _host != null ? _host.ConnectedPlayers : 0;

        public MatchConfig Config => _config;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            // Match the default simulation so a host and client agree on the cost
            // of inputs the host clamps. Gameplay tuning is still a Core concern.
            _config.Teams = 2;
            _config.HeroesPerTeam = 2;

            TryInitializeSteam();
        }

        private void Update()
        {
            if (Mode == LaneFightMode.Hosting)
            {
                TickHost();
            }
            else if (Mode == LaneFightMode.Connecting || Mode == LaneFightMode.Playing)
            {
                TickClient();
                AdvanceTimeline();
            }

            UpdateDamageFeedback();
        }

        private void OnDestroy()
        {
            Leave();
            if (_steam != null)
            {
                _steam.Dispose();
                _steam = null;
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }

        public bool TryInitializeSteam()
        {
            if (_steam != null)
            {
                return true;
            }

            try
            {
                _steam = SteamSession.Initialize();
                Status = "Steam user " + _steam.LocalName;
                return true;
            }
            catch (Exception ex)
            {
                _steam = null;
                Status = ex.Message;
                Debug.LogWarning("LaneFight: " + ex);
                return false;
            }
        }

        public bool Host()
        {
            if (!TryInitializeSteam())
            {
                Status = "Steam is not available. Start Steam and press Retry Steam.";
                return false;
            }

            Leave();

            try
            {
                _lobby = _steam.CreateLobby(_config.ExpectedHeroCount, "LaneFight");
                LobbyId = _lobby.Id;

                _transport = SteamSdrTransport.CreateHost(_steam);
                // Listen server: the host plays hero 0 and remote peers fill the rest.
                _host = new NetworkMatchHost(_transport, _config, CreateSeed(), 0);

                Mode = LaneFightMode.Hosting;
                Status = "Hosting lobby " + LobbyId + " as " + _steam.LocalName
                    + " (player " + _host.LocalPlayerId + ")";
                return true;
            }
            catch (Exception ex)
            {
                Leave();
                Status = ex.Message;
                Debug.LogWarning("LaneFight host failed: " + ex);
                return false;
            }
        }

        public bool Join(string lobbyIdText)
        {
            if (!ulong.TryParse(lobbyIdText, out ulong lobbyId) || lobbyId == 0UL)
            {
                Status = "Enter a numeric lobby id.";
                return false;
            }

            return Join(lobbyId);
        }

        public bool Join(ulong lobbyId)
        {
            if (!TryInitializeSteam())
            {
                Status = "Steam is not available. Start Steam and press Retry Steam.";
                return false;
            }

            Leave();

            try
            {
                _lobby = _steam.JoinLobby(lobbyId);
                if (_lobby.ProtocolVersion != Protocol.Version)
                {
                    Status = "Lobby protocol " + _lobby.ProtocolVersion
                        + " does not match this client (" + Protocol.Version + ").";
                    Leave();
                    return false;
                }

                if (!_lobby.TryGetHostId(out ulong hostId))
                {
                    hostId = _lobby.OwnerId;
                }

                _transport = SteamSdrTransport.CreateClient(_steam, hostId);
                _client = new NetworkMatchClient(_transport);

                LobbyId = lobbyId;
                Mode = LaneFightMode.Connecting;
                Status = "Joining lobby " + lobbyId + " (host " + hostId + ")...";
                return true;
            }
            catch (Exception ex)
            {
                Leave();
                Status = ex.Message;
                Debug.LogWarning("LaneFight join failed: " + ex);
                return false;
            }
        }

        public void Leave()
        {
            if (_host != null)
            {
                _host.Dispose();
                _host = null;
            }

            if (_client != null)
            {
                _client.Dispose();
                _client = null;
            }

            if (_transport != null)
            {
                _transport.Dispose();
                _transport = null;
            }

            if (_lobby != null)
            {
                _lobby.Dispose();
                _lobby = null;
            }

            LobbyId = 0UL;
            Mode = LaneFightMode.Offline;
            LatestSnapshot = null;
            _accumulator = 0d;
            _wasConnected = false;
            _timeline.Clear();
            _predictor = null;
            _damage.Reset();
            _flashTimers.Clear();
        }

        private static uint CreateSeed()
        {
            // Host-only seed: clients receive it in Welcome, so determinism across
            // runs is not required for the network path.
            return (uint)Environment.TickCount;
        }

        private void TickHost()
        {
            _accumulator += Time.unscaledDeltaTime;

            int ticks = 0;
            while (_accumulator >= FixedStep && ticks < MaxCatchUpTicks)
            {
                try
                {
                    // Sample once per simulated tick, not per rendered frame, so the
                    // host hero consumes the same fixed step as remote peers.
                    _host.SubmitLocalInput(ReadMove(), ReadButtons());
                    _host.Tick();
                }
                catch (Exception ex)
                {
                    Status = "Host loop failed: " + ex.Message;
                    Debug.LogWarning("LaneFight host loop failed: " + ex);
                    Leave();
                    return;
                }

                LatestSnapshot = _host.Match.CreateSnapshot();
                _damage.Observe(LatestSnapshot);
                _accumulator -= FixedStep;
                ticks++;
            }

            if (ticks == MaxCatchUpTicks)
            {
                // Drop the backlog instead of letting one stall run at full speed.
                _accumulator = 0d;
            }
        }

        private void TickClient()
        {
            _client.Poll();

            string failure = _transport.ConnectionFailure;
            if (failure != null && !_client.IsAssigned)
            {
                Status = failure;
                Leave();
                return;
            }

            if (_wasConnected && !_client.IsConnected)
            {
                Status = failure != null ? failure : "Disconnected from the host.";
                Leave();
                return;
            }

            _wasConnected = _client.IsConnected;

            MatchSnapshot snapshot = _client.LatestSnapshot;
            if (snapshot != null && snapshot.Tick > _timeline.NewestTick)
            {
                _timeline.Add(snapshot);
                _predictor?.Reconcile(snapshot);
                _damage.Observe(snapshot);
            }

            if (_client.IsAssigned && _predictor == null)
            {
                _predictor = new LocalHeroPredictor(_config, _client.PlayerId);
                if (snapshot != null)
                {
                    _predictor.Reconcile(snapshot);
                }
            }

            _accumulator += Time.unscaledDeltaTime;

            int steps = 0;
            while (_accumulator >= FixedStep && steps < MaxCatchUpTicks)
            {
                if (_client.IsAssigned)
                {
                    Vec2 move = ReadMove();
                    InputButtons buttons = ReadButtons();

                    // Remember the tick this input is for so the predictor can replay
                    // it until a snapshot acknowledges it.
                    int tick = _client.SendInput(move, buttons);
                    if (_predictor != null && tick >= 0)
                    {
                        _predictor.RecordInput(tick, move);
                    }
                }

                _accumulator -= FixedStep;
                steps++;
            }

            if (steps == MaxCatchUpTicks)
            {
                _accumulator = 0d;
            }

            if (_client.LatestSnapshot != null)
            {
                LatestSnapshot = _client.LatestSnapshot;
            }

            if (_client.IsAssigned && Mode != LaneFightMode.Playing)
            {
                Mode = LaneFightMode.Playing;
                Status = "Playing as player " + _client.PlayerId;
            }
        }

        /// <summary>
        /// Moves the interpolation cursor at render rate and samples the frame the
        /// arena view reads. Snapshots arrive at 30 Hz while the game renders
        /// faster, so the cursor sits a couple of ticks behind the newest snapshot
        /// and lerps between buffers instead of snapping.
        /// </summary>
        private void AdvanceTimeline()
        {
            if (_timeline.Count == 0)
            {
                return;
            }

            _timeline.Advance(Time.unscaledDeltaTime);
            _timeline.Sample();
        }

        /// <summary>
        /// Seconds left on a hero's hit flash, or 0 when it was not hit recently.
        /// The arena view uses it to tint and punch the hero.
        /// </summary>
        public float GetFlashRemaining(int heroId) =>
            _flashTimers.TryGetValue(heroId, out float remaining) ? remaining : 0f;

        /// <summary>
        /// Ages every active flash and restarts one for each queued damage event.
        /// Events come from snapshot health drops, so no extra wire message is sent.
        /// </summary>
        private void UpdateDamageFeedback()
        {
            if (_flashTimers.Count > 0)
            {
                _flashKeys.Clear();
                foreach (KeyValuePair<int, float> entry in _flashTimers)
                {
                    _flashKeys.Add(entry.Key);
                }

                for (int i = 0; i < _flashKeys.Count; i++)
                {
                    int heroId = _flashKeys[i];
                    float remaining = _flashTimers[heroId] - Time.unscaledDeltaTime;
                    if (remaining <= 0f)
                    {
                        _flashTimers.Remove(heroId);
                    }
                    else
                    {
                        _flashTimers[heroId] = remaining;
                    }
                }
            }

            while (_damage.TryDequeue(out DamageEvent damage))
            {
                _flashTimers[damage.HeroId] = DamageFlashDuration;
            }
        }

        /// <summary>Heroes the arena view can draw this frame.</summary>
        public int RenderHeroCount
        {
            get
            {
                if (_host != null)
                {
                    MatchSnapshot snapshot = LatestSnapshot;
                    return snapshot != null ? snapshot.Heroes.Length : 0;
                }

                return _timeline.HeroCount;
            }
        }

        /// <summary>
        /// Fills one hero for the view. Remote heroes are interpolated snapshots;
        /// the local hero is drawn from prediction so input feels immediate.
        /// </summary>
        public bool TryGetRenderHero(int index, out HeroView hero)
        {
            hero = default;

            if (index < 0)
            {
                return false;
            }

            if (_host != null)
            {
                MatchSnapshot snapshot = LatestSnapshot;
                if (snapshot == null || index >= snapshot.Heroes.Length)
                {
                    return false;
                }

                HeroSnapshot source = snapshot.Heroes[index];
                hero = new HeroView(source.Id, source.Team, source.Position, source.Health);
                return true;
            }

            if (index >= _timeline.HeroCount)
            {
                return false;
            }

            InterpolatedHero interpolated = _timeline.GetHero(index);
            Vec2 position = interpolated.Position;

            if (_predictor != null
                && interpolated.Id == _predictor.PlayerId
                && _predictor.TryGetPrediction(out LocalHeroPrediction prediction))
            {
                position = prediction.Position;
            }

            hero = new HeroView(interpolated.Id, interpolated.Team, position, interpolated.Health);
            return true;
        }

        private static Vec2 ReadMove()
        {
            float x = 0f;
            float y = 0f;

            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow))
            {
                x -= 1f;
            }

            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow))
            {
                x += 1f;
            }

            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow))
            {
                y -= 1f;
            }

            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow))
            {
                y += 1f;
            }

            if (x == 0f && y == 0f)
            {
                return Vec2.Zero;
            }

            // The host clamps to length 1, but normalising here keeps diagonal
            // movement from feeling faster than a straight line.
            const float diagonal = 0.70710678f;
            if (x != 0f && y != 0f)
            {
                x *= diagonal;
                y *= diagonal;
            }

            return new Vec2(x, y);
        }

        private static InputButtons ReadButtons()
        {
            InputButtons buttons = InputButtons.None;

            if (Input.GetKey(KeyCode.Space))
            {
                buttons |= InputButtons.BasicAttack;
            }

            if (Input.GetKey(KeyCode.Q))
            {
                buttons |= InputButtons.Ability1;
            }

            if (Input.GetKey(KeyCode.E))
            {
                buttons |= InputButtons.Ability2;
            }

            return buttons;
        }
    }
}
