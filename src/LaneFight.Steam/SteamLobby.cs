using System;
using Steamworks.Data;

namespace LaneFight.Steam
{
    /// <summary>
    /// Thin, testable-facing wrapper over a Steam lobby. Metadata keys are owned
    /// by LaneFight so a client can verify the protocol and find the host without
    /// trusting a separate out-of-band channel.
    /// </summary>
    public sealed class SteamLobby : IDisposable
    {
        private readonly Lobby _lobby;
        private bool _left;

        internal SteamLobby(Lobby lobby)
        {
            _lobby = lobby;
        }

        public ulong Id => _lobby.Id.Value;

        public ulong OwnerId => _lobby.Owner.Id.Value;

        public int MaxMembers => _lobby.MaxMembers;

        public int MemberCount => _lobby.MemberCount;

        public string? Name => _lobby.GetData(SteamApp.NameKey);

        public int ProtocolVersion
        {
            get
            {
                return LobbyMetadata.TryParseProtocol(_lobby.GetData(SteamApp.ProtocolKey), out int version)
                    ? version
                    : -1;
            }
        }

        public bool TryGetHostId(out ulong hostId)
        {
            return LobbyMetadata.TryParseSteamId(_lobby.GetData(SteamApp.HostKey), out hostId);
        }

        public void SetName(string name)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            _lobby.SetData(SteamApp.NameKey, name);
        }

        public void SetProtocolVersion(int protocolVersion)
        {
            _lobby.SetData(SteamApp.ProtocolKey, LobbyMetadata.FormatProtocol(protocolVersion));
        }

        public void SetHostId(ulong hostId)
        {
            _lobby.SetData(SteamApp.HostKey, LobbyMetadata.FormatSteamId(hostId));
        }

        public void SetJoinable(bool joinable)
        {
            _lobby.SetJoinable(joinable);
        }

        public void Leave()
        {
            if (_left)
            {
                return;
            }

            _left = true;
            _lobby.Leave();
        }

        public void Dispose() => Leave();
    }
}
