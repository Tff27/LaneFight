using System;
using System.Threading;
using System.Threading.Tasks;
using LaneFight.Net;
using Steamworks;
using Steamworks.Data;

namespace LaneFight.Steam
{
    /// <summary>
    /// Owns the Steam client lifetime for a console host or client. Callbacks are
    /// pumped manually (<c>SteamClient.Init(480, false)</c>) so the simulation loop
    /// stays single-threaded and deterministic from the game's point of view.
    /// </summary>
    public sealed class SteamSession : IDisposable
    {
        private static readonly TimeSpan LobbyTimeout = TimeSpan.FromSeconds(15);

        private bool _initialized;

        private SteamSession()
        {
        }

        public static SteamSession Initialize(uint appId = SteamApp.DevelopmentAppId)
        {
            if (SteamClient.IsValid)
            {
                throw new InvalidOperationException("Steam is already initialized in this process.");
            }

            try
            {
                SteamClient.Init(appId, false);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    "Steam initialization failed. Start Steam, log in, and make sure App ID "
                    + appId + " is available.",
                    ex);
            }

            if (!SteamClient.IsLoggedOn)
            {
                SteamClient.Shutdown();
                throw new InvalidOperationException("Steam initialized but no user is logged on.");
            }

            SteamSession session = new SteamSession();
            session._initialized = true;
            return session;
        }

        public ulong LocalSteamId => SteamClient.SteamId.Value;

        public string LocalName => SteamClient.Name;

        public bool IsLoggedOn => SteamClient.IsLoggedOn;

        public void Pump() => SteamClient.RunCallbacks();

        public SteamLobby CreateLobby(
            int maxMembers = SteamApp.DefaultMaxMembers,
            string name = "LaneFight")
        {
            ThrowIfDisposed();

            if (maxMembers <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxMembers));
            }

            Task<Lobby?> task = SteamMatchmaking.CreateLobbyAsync(maxMembers);
            Lobby? created = PumpUntil(task, LobbyTimeout);
            if (created == null)
            {
                throw new InvalidOperationException("Steam did not create a lobby.");
            }

            SteamLobby lobby = new SteamLobby(created.Value);
            lobby.SetProtocolVersion(Protocol.Version);
            lobby.SetHostId(LocalSteamId);
            lobby.SetName(name);
            lobby.SetJoinable(true);
            return lobby;
        }

        public SteamLobby JoinLobby(ulong lobbyId)
        {
            ThrowIfDisposed();

            if (lobbyId == 0)
            {
                throw new ArgumentOutOfRangeException(nameof(lobbyId));
            }

            Task<Lobby?> task = SteamMatchmaking.JoinLobbyAsync((SteamId)lobbyId);
            Lobby? joined = PumpUntil(task, LobbyTimeout);
            if (joined == null)
            {
                throw new InvalidOperationException("Steam could not join lobby " + lobbyId + ".");
            }

            return new SteamLobby(joined.Value);
        }

        public void Dispose()
        {
            if (!_initialized)
            {
                return;
            }

            _initialized = false;
            SteamClient.Shutdown();
        }

        private T PumpUntil<T>(Task<T> task, TimeSpan timeout)
        {
            DateTime deadline = DateTime.UtcNow + timeout;
            while (!task.IsCompleted)
            {
                if (DateTime.UtcNow >= deadline)
                {
                    throw new TimeoutException(
                        "Steam did not respond within "
                        + timeout.TotalSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture)
                        + " seconds.");
                }

                SteamClient.RunCallbacks();
                Thread.Sleep(15);
            }

            return task.GetAwaiter().GetResult();
        }

        private void ThrowIfDisposed()
        {
            if (!_initialized)
            {
                throw new ObjectDisposedException(nameof(SteamSession));
            }
        }
    }
}
