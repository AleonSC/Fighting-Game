using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using NUnit.Framework;

namespace SquareUp
{
    public class NetTests
    {
        /// <summary>A bad connection between two addresses, on a fake clock.</summary>
        class Wire
        {
            public double Now, Delay, Jitter, Loss; public bool Cut;
            readonly Random rnd = new Random(5);
            readonly List<(double at, IPEndPoint to, IPEndPoint from, byte[] data)> air = new List<(double, IPEndPoint, IPEndPoint, byte[])>();
            public class End : ITransport
            {
                public Wire Net; public IPEndPoint Me;
                public void Send(IPEndPoint to, byte[] d, int n) { if (!Net.Cut && Net.rnd.NextDouble() >= Net.Loss) { var c = new byte[n]; Array.Copy(d, c, n); Net.air.Add((Net.Now + Net.Delay + Net.rnd.NextDouble() * Net.Jitter, to, Me, c)); } }
                public bool TryReceive(byte[] b, out int n, out IPEndPoint from)
                {
                    int i = Net.air.FindIndex(p => p.to.Equals(Me) && p.at <= Net.Now); n = 0; from = null; if (i < 0) return false;
                    var x = Net.air[i]; Net.air.RemoveAt(i); Array.Copy(x.data, b, n = x.data.Length); from = x.from; return true;
                }
                public void Dispose() { }
            }
            public End At(int host) => new End { Net = this, Me = new IPEndPoint(IPAddress.Parse("100.64.0." + host), 47777) };
        }

        class Pair
        {
            public Wire Wire; public NetGame A, B; public Func<int, int, int> Keys = (who, t) => 0; int t;
            public Pair(double delay, double jitter, double loss, int a = 0, int b = 1)
            {
                Wire = new Wire { Delay = delay, Jitter = jitter, Loss = loss };
                A = new NetGame(Wire.At(1), a, 111); B = new NetGame(Wire.At(2), b, 222); A.Call(new IPEndPoint(IPAddress.Parse("100.64.0.2"), 47777));
            }
            public void Run(int ticks, Func<bool> until = null)
            {
                for (int i = 0; i < ticks && (until == null || !until()); i++)
                {
                    Wire.Now += 1 / 60.0; t++;
                    A.Poll(Wire.Now); if (A.Ready()) A.Advance(Keys(0, t));
                    B.Poll(Wire.Now); if (B.Ready()) B.Advance(Keys(1, t));
                }
            }
        }

        static Func<int, int, int> Mash()
        {
            var r = new[] { new Random(1), new Random(2) }; var held = new int[2];
            return (who, t) => { if (r[who].Next(6) == 0) held[who] = r[who].Next(512) | (r[who].Next(3) == 0 ? Pad.Weave : 0); return held[who]; };
        }

        [TestCase(0.0, 0.0, 0.0)] [TestCase(0.03, 0.01, 0.02)] [TestCase(0.08, 0.04, 0.15)] [TestCase(0.2, 0.05, 0.1)]
        public void BothSidesSeeTheSameFight(double delay, double jitter, double loss)
        {
            var p = new Pair(delay, jitter, loss) { Keys = Mash() };
            p.Run(5000);
            Assert.AreEqual(NetStatus.Playing, p.A.Status); Assert.AreEqual(NetStatus.Playing, p.B.Status);
            Assert.AreNotEqual(p.A.Me, p.B.Me); Assert.AreEqual("dot", p.B.Sim.Chars[p.A.Me].Id);
            Assert.Greater(p.A.Roll.CheckFrame, 600, "checksums compared"); Assert.Less(Math.Abs(p.A.Roll.Frame - p.B.Roll.Frame), 10);
            if (delay >= 0.08) Assert.Greater(p.A.Roll.Rewinds, 20);
            if (delay <= 0.08) Assert.Greater(p.A.Roll.Frame, 4500, "runs at full speed");
        }

        [Test] public void OnlineMatchEqualsTheSameInputsPlayedLocally()
        {
            var p = new Pair(0.06, 0.03, 0.1); var mash = Mash(); int[] seen = { 2, 2 }; var log = new[] { new List<int> { 0, 0 }, new List<int> { 0, 0 } };
            p.Keys = (who, t) => { int k = mash(who, t); log[who].Add(k); return k; };
            p.Run(3000); p.Keys = (w, t) => { log[w].Add(0); return 0; }; p.Run(120);
            var local = new Sim("dot", "vee"); var states = new Dictionary<int, int>();
            for (int f = 0; f < p.A.Roll.CheckFrame; f++) local.Step(log[0][f], log[1][f]);
            Assert.AreEqual(local.Save().Hash(), p.A.Roll.CheckHash);
        }

        [Test] public void DesyncIsNoticed()
        {
            var p = new Pair(0.03, 0, 0); p.Run(200); p.A.Sim.P[0].Hp -= 1; p.Run(200);
            Assert.IsTrue(p.A.Status == NetStatus.Desync || p.B.Status == NetStatus.Desync); Assert.AreNotEqual(NetStatus.Playing, p.A.Status); Assert.AreNotEqual(NetStatus.Playing, p.B.Status);
        }

        [Test] public void BothCallingAtOnceStillConnects()
        {
            var p = new Pair(0.05, 0.02, 0.2); p.B.Call(new IPEndPoint(IPAddress.Parse("100.64.0.1"), 47777)); p.Run(200);
            Assert.AreEqual(NetStatus.Playing, p.A.Status); Assert.AreEqual(NetStatus.Playing, p.B.Status);
        }

        [Test] public void ShortDropoutRecoversLongOneEnds()
        {
            var p = new Pair(0.03, 0, 0) { Keys = Mash() }; p.Run(300); p.Wire.Cut = true; p.Run(120); Assert.IsTrue(p.A.Waiting); int f = p.A.Roll.Frame;
            p.Run(30); Assert.AreEqual(f, p.A.Roll.Frame, "holds still"); p.Wire.Cut = false; p.Run(1200); Assert.AreEqual(NetStatus.Playing, p.A.Status); Assert.Greater(p.A.Roll.Frame, f + 900);
            p.Wire.Cut = true; p.Run(400); Assert.AreEqual(NetStatus.Lost, p.A.Status);
        }

        [Test] public void LeavingTellsTheOtherSide() { var p = new Pair(0.03, 0, 0); p.Run(100); p.A.Dispose(); p.Run(20, () => p.B.Status == NetStatus.Left); Assert.AreEqual(NetStatus.Left, p.B.Status); }

        [Test] public void StrangersAreIgnoredDuringAMatch()
        {
            var p = new Pair(0.02, 0, 0); p.Run(100); var c = new NetGame(p.Wire.At(3), 2, 333); c.Call(new IPEndPoint(IPAddress.Parse("100.64.0.2"), 47777));
            for (int i = 0; i < 60; i++) { c.Poll(p.Wire.Now); p.Run(1); }
            Assert.AreEqual(NetStatus.Calling, c.Status); Assert.AreEqual(NetStatus.Playing, p.B.Status); Assert.AreEqual("100.64.0.1", p.B.Peer.Address.ToString());
        }

        [Test] public void RematchNeedsBothPlayers()
        {
            var p = new Pair(0.05, 0.02, 0.05); int ask = 0;
            p.Keys = (who, t) => p.A.Sim != null && p.A.Sim.Phase == Phase.Match ? ((ask >> who & 1) != 0 ? Pad.Rematch : 0) : who == 0 ? (t % 40 < 20 ? Pad.R : 0) | (t % 12 == 0 ? Pad.Heavy : 0) : 0;
            p.Run(30000, () => p.A.Status == NetStatus.Playing && p.A.Sim.Phase == Phase.Match && p.B.Sim.Phase == Phase.Match); Assert.AreEqual(Phase.Match, p.B.Sim.Phase);
            ask = 1; p.Run(120); Assert.AreEqual(Phase.Match, p.A.Sim.Phase); Assert.IsTrue(p.B.Sim.Ready[p.A.Me]);
            ask = 3; p.Run(60); Assert.AreNotEqual(Phase.Match, p.A.Sim.Phase); Assert.AreEqual(0, p.B.Sim.Won[0] + p.B.Sim.Won[1]);
            p.Run(600); Assert.AreEqual(NetStatus.Playing, p.A.Status);
        }

        [Test] public void RealSocketsConnect()
        {
            using (var ta = new UdpTransport(IPAddress.Loopback, 0)) using (var tb = new UdpTransport(IPAddress.Loopback, 0))
            {
                var a = new NetGame(ta, 0); var b = new NetGame(tb, 1); a.Call(tb.Local); var mash = Mash(); var clock = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 1500; i++) { double t = clock.Elapsed.TotalSeconds; a.Poll(t); if (a.Ready()) a.Advance(mash(0, i)); b.Poll(t); if (b.Ready()) b.Advance(mash(1, i)); if (i % 10 == 0) Thread.Sleep(1); }
                Assert.AreEqual(NetStatus.Playing, a.Status); Assert.AreEqual(NetStatus.Playing, b.Status); Assert.Greater(a.Roll.CheckFrame, 100);
            }
        }

        [Test] public void GarbagePacketsAreHarmless()
        {
            var p = new Pair(0.02, 0, 0); p.Run(100); var r = new Random(9); var bad = p.Wire.At(1); var to = new IPEndPoint(IPAddress.Parse("100.64.0.2"), 47777);
            for (int i = 0; i < 3000; i++) { var d = new byte[r.Next(80)]; r.NextBytes(d); if (d.Length > 4) { d[0] = (byte)'S'; d[1] = (byte)'Q'; d[2] = 1; d[3] = (byte)r.Next(5); } bad.Send(to, d, d.Length); if (i % 50 == 0) p.Run(1); }
            p.Run(200); Assert.AreEqual(NetStatus.Playing, p.B.Status);
        }

        [Test] public void ReadsTailscaleStatus()
        {
            var list = Tailnet.Parse("100.100.1.1  my-pc  me@  windows  -\n100.100.1.2  laptop  me@  macOS  active; direct 192.168.1.4:41641, tx 1 rx 2\n100.100.1.3  old  me@  linux  offline, last seen 3d ago\n100.100.1.4  phone  me@  iOS  idle\n100.100.1.5  deck.tail1.ts.net  pal@  linux  idle, tx 1 rx 1\n\n# Health check:\n#  - none\n", IPAddress.Parse("100.100.1.1"));
            Assert.AreEqual(2, list.Count); Assert.AreEqual("laptop", list[0].Name); Assert.AreEqual("deck", list[1].Name);
            Assert.IsTrue(Tailnet.InRange(IPAddress.Parse("100.127.255.1"))); Assert.IsFalse(Tailnet.InRange(IPAddress.Parse("100.128.0.1"))); Assert.IsFalse(Tailnet.InRange(IPAddress.Parse("192.168.1.4")));
        }
    }
}
