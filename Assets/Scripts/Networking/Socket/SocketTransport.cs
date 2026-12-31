using System;
using Unity.Networking.Transport;
using Unity.Collections;
using EventType = Unity.Networking.Transport.NetworkEvent.Type;
using StatusCode = Unity.Networking.Transport.Error.StatusCode;

public class SocketTransport : INetworkTransport
{
    public SocketTransport(int port = 0, int maxConnections = 16)
    {
        m_IdToConnection = new NativeArray<NetworkConnection>(maxConnections, Allocator.Persistent);
        var settings = new NetworkSettings();
        settings.WithNetworkConfigParameters(disconnectTimeoutMS: ServerGameLoop.serverDisconnectTimeout.IntValue/*, receiveQueueCapacity: 10 * NetworkConfig.maxPackageSize, sendQueueCapacity: 10 * NetworkConfig.maxPackageSize*/);
        m_Socket = NetworkDriver.Create(settings);
        var endpoint = NetworkEndpoint.AnyIpv4.WithPort((ushort)port);
        m_Socket.Bind(endpoint);

        if (port != 0)
            m_Socket.Listen();
    }

    public int Connect(string ip, int port)
    {
        var connection = m_Socket.Connect(NetworkEndpoint.Parse(ip, (ushort)port));
        if (!connection.IsCreated)
            return -1;

        var id = AddConnection(connection);
        if (id == -1)
            m_Socket.Disconnect(connection);
        return id;
    }

    public void Disconnect(int connection)
    {
        if (connection < 0 || connection >= m_IdToConnection.Length || !m_IdToConnection[connection].IsCreated)
            return;

        m_Socket.Disconnect(m_IdToConnection[connection]);
        m_IdToConnection[connection] = default(NetworkConnection);
    }

    public void Update()
    {
        m_Socket.ScheduleUpdate().Complete();
    }

    public bool NextEvent(ref TransportEvent e)
    {
        NetworkConnection connection;

        while (true)
        {
            connection = m_Socket.Accept();
            if (connection.IsCreated)
            {
                var newId = AddConnection(connection);
                if (newId == -1)
                {
                    GameDebug.Log("Refusing incoming connection: all " + m_IdToConnection.Length + " connection slots in use");
                    m_Socket.Disconnect(connection);
                    continue;
                }
                e.type = TransportEvent.Type.Connect;
                e.connectionId = newId;
                return true;
            }

            DataStreamReader reader;
            var ev = m_Socket.PopEvent(out connection, out reader);

            if (ev == EventType.Empty)
                return false;

            int size = 0;
            if (reader.IsCreated)
            {
                GameDebug.Assert(m_Buffer.Length >= reader.Length);
                reader.ReadBytes(new Span<byte>(m_Buffer, 0, reader.Length));
                size = reader.Length;
            }

            var id = FindConnection(connection);

            switch (ev)
            {
                case EventType.Data:
                    if (id == -1)
                        continue;   // connection we already dropped locally
                    e.type = TransportEvent.Type.Data;
                    e.data = m_Buffer;
                    e.dataSize = size;
                    e.connectionId = id;
                    return true;
                case EventType.Connect:
                    // Our own outgoing connection completed; Connect() already gave it a slot.
                    // If it has none we disconnected it locally before it completed.
                    if (id == -1)
                        continue;
                    e.type = TransportEvent.Type.Connect;
                    e.connectionId = id;
                    return true;
                case EventType.Disconnect:
                    if (id == -1)
                        continue;
                    m_IdToConnection[id] = default(NetworkConnection);
                    e.type = TransportEvent.Type.Disconnect;
                    e.connectionId = id;
                    return true;
                default:
                    continue;
            }
        }
    }

    // Connection ids handed to the game are slot indices in m_IdToConnection. They used to be Transport's
    // internal ids, read via reflection, which boxed and allocated on every received packet.
    int AddConnection(NetworkConnection connection)
    {
        for (int i = 0; i < m_IdToConnection.Length; i++)
        {
            if (!m_IdToConnection[i].IsCreated)
            {
                m_IdToConnection[i] = connection;
                return i;
            }
        }
        return -1;
    }

    int FindConnection(NetworkConnection connection)
    {
        if (!connection.IsCreated)
            return -1;
        for (int i = 0; i < m_IdToConnection.Length; i++)
        {
            if (m_IdToConnection[i] == connection)
                return i;
        }
        return -1;
    }

    // A failed send is logged and dropped. The game's own protocol handles lost packets, so this is
    // the same as the packet being lost on the wire.
    public void SendData(int connectionId, byte[] data, int sendSize)
    {
        if (connectionId < 0 || connectionId >= m_IdToConnection.Length || !m_IdToConnection[connectionId].IsCreated)
        {
            GameDebug.LogWarning("SocketTransport: dropping send to unknown connection " + connectionId);
            return;
        }

        var status = m_Socket.BeginSend(m_IdToConnection[connectionId], out var sendStream, sendSize);
        if (status != 0)
        {
            GameDebug.LogWarning("SocketTransport: dropping " + sendSize + " byte send to connection " + connectionId +
                ", BeginSend failed: " + (StatusCode)status);
            return;
        }

        sendStream.WriteBytes(new Span<byte>(data, 0, sendSize));
        if (sendStream.HasFailedWrites)
        {
            m_Socket.AbortSend(sendStream);
            GameDebug.LogWarning("SocketTransport: dropping " + sendSize + " byte send to connection " + connectionId +
                ", payload does not fit (capacity " + sendStream.Capacity + ")");
            return;
        }

        status = m_Socket.EndSend(sendStream);
        if (status < 0)
            GameDebug.LogWarning("SocketTransport: dropping " + sendSize + " byte send to connection " + connectionId +
                ", EndSend failed: " + (StatusCode)status);
    }

    public string GetConnectionDescription(int connectionId)
    {
        return ""; // TODO enable this once RemoteEndPoint is implemented m_Socket.RemoteEndPoint(m_IdToConnection[connectionId]).GetIp();
    }

    public void Shutdown()
    {
        // Disconnect only marks a connection as closing, the other end is told in the next update. Without this one a
        // server keeps the player of a client that quits until server.disconnecttimeout
        m_Socket.ScheduleUpdate().Complete();
        m_Socket.Dispose();
        m_IdToConnection.Dispose();
    }

    byte[] m_Buffer = new byte[1024 * 8];
    NetworkDriver m_Socket;
    NativeArray<NetworkConnection> m_IdToConnection;
}
