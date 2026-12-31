using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;

using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace TransportTests
{
    // Tests for the game's SocketTransport wrapper (not the raw NetworkDriver, see SocketTests).
    // The game keys every connection by the int id SocketTransport hands out, so the ids must stay
    // consistent across the Connect, Data and Disconnect events of one connection, on both ends.
    public class SocketTransportTests
    {
        struct Event
        {
            public TransportEvent.Type type;
            public int id;
            public override string ToString() { return type + ":" + id; }
        }

        class Endpoint
        {
            public SocketTransport transport;
            public List<Event> events = new List<Event>();
            public bool echoData;   // reply to each Data event, like a server would
            public bool HasEvent(TransportEvent.Type type, int id) { return events.Exists(ev => ev.type == type && ev.id == id); }
            public int Count(TransportEvent.Type type) { return events.FindAll(ev => ev.type == type).Count; }
            public List<int> Ids(TransportEvent.Type type) { return events.FindAll(ev => ev.type == type).ConvertAll(ev => ev.id); }
            public override string ToString() { return string.Join(", ", events); }
        }

        const int k_MaxIterations = 400;
        static readonly byte[] k_Payload = { 1, 2, 3, 4, 5, 6, 7 };

        List<Endpoint> m_Endpoints = new List<Endpoint>();

        [SetUp]
        public void SetUp()
        {
            // SocketTransport's constructor reads server.disconnecttimeout
            ConfigVar.Init();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var endpoint in m_Endpoints)
                endpoint.transport.Shutdown();
            m_Endpoints.Clear();
        }

        Endpoint Create(int port = 0, int maxConnections = 16, bool echoData = false)
        {
            var endpoint = new Endpoint { transport = new SocketTransport(port, maxConnections), echoData = echoData };
            m_Endpoints.Add(endpoint);
            return endpoint;
        }

        // Updates every endpoint and records its events until the condition holds.
        void PumpUntil(Func<bool> condition, string what)
        {
            var e = new TransportEvent();
            for (int i = 0; i < k_MaxIterations; i++)
            {
                foreach (var endpoint in m_Endpoints)
                {
                    endpoint.transport.Update();
                    while (endpoint.transport.NextEvent(ref e))
                    {
                        endpoint.events.Add(new Event { type = e.type, id = e.connectionId });
                        if (e.type == TransportEvent.Type.Data && endpoint.echoData)
                            endpoint.transport.SendData(e.connectionId, k_Payload, k_Payload.Length);
                    }
                }
                if (condition())
                    return;
                Thread.Sleep(2);
            }
            Assert.Fail("Timed out waiting for " + what + ". Events: " +
                string.Join(" | ", m_Endpoints.ConvertAll(endpoint => endpoint.ToString())));
        }

        [Test]
        public void ConnectSendDisconnect_IdsConsistentOnBothEnds()
        {
            var server = Create(52101, echoData: true);
            var client = Create();

            var clientId = client.transport.Connect("127.0.0.1", 52101);
            Assert.AreNotEqual(-1, clientId);
            PumpUntil(() => client.HasEvent(TransportEvent.Type.Connect, clientId) && server.Count(TransportEvent.Type.Connect) == 1, "connect");
            var serverId = server.Ids(TransportEvent.Type.Connect)[0];

            client.transport.SendData(clientId, k_Payload, k_Payload.Length);
            PumpUntil(() => client.HasEvent(TransportEvent.Type.Data, clientId), "echoed data");
            CollectionAssert.AreEqual(new[] { serverId }, server.Ids(TransportEvent.Type.Data), "server Data id must match its Connect id");

            client.transport.Disconnect(clientId);
            PumpUntil(() => server.Count(TransportEvent.Type.Disconnect) == 1, "server to see the disconnect");
            Assert.AreEqual(serverId, server.Ids(TransportEvent.Type.Disconnect)[0], "server Disconnect id must match its Connect id");
        }

        [Test]
        public void Reconnect_OnSameTransport_NewConnectionGetsConsistentIds()
        {
            var server = Create(52102, echoData: true);
            var client = Create();

            var firstId = client.transport.Connect("127.0.0.1", 52102);
            PumpUntil(() => client.HasEvent(TransportEvent.Type.Connect, firstId) && server.Count(TransportEvent.Type.Connect) == 1, "first connect");
            client.transport.Disconnect(firstId);
            PumpUntil(() => server.Count(TransportEvent.Type.Disconnect) == 1, "server to see the first disconnect");

            server.events.Clear();
            client.events.Clear();
            var secondId = client.transport.Connect("127.0.0.1", 52102);
            PumpUntil(() => client.HasEvent(TransportEvent.Type.Connect, secondId) && server.Count(TransportEvent.Type.Connect) == 1, "second connect");
            var serverId = server.Ids(TransportEvent.Type.Connect)[0];

            client.transport.SendData(secondId, k_Payload, k_Payload.Length);
            PumpUntil(() => client.HasEvent(TransportEvent.Type.Data, secondId), "echoed data after reconnect");
            CollectionAssert.AreEqual(new[] { serverId }, server.Ids(TransportEvent.Type.Data));
        }

        [Test]
        public void TwoConnectionsOnOneTransport_GetDistinctConsistentIds()
        {
            // The thin client runs many connections over a single SocketTransport
            var server = Create(52103, echoData: true);
            var client = Create();

            var a = client.transport.Connect("127.0.0.1", 52103);
            var b = client.transport.Connect("127.0.0.1", 52103);
            Assert.AreNotEqual(a, b);
            PumpUntil(() => client.HasEvent(TransportEvent.Type.Connect, a) && client.HasEvent(TransportEvent.Type.Connect, b)
                && server.Count(TransportEvent.Type.Connect) == 2, "both connects");
            var serverIds = server.Ids(TransportEvent.Type.Connect);
            Assert.AreNotEqual(serverIds[0], serverIds[1]);

            client.transport.SendData(a, k_Payload, k_Payload.Length);
            client.transport.SendData(b, k_Payload, k_Payload.Length);
            PumpUntil(() => client.HasEvent(TransportEvent.Type.Data, a) && client.HasEvent(TransportEvent.Type.Data, b), "echoed data on both");
            CollectionAssert.AreEquivalent(serverIds, server.Ids(TransportEvent.Type.Data), "server Data ids must match its Connect ids");
        }

        [Test]
        public void ServerDisconnect_ClientSeesDisconnectForThatConnectionOnly()
        {
            var server = Create(52104);
            var client = Create();

            var a = client.transport.Connect("127.0.0.1", 52104);
            PumpUntil(() => client.HasEvent(TransportEvent.Type.Connect, a) && server.Count(TransportEvent.Type.Connect) == 1, "first connect");
            var b = client.transport.Connect("127.0.0.1", 52104);
            PumpUntil(() => client.HasEvent(TransportEvent.Type.Connect, b) && server.Count(TransportEvent.Type.Connect) == 2, "second connect");

            // Server's first connection is the client's first one
            server.transport.Disconnect(server.Ids(TransportEvent.Type.Connect)[0]);
            PumpUntil(() => client.Count(TransportEvent.Type.Disconnect) == 1, "client to see the disconnect");
            CollectionAssert.AreEqual(new[] { a }, client.Ids(TransportEvent.Type.Disconnect));
        }

        // Quitting the game disconnects and shuts the transport down right away, without another update in between
        [Test]
        public void ClientShutdownRightAfterDisconnect_ServerSeesDisconnect()
        {
            var server = Create(52109);
            var client = Create();

            var clientId = client.transport.Connect("127.0.0.1", 52109);
            PumpUntil(() => client.HasEvent(TransportEvent.Type.Connect, clientId) && server.Count(TransportEvent.Type.Connect) == 1, "connect");

            client.transport.Disconnect(clientId);
            client.transport.Shutdown();
            m_Endpoints.Remove(client);

            PumpUntil(() => server.Count(TransportEvent.Type.Disconnect) == 1, "server to see the disconnect");
        }

        class NullCallbacks : INetworkCallbacks
        {
            public void OnConnect(int clientId) { }
            public void OnDisconnect(int clientId) { }
            public void OnEvent(int clientId, NetworkEvent info) { }
        }

        // The same shutdown as in ServerGameLoop
        [Test]
        public void NetworkServerShutdown_ClientsSeeDisconnect()
        {
            var clientA = Create();
            var clientB = Create();
            var serverTransport = new SocketTransport(52110);
            var server = new NetworkServer(serverTransport);
            var callbacks = new NullCallbacks();
            try
            {
                clientA.transport.Connect("127.0.0.1", 52110);
                clientB.transport.Connect("127.0.0.1", 52110);
                PumpUntil(() =>
                {
                    server.Update(callbacks);
                    return clientA.Count(TransportEvent.Type.Connect) == 1 && clientB.Count(TransportEvent.Type.Connect) == 1
                        && server.GetConnections().Count == 2;
                }, "both connects");
            }
            finally
            {
                server.Shutdown();
                serverTransport.Shutdown();
            }

            PumpUntil(() => clientA.Count(TransportEvent.Type.Disconnect) == 1 && clientB.Count(TransportEvent.Type.Disconnect) == 1,
                "both clients to see the disconnect");
        }

        [Test]
        public void ServerFull_RefusesExtraConnection()
        {
            var server = Create(52105, maxConnections: 1);
            var first = Create();
            var second = Create();

            var firstId = first.transport.Connect("127.0.0.1", 52105);
            PumpUntil(() => first.HasEvent(TransportEvent.Type.Connect, firstId) && server.Count(TransportEvent.Type.Connect) == 1, "first connect");

            var secondId = second.transport.Connect("127.0.0.1", 52105);
            PumpUntil(() => second.HasEvent(TransportEvent.Type.Disconnect, secondId), "refused client to be disconnected");
            Assert.AreEqual(1, server.Count(TransportEvent.Type.Connect), "server must not report the refused connection");
        }

        [Test]
        public void Disconnect_WithUnknownId_IsIgnored()
        {
            var client = Create(maxConnections: 4);
            Assert.DoesNotThrow(() =>
            {
                client.transport.Disconnect(-1);
                client.transport.Disconnect(0);     // valid slot, nothing in it
                client.transport.Disconnect(4);     // past the end of the table
            });
        }

        // A failed send must be reported and dropped, not throw (it used to NullReferenceException
        // because BeginSend's error was ignored and the invalid writer was used anyway)
        [Test]
        public void SendData_BeforeConnectionCompletes_IsDroppedWithWarning()
        {
            Create(52107);
            var client = Create();

            var clientId = client.transport.Connect("127.0.0.1", 52107);
            LogAssert.Expect(LogType.Warning, new Regex("dropping .*connection " + clientId));
            Assert.DoesNotThrow(() => client.transport.SendData(clientId, k_Payload, k_Payload.Length));
        }

        [Test]
        public void SendData_UnknownId_IsDroppedWithWarning()
        {
            var client = Create(maxConnections: 4);
            foreach (var id in new[] { -1, 0, 4 })   // before the table, empty slot, past the end
            {
                LogAssert.Expect(LogType.Warning, new Regex("dropping .*connection " + id));
                Assert.DoesNotThrow(() => client.transport.SendData(id, k_Payload, k_Payload.Length), "id " + id);
            }
        }

        [Test]
        public void SendData_PayloadTooLarge_IsDroppedWithWarning_AndConnectionStillWorks()
        {
            var server = Create(52108, echoData: true);
            var client = Create();

            var clientId = client.transport.Connect("127.0.0.1", 52108);
            PumpUntil(() => client.HasEvent(TransportEvent.Type.Connect, clientId) && server.Count(TransportEvent.Type.Connect) == 1, "connect");

            var tooLarge = new byte[4096];  // well past a single UDP packet
            LogAssert.Expect(LogType.Warning, new Regex("dropping .*connection " + clientId));
            Assert.DoesNotThrow(() => client.transport.SendData(clientId, tooLarge, tooLarge.Length));

            // The failed send must not leave the connection unusable
            client.transport.SendData(clientId, k_Payload, k_Payload.Length);
            PumpUntil(() => client.HasEvent(TransportEvent.Type.Data, clientId), "echoed data after the failed send");
        }

        [Test]
        public void NextEvent_ReceivingData_DoesNotAllocate()
        {
            var server = Create(52106);
            var client = Create();

            var clientId = client.transport.Connect("127.0.0.1", 52106);
            PumpUntil(() => client.HasEvent(TransportEvent.Type.Connect, clientId) && server.Count(TransportEvent.Type.Connect) == 1, "connect");

            // Warm up the receive path so JIT and first-use allocations happen outside the measurement
            client.transport.SendData(clientId, k_Payload, k_Payload.Length);
            PumpUntil(() => server.Count(TransportEvent.Type.Data) == 1, "warm-up data");

            for (int i = 0; i < 10; i++)
                client.transport.SendData(clientId, k_Payload, k_Payload.Length);
            client.transport.Update();

            // Every drain is measured; keep going until one has actually received packets
            int received = 0;
            for (int i = 0; i < k_MaxIterations && received == 0; i++)
            {
                Thread.Sleep(2);
                server.transport.Update();
                Assert.That(() =>
                {
                    while (server.transport.NextEvent(ref m_Event))
                        if (m_Event.type == TransportEvent.Type.Data)
                            received++;
                }, Is.Not.AllocatingGCMemory());
            }
            Assert.Greater(received, 0, "no data arrived, so nothing was measured");
        }

        TransportEvent m_Event = new TransportEvent();
    }
}
