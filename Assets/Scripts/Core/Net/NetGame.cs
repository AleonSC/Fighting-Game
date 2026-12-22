using System;
using System.IO;
using System.Net;

namespace SquareUp
{
    public enum NetStatus { Lobby, Calling, Playing, Left, Lost, Desync, WrongVersion }

    /// <summary>
    /// One online match between two equal peers: no server and no host. Either side calls the other.
    /// Call Poll every rendered frame, then Advance once per 60 Hz frame while Ready.
    /// </summary>
    public class NetGame : IDisposable
    {
        const byte Version = 1, Hello = 1, Input = 2, Bye = 3;
        const double LostAfter = 6, WaitingAfter = 0.4;

        readonly ITransport net;
        readonly int nonce, pick;
        readonly byte[] inbox = new byte[1500], outbox = new byte[1500];
        readonly BinaryWriter w;
        int peerNonce, peerPick;
        bool called;                       // we placed the call, rather than answered one
        double heard, sent = -1, now;
        int peerFrame, sinceSkip; double peerFrameAt;
        int peerStamp; double peerStampAt; // echoed back to measure ping

        public NetStatus Status { get; private set; } = NetStatus.Lobby;
        public IPEndPoint Peer { get; private set; }
        public Rollback Roll { get; private set; }
        public Sim Sim => Roll?.Sim;
        public int Me => Roll.Me;
        public double Ping { get; private set; }       // seconds, there and back
        public bool Waiting => Status == NetStatus.Playing && now - heard > WaitingAfter;

        public NetGame(ITransport transport, int fighter, int? id = null)
        {
            net = transport; pick = fighter;
            nonce = id ?? new Random(Guid.NewGuid().GetHashCode()).Next(1, int.MaxValue);
            w = new BinaryWriter(new MemoryStream(outbox));
        }

        public void Call(IPEndPoint to) { Peer = to; peerNonce = 0; called = true; Status = NetStatus.Calling; heard = now; sent = -1; }
        public void Hang() { if (Status == NetStatus.Calling) { SendBye(); Status = NetStatus.Lobby; Peer = null; peerNonce = 0; } }

        public void Poll(double time)
        {
            now = time;
            for (int i = 0; i < 200 && net.TryReceive(inbox, out int n, out var from); i++)
            {
                try { Read(n, from); }
                catch (EndOfStreamException) { } // not one of ours
            }
            if (Status == NetStatus.Calling)
            {
                if (!called && now - heard > 3) { Status = NetStatus.Lobby; Peer = null; peerNonce = 0; }
                else if (now - sent > 0.2) SendHello();
            }
            if (Status != NetStatus.Playing) return;
            if (Roll.Desync) { SendBye(); Status = NetStatus.Desync; }
            else if (now - heard > LostAfter) Status = NetStatus.Lost;
            else if (now - sent > 0.014) SendInput();
        }

        /* ---------- playing ---------- */
        /// <summary>Whether to run a frame now. Whoever is ahead skips one now and then, so neither side does all the guessing.</summary>
        public bool Ready()
        {
            if (Status != NetStatus.Playing || !Roll.CanAdvance) return false;
            double ahead = Roll.Frame - (peerFrame + (now - peerFrameAt + Ping / 2) * 60);
            if (peerFrame > 0 && ahead > 1.5 && now - heard < 0.2 && ++sinceSkip > 6) { sinceSkip = 0; return false; }
            return true;
        }
        public void Advance(int mask) { Roll.Advance(mask); SendInput(); }

        void Begin()
        {
            int me = nonce < peerNonce ? 0 : 1;
            string a = Roster.All[pick].Id, b = Roster.All[peerPick].Id;
            Roll = new Rollback(me == 0 ? new Sim(a, b) : new Sim(b, a), me);
            Status = NetStatus.Playing; heard = now;
        }

        /* ---------- packets ---------- */
        void Read(int n, IPEndPoint from)
        {
            var r = new BinaryReader(new MemoryStream(inbox, 0, n));
            if (r.ReadByte() != 'S' || r.ReadByte() != 'Q') return;
            byte version = r.ReadByte(), type = r.ReadByte();
            bool isPeer = Peer != null && Peer.Equals(from);

            if (type == Hello)
            {
                int theirs = r.ReadInt32(), echo = r.ReadInt32(), rules = r.ReadInt32(), fighter = r.ReadByte();
                if (Status == NetStatus.Playing) { if (isPeer && theirs == peerNonce) SendHello(); return; } // they missed our answer
                if (Status != NetStatus.Lobby && !(Status == NetStatus.Calling && isPeer)) return;
                if (theirs == nonce || theirs == 0 || fighter >= Roster.All.Length) return;
                if (echo != 0 && echo != nonce) return; // left over from an earlier call
                if (Status == NetStatus.Lobby) { Peer = from; called = false; Status = NetStatus.Calling; }
                peerNonce = theirs; peerPick = fighter; heard = now;
                SendHello();
                if (version != Version || rules != Roster.RulesHash) Status = NetStatus.WrongVersion;
                else if (echo == nonce) Begin();
                return;
            }
            if (!isPeer || version != Version || r.ReadInt32() != (nonce ^ peerNonce) || peerNonce == 0) return;
            if (type == Bye)
            {
                if (Status == NetStatus.Playing) Status = NetStatus.Left;
                else if (Status == NetStatus.Calling && !called) { Status = NetStatus.Lobby; Peer = null; peerNonce = 0; }
                return;
            }
            if (type != Input) return;
            if (Status == NetStatus.Calling) Begin(); // their first input proves they heard us
            if (Status != NetStatus.Playing) return;

            heard = now;
            int frame = r.ReadInt32(), ack = r.ReadInt32(), stamp = r.ReadInt32(), echoed = r.ReadInt32(), checkFrame = r.ReadInt32(), check = r.ReadInt32(), first = r.ReadInt32(), count = r.ReadByte();
            if (frame > peerFrame) { peerFrame = frame; peerFrameAt = now; }
            if (ack > acked && ack <= Roll.LastLocal) acked = ack;
            if (stamp > peerStamp) { peerStamp = stamp; peerStampAt = now; }
            if (echoed > 0) { double p = now - echoed / 1000.0; if (p >= 0 && p < 5) Ping = Ping == 0 ? p : Ping * 0.9 + p * 0.1; }
            for (int i = 0; i < count; i++) Roll.AddRemote(first + i, r.ReadUInt16());
            Roll.AddCheck(checkFrame, check);
        }
        int acked = Rollback.Delay - 1;

        void Head(byte type) { w.BaseStream.Position = 0; w.Write((byte)'S'); w.Write((byte)'Q'); w.Write(Version); w.Write(type); }
        void Send() { w.Flush(); net.Send(Peer, outbox, (int)w.BaseStream.Position); }
        void SendHello() { Head(Hello); w.Write(nonce); w.Write(peerNonce); w.Write(Roster.RulesHash); w.Write((byte)pick); Send(); sent = now; }
        void SendBye() { if (Peer == null || peerNonce == 0) return; for (int i = 0; i < 3; i++) { Head(Bye); w.Write(nonce ^ peerNonce); Send(); } }
        void SendInput()
        {
            // every input they have not confirmed, so a lost packet costs nothing
            int first = acked + 1, count = Math.Min(64, Roll.LastLocal - acked);
            Head(Input); w.Write(nonce ^ peerNonce); w.Write(Roll.Frame); w.Write(Roll.LastRemote);
            w.Write((int)(now * 1000)); w.Write(peerStamp > 0 ? peerStamp + (int)((now - peerStampAt) * 1000) : 0);
            w.Write(Roll.CheckFrame); w.Write(Roll.CheckHash); w.Write(first); w.Write((byte)count);
            for (int i = 0; i < count; i++) w.Write((ushort)Roll.Local(first + i));
            Send(); sent = now;
        }

        public void Dispose() { if (Status == NetStatus.Playing || Status == NetStatus.Calling) SendBye(); net.Dispose(); }
    }
}
