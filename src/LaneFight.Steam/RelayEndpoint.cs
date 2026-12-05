using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using LaneFight.Net.Transport;
using Steamworks;
using Steamworks.Data;

namespace LaneFight.Steam
{
    /// <summary>
    /// Minimal seam over a Steam SDR endpoint. The real implementation lives in
    /// this file; tests substitute a fake to exercise peer mapping and message
    /// routing without a Steam client.
    /// </summary>
    internal interface IRelayEndpoint : IDisposable
    {
        event Action<ulong>? PeerConnected;

        event Action<ulong>? PeerDisconnected;

        event Action<ulong, byte[]>? MessageReceived;

        /// <summary>
        /// True when the endpoint can send: a listening host, or a client whose
        /// relay connection completed.
        /// </summary>
        bool IsConnected { get; }

        /// <summary>
        /// Actionable text for a failed connection, or null while healthy.
        /// </summary>
        string? FailureReason { get; }

        void Poll();

        bool Send(ulong peer, byte[] payload, int offset, int length, DeliveryMode mode);

        bool TryGetPing(ulong peer, out int milliseconds);
    }

    internal sealed class RelayHostEndpoint : IRelayEndpoint, ISocketManager
    {
        private const int MaxMessagesPerPoll = 256;

        private readonly SocketManager _socket;
        private readonly Dictionary<uint, Connection> _connections = new Dictionary<uint, Connection>();
        private bool _disposed;

        public RelayHostEndpoint(int virtualPort)
        {
            _socket = SteamNetworkingSockets.CreateRelaySocket<SocketManager>(virtualPort);
            _socket.Interface = this;
        }

        public event Action<ulong>? PeerConnected;

        public event Action<ulong>? PeerDisconnected;

        public event Action<ulong, byte[]>? MessageReceived;

        public bool IsConnected => !_disposed;

        public string? FailureReason => null;

        public void Poll()
        {
            ThrowIfDisposed();
            _socket.Receive(MaxMessagesPerPoll);
        }

        public bool Send(ulong peer, byte[] payload, int offset, int length, DeliveryMode mode)
        {
            ThrowIfDisposed();

            if (!_connections.TryGetValue((uint)peer, out Connection connection))
            {
                return false;
            }

            return connection.SendMessage(payload, offset, length, ToSendType(mode)) == Result.OK;
        }

        public bool TryGetPing(ulong peer, out int milliseconds)
        {
            milliseconds = 0;
            return !_disposed
                && _connections.TryGetValue((uint)peer, out Connection connection)
                && SteamStatus.TryParsePing(connection.DetailedStatus(), out milliseconds);
        }

        public void OnConnecting(Connection connection, ConnectionInfo info)
        {
            // SDR connections must be accepted explicitly before they complete.
            connection.Accept();
        }

        public void OnConnected(Connection connection, ConnectionInfo info)
        {
            // The identity here is an IP placeholder on SDR; connection ids are the
            // stable handle. The remote SteamID is only exposed on messages.
            _connections[connection.Id] = connection;
            PeerConnected?.Invoke(connection.Id);
        }

        public void OnDisconnected(Connection connection, ConnectionInfo info)
        {
            if (!_connections.Remove(connection.Id))
            {
                return;
            }

            PeerDisconnected?.Invoke(connection.Id);
        }

        public void OnMessage(
            Connection connection,
            NetIdentity identity,
            IntPtr data,
            int size,
            long messageNum,
            long recvTime,
            int channel)
        {
            if (!_connections.ContainsKey(connection.Id))
            {
                return;
            }

            MessageReceived?.Invoke(connection.Id, CopyMessage(data, size));
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _socket.Close();
        }

        private static byte[] CopyMessage(IntPtr data, int size)
        {
            if (size <= 0)
            {
                return Array.Empty<byte>();
            }

            byte[] payload = new byte[size];
            Marshal.Copy(data, payload, 0, size);
            return payload;
        }

        private static SendType ToSendType(DeliveryMode mode)
        {
            return mode == DeliveryMode.Reliable ? SendType.Reliable : SendType.Unreliable;
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(RelayHostEndpoint));
            }
        }
    }

    internal sealed class RelayClientEndpoint : IRelayEndpoint, IConnectionManager
    {
        private const int MaxMessagesPerPoll = 256;

        private readonly ulong _hostSteamId;
        private readonly ConnectionManager? _connection;
        private bool _connected;
        private bool _disposed;
        private string? _failureReason;

        public RelayClientEndpoint(ulong hostSteamId, int virtualPort)
        {
            _hostSteamId = hostSteamId;

            try
            {
                _connection = SteamNetworkingSockets.ConnectRelay<ConnectionManager>(
                    (SteamId)hostSteamId,
                    virtualPort);
                _connection.Interface = this;
            }
            catch (ArgumentException)
            {
                // ConnectRelay throws ArgumentException("Invalid Connection") when
                // Steam's ConnectP2P returns handle 0. A same-account attempt is the
                // usual development cause, so report that instead of the bare text.
                _connection = null;
                _failureReason =
                    "Steam refused the P2P connection to host " + hostSteamId + ". "
                    + SteamConnectionDiagnostics.SameAccountHint;
            }
        }

        public event Action<ulong>? PeerConnected;

        public event Action<ulong>? PeerDisconnected;

        public event Action<ulong, byte[]>? MessageReceived;

        public bool IsConnected => !_disposed && _connected;

        public string? FailureReason => _failureReason;

        public void Poll()
        {
            ThrowIfDisposed();
            _connection?.Receive(MaxMessagesPerPoll);
        }

        public bool Send(ulong peer, byte[] payload, int offset, int length, DeliveryMode mode)
        {
            ThrowIfDisposed();

            if (_connection == null || !_connected || peer != _hostSteamId)
            {
                return false;
            }

            return _connection.Connection.SendMessage(payload, offset, length, ToSendType(mode)) == Result.OK;
        }

        public bool TryGetPing(ulong peer, out int milliseconds)
        {
            milliseconds = 0;
            return _connection != null
                && !_disposed
                && _connected
                && peer == _hostSteamId
                && SteamStatus.TryParsePing(_connection.Connection.DetailedStatus(), out milliseconds);
        }

        public void OnConnecting(ConnectionInfo info)
        {
        }

        public void OnConnected(ConnectionInfo info)
        {
            _connected = true;
            _failureReason = null;
            PeerConnected?.Invoke(_hostSteamId);
        }

        public void OnDisconnected(ConnectionInfo info)
        {
            if (!_connected)
            {
                // Never reached the host; keep the most useful reason.
                _failureReason ??= SteamConnectionDiagnostics.Describe(info.EndReason);
                return;
            }

            _connected = false;
            _failureReason = SteamConnectionDiagnostics.Describe(info.EndReason);
            PeerDisconnected?.Invoke(_hostSteamId);
        }

        public void OnMessage(IntPtr data, int size, long messageNum, long recvTime, int channel)
        {
            if (!_connected)
            {
                return;
            }

            MessageReceived?.Invoke(_hostSteamId, CopyMessage(data, size));
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _connection?.Close();
        }

        private static byte[] CopyMessage(IntPtr data, int size)
        {
            if (size <= 0)
            {
                return Array.Empty<byte>();
            }

            byte[] payload = new byte[size];
            Marshal.Copy(data, payload, 0, size);
            return payload;
        }

        private static SendType ToSendType(DeliveryMode mode)
        {
            return mode == DeliveryMode.Reliable ? SendType.Reliable : SendType.Unreliable;
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(RelayClientEndpoint));
            }
        }
    }
}
