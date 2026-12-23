using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace SquareUp
{
    public class SimTests
    {
        static readonly Dictionary<string, int> Keys = new Dictionary<string, int>
        {
            { "5L", Pad.Light }, { "2L", Pad.D | Pad.Light }, { "5H", Pad.Heavy }, { "6H", Pad.R | Pad.Heavy }, { "4H", Pad.L | Pad.Heavy }, { "2H", Pad.D | Pad.Heavy },
            { "5S", Pad.Special }, { "6S", Pad.R | Pad.Special }, { "2S", Pad.D | Pad.Special }, { "T", Pad.Throw },
        };
        static readonly string[] Ids = { "dot", "vee", "brick" };

        static Sim Arena(string a, string b, double gap) { var s = new Sim(a, b, true); s.P[0].X = -gap / 2; s.P[1].X = gap / 2; return s; }
        static void Run(Sim s, int n, int a = 0, int b = 0) { for (int i = 0; i < n; i++) s.Step(a, b); }
        static bool Did(Sim s, Ev e) => s.Events.Any(x => x.Type == e);
        static int Until(Sim s, Func<Sim, bool> f, int a = 0, int b = 0, int max = 400) { for (int i = 1; i <= max; i++) { s.Step(a, b); if (f(s)) return i; } return -1; }
        static Func<double> Rnd(long r) => () => (r = r * 48271 % 2147483647) / 2147483647.0;

        [Test] public void StrikesConnectOnTheirStartupFrame([Values("dot", "vee", "brick")] string c, [Values("5L", "2L", "5H", "6H", "4H", "2H")] string id) =>
            Assert.AreEqual(Roster.Get(c).Moves[id].Startup, Until(Arena(c, "dot", 60), s => Did(s, Ev.Hit), Keys[id]));

        [Test] public void MeasuredAdvantageMatchesMoveData([Values("dot", "vee", "brick")] string c, [Values] bool block)
        {
            foreach (var m in Roster.Get(c).Moves.Values)
            {
                if (!m.OnHit.HasValue || m.Go != null || !block && (m.Knockdown || m.Launch > 0)) continue;
                var s = Arena(c, "dot", 60); int guard = block ? Pad.R | (m.Guard == Guard.Low ? Pad.D : 0) : 0, a = -1, d = -1; bool touched = false;
                for (int i = 0; i < 200 && (a < 0 || d < 0); i++)
                {
                    s.Step(i == 0 ? Keys[m.Id] : 0, touched ? 0 : guard);
                    if (Did(s, Ev.Hit) || Did(s, Ev.Block)) { Assert.IsTrue(Did(s, block ? Ev.Block : Ev.Hit), m.Name); touched = true; continue; }
                    if (!touched) continue;
                    if (a < 0 && s.P[0].Free) a = i;
                    if (d < 0 && s.P[1].Free) d = i;
                }
                Assert.AreEqual(block ? m.OnBlock : m.OnHit, d - a, m.Name);
            }
        }

        [Test] public void OnePixelDecidesHitOrWhiff([Values("5L", "5H", "2H")] string id)
        {
            bool Lands(int gap) => Until(Arena("dot", "dot", gap), s => Did(s, Ev.Hit), Keys[id], 0, 40) > 0;
            int g = 60; while (Lands(g)) g++;
            Assert.That(g, Is.InRange(100, 200)); Assert.IsTrue(Lands(g - 1)); Assert.IsFalse(Lands(g + 1));
        }

        [TestCase("2L", false, false)] [TestCase("2L", true, true)] [TestCase("6H", true, false)] [TestCase("6H", false, true)] [TestCase("5H", false, true)] [TestCase("5H", true, true)]
        public void LowsAndOverheads(string id, bool crouching, bool blocked)
        {
            var s = Arena("dot", "dot", 60); Until(s, x => Did(x, Ev.Hit) || Did(x, Ev.Block), Keys[id], Pad.R | (crouching ? Pad.D : 0));
            Assert.AreEqual(blocked, Did(s, Ev.Block));
        }

        [Test] public void JabHeavySpecialIsATrueCombo([Values("dot", "vee", "brick")] string c)
        {
            var s = Arena(c, "dot", 70); int stage = 0, best = 0;
            for (int i = 0; i < 160; i++)
            {
                var p = s.P[0]; bool con = p.Contact == 2 && s.Stop > 0; int k = i == 0 ? Pad.Light : 0;
                if (con && stage == 0) { k = Pad.Heavy; stage = 1; } else if (con && stage == 1 && p.Move.Id == "5H") { k = Pad.Special; stage = 2; }
                s.Step(k, 0); best = Math.Max(best, s.P[1].Combo);
            }
            Assert.AreEqual(3, best);
        }

        [Test] public void ThrowsLandCanBeEscapedAndLoseToJumps()
        {
            var s = Arena("dot", "vee", 50); s.Step(Pad.Throw, 0); Run(s, 60); Assert.Less(s.P[1].Hp, 950);
            s = Arena("dot", "vee", 50); s.Step(Pad.Throw, 0); Until(s, x => x.P[1].St == St.Thrown); Run(s, 2); s.Step(0, Pad.Throw); Run(s, 60); Assert.AreEqual(950, s.P[1].Hp);
            s = Arena("dot", "vee", 50); s.Step(Pad.Throw, Pad.U); Run(s, 20); Assert.AreEqual(950, s.P[1].Hp);
        }

        [Test] public void InvulnerabilityAndArmour()
        {
            var s = Arena("dot", "dot", 60); s.Step(Keys["2S"], Pad.Light); Run(s, 12); Assert.AreEqual(1000, s.P[0].Hp); Assert.Less(s.P[1].Hp, 1000);
            s = Arena("brick", "dot", 60); s.Step(Pad.Special, Pad.Light); Assert.Greater(Until(s, x => Did(x, Ev.Armor)), 0); Assert.Greater(Until(s, x => Did(x, Ev.Hit)), 0);
        }

        /* clashes */
        static Sim Clash(int a = Pad.Light, int b = Pad.Light, int late = 0)
        {
            var s = Arena("dot", "vee", 70); for (int i = 0; i < 30 && s.P[0].St != St.Clash; i++) s.Step(i == 0 ? a : 0, i == late ? b : 0);
            return s;
        }
        [TestCase(Pad.Light, 0, true)] [TestCase(Pad.Light, 3, true)] [TestCase(Pad.Light, 4, false)] [TestCase(Pad.Heavy, 0, true)] [TestCase(Pad.Heavy, 3, true)]
        public void EqualMovesClash(int key, int late, bool clash)
        {
            var s = Clash(key, key, late); Assert.AreEqual(clash, s.P[0].St == St.Clash);
            if (clash) { Run(s, 60); Assert.AreEqual(1000, s.P[0].Hp); Assert.AreEqual(950, s.P[1].Hp); Assert.IsTrue(s.P[0].Free && s.P[1].Free); }
        }
        [Test] public void EqualPressesKeepTheClashGoing([Values(Pad.Light, Pad.Heavy, Pad.Special)] int key)
        {
            var s = Clash(); for (int n = 2; n <= 8; n++) { Run(s, 3); s.Step(key, key); Assert.Greater(Until(s, z => z.ClashCount == n, 0, 0, 40), 0, "clash " + n); }
            Assert.AreEqual(1000, s.P[0].Hp); Assert.AreEqual(950, s.P[1].Hp);
        }
        [TestCase(Pad.Heavy, Pad.Light, 0)] [TestCase(Pad.Special, Pad.Heavy, 0)] [TestCase(Pad.Light, Pad.Special, 1)] [TestCase(Pad.Light, Pad.Heavy, 1)]
        public void StrongerPressWinsTheClash(int a, int b, int winner)
        {
            foreach (var x in Ids) foreach (var y in Ids)
            {
                var s = Arena(x, y, 70); s.Step(Pad.Light, Pad.Light); Until(s, z => z.P[0].St == St.Clash, 0, 0, 20); Run(s, 3); s.Step(a, b); Until(s, z => Did(z, Ev.Hit), 0, 0, 40);
                Assert.Less(s.P[1 - winner].Hp, s.Chars[1 - winner].Hp); Assert.AreEqual(s.Chars[winner].Hp, s.P[winner].Hp);
            }
        }
        [Test] public void WaitingOutAClashLetsYouBlock()
        {
            var s = Clash(); Run(s, 3); s.Step(Pad.Special, 0); Assert.Greater(Until(s, z => Did(z, Ev.Block), 0, Pad.R, 60), 0);
        }

        [Test] public void HoldingAwayBlocksEveryGroundedStrike([Values("dot", "vee", "brick")] string a, [Values("dot", "vee", "brick")] string d, [Values("5L", "5H", "6H", "4H")] string id)
        {
            var s = Arena(a, d, 60); s.Step(Keys[id], Pad.R); Assert.Greater(Until(s, z => Did(z, Ev.Block), 0, Pad.R, 40), 0);
        }

        /* dash cancels */
        // Attack, then hold off until it touches (or a given frame) and dash.
        static Sim Rushing(string id, int guard, double gap = 60, int dir = Pad.R)
        {
            var s = Arena("dot", "dot", gap); s.Step(Keys[id], guard);
            Until(s, z => z.P[0].Contact > 0, 0, guard, 40); s.Step(dir | Pad.Dash, guard); Until(s, z => z.Stop == 0 && z.P[0].St != St.Attack, 0, guard, 20); return s;
        }
        [Test] public void DashCancelsAHitOrABlock([Values("5L", "2L", "5H", "4H", "2H")] string id, [Values(Pad.L, Pad.R)] int dir, [Values] bool blocked)
        {
            var s = Rushing(id, blocked ? Pad.R | (id[0] == '2' ? Pad.D : 0) : 0, 60, dir);
            Assert.AreEqual(dir == Pad.R ? St.Dash : St.BackDash, s.P[0].St); Assert.IsFalse(s.P[0].Invulnerable, "it dodges nothing");
        }
        [Test] public void DashCancelLinksHeavyIntoJab()
        {
            var s = Rushing("5H", 0); Until(s, z => z.P[1].Combo == 2 || z.P[1].Free, Pad.Light, 0, 5); for (int i = 0; i < 20 && s.P[1].Combo < 2 && !s.P[1].Free; i++) s.Step(i % 2 == 0 ? Pad.Light : 0, 0);
            Assert.AreEqual(2, s.P[1].Combo);
        }
        [Test] public void WhiffsCancelOnlyLateInRecovery()
        {
            var m = new Sim("dot", "dot").P[0].Char.Moves["5H"]; int from = m.Startup + m.Active + m.Recovery / 2;
            foreach (int f in new[] { 3, m.Startup, from - 9, from + 1 })
            {
                var s = Arena("dot", "dot", 600); s.Step(Pad.Heavy, 0); Until(s, z => z.P[0].F == f); s.Step(Pad.R | Pad.Dash, 0); s.Step(0, 0);
                Assert.AreEqual(f > from, s.P[0].St == St.Dash, "frame " + f);
            }
        }
        [Test] public void ThrowsAndParriedAttacksDoNotCancel()
        {
            var s = Arena("dot", "dot", 400); s.Step(Pad.Throw, 0); for (int i = 0; i < 20; i++) { s.Step(i % 2 == 0 ? Pad.R | Pad.Dash : 0, 0); Assert.AreEqual(St.Attack, s.P[0].St); }
            s = Arena("dot", "dot", 60); s.Step(Pad.Heavy, 0); Until(s, z => z.P[0].F == 8); Until(s, z => Did(z, Ev.Parry), 0, Pad.L, 10); Assert.IsTrue(Did(s, Ev.Parry));
            for (int i = 0; i < 25; i++) { s.Step(i % 2 == 0 ? Pad.R | Pad.Dash : 0, 0); Assert.AreEqual(St.Attack, s.P[0].St); }
        }
        [Test] public void TwoCancelsPerComboSoNothingLoops([Values("dot", "vee", "brick")] string a, [Values("dot", "vee", "brick")] string d, [Values(Pad.Light, Pad.Heavy)] int btn)
        {
            foreach (double at in new[] { 0.0, 560 }) // midscreen and with their back to the wall
            {
                var s = Arena(a, d, 60); s.P[0].X += at; s.P[1].X += at; int best = 0, n = 0, most = 0;
                for (int i = 0; i < 900; i++)
                {
                    var p = s.P[0]; bool dash = p.St == St.Attack && p.Contact == 2 && i % 2 == 0;
                    s.Step(dash ? Pad.R | Pad.Dash : i % 2 == 0 ? btn : 0, 0);
                    if (s.P[1].Combo == 0) n = 0; if (Did(s, Ev.Cancel)) n++; most = Math.Max(most, n); best = Math.Max(best, s.P[1].Combo); s.P[1].Hp = 1000;
                }
                Assert.LessOrEqual(most, Sim.MaxRush); Assert.Greater(best, 1); Assert.Less(best, 9);
            }
        }
        [Test] public void BlockedDashPressureLeavesAGap()
        {
            var s = Rushing("5L", Pad.R); bool free = false;
            for (int i = 0; i < 20 && !free; i++) { s.Step(i % 2 == 0 ? Pad.Light : 0, Pad.R); if (Did(s, Ev.Block)) break; free = s.P[1].Free; }
            Assert.IsTrue(free);
        }
        [Test] public void AirAttackCancelsIntoAirDashAndAnotherAttack()
        {
            var s = Airborne(); s.P[1].X = s.P[0].X + 50; Until(s, z => z.P[0].Vy < -3); s.P[0].Y = 60; s.Step(Pad.Light, 0); Until(s, z => z.P[0].Contact > 0, 0, 0, 14); Assert.AreEqual(2, s.P[0].Contact);
            s.Step(Pad.R | Pad.Dash, 0); Until(s, z => z.P[0].St == St.AirDash, 0, 0, 10); Assert.AreEqual(St.AirDash, s.P[0].St); Run(s, 4); Until(s, z => z.P[0].St == St.Attack, Pad.Light, 0, 4); Assert.AreEqual("jL", s.P[0].Move?.Id);
        }

        /* juggles */
        // Uppercut, chase, then press the given buttons as soon as each hit allows. Returns the longest combo.
        static int Juggle(string a, string d, int[] air, bool mash, bool chase = true)
        {
            var s = Arena(a, d, 60); int n = 0, best = 0, wait = 0; s.Step(Keys["4H"], 0);
            for (int i = 0; i < 200; i++)
            {
                var p = s.P[0]; var o = s.P[1]; int k = 0; if (wait > 0) wait--;
                if (chase && p.St == St.Attack && p.Move.Id == "4H" && p.Contact == 2) k = Pad.U;
                bool ready = p.St == St.Jump || (p.St == St.Attack && p.Move.Air && p.Contact == 2 && s.Stop > 0);
                if (n < air.Length && wait == 0 && ready && o.Y - p.Y < 30) { k = air[n++]; wait = 10; }
                s.Step(k, mash && o.St == St.Air && i % 3 == 0 ? Pad.Light : 0); best = Math.Max(best, o.Combo);
            }
            return best;
        }
        [Test] public void LaunchChaseAndAirChain([Values("dot", "vee", "brick")] string a, [Values("dot", "vee", "brick")] string d, [Values] bool mash) =>
            Assert.AreEqual(4, Juggle(a, d, new[] { Pad.Light, Pad.Light, Pad.Heavy }, mash));
        [Test] public void NoChaseWithoutHoldingUp() => Assert.AreEqual(1, Juggle("dot", "dot", new[] { Pad.Light }, false, false));
        [Test] public void JugglesEndAfterSixHits()
        {
            var s = Arena("vee", "dot", 60); int best = 0; Until(s, z => Did(z, Ev.Hit), Keys["4H"]);
            for (int i = 0; i < 400; i++) { if (s.P[1].St == St.Air) { s.P[0].X = s.P[1].X - 60; if (s.P[0].Free) s.P[1].Y = Math.Min(s.P[1].Y, 60); } else if (best > 1) break; s.Step(i % 2 == 0 ? Pad.Light : 0, 0); best = Math.Max(best, s.P[1].Combo); }
            Assert.AreEqual(Sim.MaxJuggle, best);
        }

        /* recovery */
        static Sim Floored(Action<Sim> also = null) { var s = Arena("dot", "dot", 60); s.Step(Keys["2H"], 0); Until(s, z => z.P[1].St == St.Down); return s; }
        [TestCase(0, true)] [TestCase(9, true)] [TestCase(10, false)] [TestCase(20, false)]
        public void GettingUpFast(int wait, bool fast)
        {
            foreach (int b in new[] { Pad.Light, Pad.Heavy, Pad.Special, Pad.Throw }) { var s = Floored(); Run(s, wait); s.Step(0, b); Assert.AreEqual(fast, s.P[1].St == St.Rise); }
            int up = Until(Floored(), z => z.P[1].Free, 0, 0); var q = Floored(); q.Step(0, Pad.Light); Assert.Less(Until(q, z => z.P[1].Free), up - 15);
        }
        [Test] public void RollingWhileGettingUp() { var s = Floored(); double x = s.P[1].X; s.Step(0, Pad.Light | Pad.R); Until(s, z => z.P[1].Free); Assert.Greater(s.P[1].X, x + 60); }
        [Test] public void FlippingOutOfTheAir()
        {
            var s = Arena("dot", "dot", 60); Until(s, z => z.P[1].St == St.Air, Keys["4H"]); Run(s, 12); s.Step(0, Pad.Heavy); Assert.AreEqual(St.Air, s.P[1].St, "too soon");
            Until(s, z => z.P[1].F >= Sim.FlipFrom + 1); s.Step(0, 0); s.Step(0, Pad.Heavy); Assert.AreEqual(St.Flip, s.P[1].St); Assert.IsTrue(s.P[1].Invulnerable); Until(s, z => z.P[1].Free); Assert.Less(s.P[1].Hp, 1000);
        }

        [Test] public void DoubleTapAndHoldSprints([Values(Pad.L, Pad.R)] int dir)
        {
            var s = Arena("dot", "dot", dir == Pad.R ? 800 : 400); Run(s, 2, dir); Run(s, 2); Run(s, 30, dir); Assert.AreEqual(St.Sprint, s.P[0].St); double x = s.P[0].X; Run(s, 10, dir);
            Assert.AreEqual(dir == Pad.R ? 10 * s.P[0].Char.Sprint : -10 * s.P[0].Char.SprintBack, s.P[0].X - x, 0.1); s.Step(0, 0); Assert.IsTrue(s.P[0].Free, "stops on release");
            s = Arena("dot", "dot", 400); Run(s, 2, dir); Run(s, 2); Run(s, 2, dir); Run(s, 25); Assert.IsTrue(s.P[0].Free, "a tap only dashes");
            s = Arena("dot", "dot", 400); Run(s, 40, dir | Pad.Dash); Assert.AreNotEqual(St.Sprint, s.P[0].St, "the dash button only dashes");
        }
        [Test] public void SprintIntoAttackButNoBlock()
        {
            var s = Arena("dot", "dot", 400); Run(s, 2, Pad.R); Run(s, 2); Run(s, 20, Pad.R); s.Step(Pad.R | Pad.Heavy, 0); Assert.AreEqual("6H", s.P[0].Move.Id);
            s = Arena("dot", "dot", 100); Run(s, 2, 0, Pad.R); Run(s, 2); Run(s, 18, 0, Pad.R); Assert.AreEqual(St.Sprint, s.P[1].St); s.P[0].X = s.P[1].X - 60; Until(s, z => Did(z, Ev.Hit) || Did(z, Ev.Block), Pad.Light, Pad.R, 10); Assert.IsTrue(Did(s, Ev.Hit));
        }

        /* counters */
        [Test] public void CountersBuildUpToThree()
        {
            var s = Arena("dot", "dot", 400); Run(s, 719); Assert.AreEqual(0, s.P[0].Counters); Run(s, 1); Assert.AreEqual(1, s.P[0].Counters); Run(s, 5000); Assert.AreEqual(3, s.P[0].Counters);
            s = Arena("dot", "dot", 60); Until(s, z => Did(z, Ev.Hit), Pad.Light); Assert.Greater(s.P[0].Meter, s.P[1].Meter + 90); 
            s = Arena("dot", "dot", 60); Until(s, z => Did(z, Ev.Block), Pad.Light, Pad.R); Assert.Greater(s.P[1].Meter, s.P[0].Meter + 90);
        }
        static Sim Tele(string id, int early, int stock, double gap = 60, double shift = 0)
        {
            var s = Arena("dot", "dot", gap); foreach (var p in s.P) p.X += shift; s.P[1].Meter = stock * Sim.Stock; int hit = s.Chars[0].Moves[id].Startup, start = Math.Max(1, early - hit + 2), tap = start + hit - 1 - early;
            for (int i = 1; i <= start + hit - 1; i++) s.Step(i == start ? Keys[id] : 0, i == tap ? Pad.Weave : 0);
            return s;
        }
        [Test] public void TeleportWindowIsTwelveFrames()
        {
            for (int early = 0; early < 17; early++) { var s = Tele("5H", early, 2); Assert.AreEqual(early < 12, s.P[1].St == St.Teleport, "early by " + early); Assert.AreEqual(early < 12 ? 1 : 2, s.P[1].Counters); }
            Assert.AreEqual(St.Hit, Tele("5H", 2, 0).P[1].St, "needs a counter");
        }
        [Test] public void TeleportEndsBehindAndPunishes([Values("5L", "2L", "5H", "T")] string id, [Values(0, 580, -580)] double shift)
        {
            var s = Tele(id, 2, 1, 60, shift); Assert.AreEqual(St.Teleport, s.P[1].St); Until(s, z => z.P[1].Free); Assert.AreEqual(1000, s.P[1].Hp);
            Assert.Less(s.P[1].X, s.P[0].X); Assert.AreEqual(1, s.P[1].Face); Assert.IsFalse(s.P[0].Free); Assert.LessOrEqual(Math.Abs(s.P[1].X), Sim.Wall); Assert.LessOrEqual(Math.Abs(s.P[0].X), Sim.Wall);
            Assert.Greater(Until(s, z => Did(z, Ev.Hit), 0, id == "2L" ? Pad.D | Pad.Light : Pad.Light, 10), 0); Assert.Less(s.P[0].Hp, 1000);
        }
        [Test] public void TeleportPastAProjectile()
        {
            var s = Arena("dot", "dot", 300); s.P[1].Meter = Sim.Stock; s.Step(Pad.Special, 0); Until(s, z => z.Shots.Count > 0 && z.P[1].X - z.Shots[0].X < 60); Until(s, z => z.P[1].St == St.Teleport, 0, Pad.Weave, 8);
            Until(s, z => z.P[1].Free); Assert.Less(s.P[1].X, s.P[0].X); Assert.AreEqual(1000, s.P[1].Hp);
        }

        [Test] public void BufferAndDash()
        {
            var s = Arena("dot", "dot", 400); s.Step(Pad.Light, 0); Run(s, s.P[0].Char.Moves["5L"].Total - 4); s.Step(Pad.Heavy, 0); Run(s, 4); Assert.AreEqual("5H", s.P[0].Move.Id);
            s = Arena("dot", "dot", 400); Run(s, 2, Pad.R); Run(s, 2); s.Step(Pad.R, 0); Assert.AreEqual(St.Dash, s.P[0].St);
        }

        static Sim Airborne() { var s = Arena("dot", "dot", 400); s.Step(Pad.U, 0); Until(s, x => x.P[0].St == St.Jump); Run(s, 12); return s; }

        [Test] public void DoubleJumpOncePerJumpAndOnlyOnANewPress()
        {
            var s = Arena("dot", "dot", 400); double single = 0; for (int i = 0; i < 45; i++) { s.Step(Pad.U, 0); single = Math.Max(single, s.P[0].Y); }
            s = Airborne(); s.Step(Pad.U, 0); Assert.IsTrue(Did(s, Ev.AirJump)); double top = 0;
            for (int i = 0; i < 20; i++) { s.Step(0, 0); top = Math.Max(top, s.P[0].Y); }
            Assert.Greater(top, single + 30);
            s.Step(Pad.U, 0); Assert.IsFalse(Did(s, Ev.AirJump));
            Until(s, x => x.P[0].Free); s.Step(Pad.U, 0); Until(s, x => x.P[0].St == St.Jump); Run(s, 5); s.Step(Pad.U, 0); Assert.IsTrue(Did(s, Ev.AirJump), "refreshed by landing");
        }

        [Test] public void AirDashHoldsHeightOncePerJump([Values(Pad.L, Pad.R)] int dir)
        {
            var s = Airborne(); s.Step(dir | Pad.Dash, 0); Assert.AreEqual(St.AirDash, s.P[0].St);
            double x = s.P[0].X, y = s.P[0].Y; Run(s, 10); Assert.AreEqual(y, s.P[0].Y); Assert.Greater((s.P[0].X - x) * (dir == Pad.R ? 1 : -1), 60);
            Until(s, z => z.P[0].St == St.Jump); s.Step(dir | Pad.Dash, 0); Assert.AreEqual(St.Jump, s.P[0].St);
        }

        [Test] public void AirDashIntoKick()
        {
            var s = Airborne(); s.Step(Pad.R | Pad.Dash, 0); Run(s, 5); s.Step(Pad.Heavy, 0); Assert.AreEqual(St.AirDash, s.P[0].St, "not while dodging");
            Run(s, 5); Assert.AreEqual("jH", s.P[0].Move?.Id);
        }

        // A strike that is active on exactly one side of the dodge window.
        [TestCase(1, true)] [TestCase(9, true)] [TestCase(10, false)] [TestCase(16, false)]
        public void GroundDashDodgesOnlyAtTheStart(int frame, bool safe)
        {
            var s = Arena("dot", "dot", 500); s.Step(Pad.R | Pad.Dash, 0); Run(s, frame - 1);
            Assert.AreEqual(St.Dash, s.P[0].St); Assert.AreEqual(frame, s.P[0].F); Assert.AreEqual(safe, s.P[0].Invulnerable);
        }

        [Test] public void DashPassesThroughAProjectile()
        {
            var s = Arena("dot", "dot", 400); s.Step(0, Pad.Special); Until(s, x => x.Shots.Count > 0);
            Until(s, x => x.Shots[0].X - x.P[0].X < 75); s.Step(Pad.R | Pad.Dash, 0); Run(s, 20);
            Assert.AreEqual(1000, s.P[0].Hp); Assert.Greater(s.P[0].X, -200);
        }

        [Test] public void DashButtonAloneDodgesAway() { var s = Arena("dot", "dot", 200); s.Step(Pad.Dash, 0); Assert.AreEqual(St.BackDash, s.P[0].St); }

        // Dot's jab connects on frame 4 of the move. Tap this many frames before, holding or releasing after.
        static Sim Parry(string id, int early, bool hold = false, double gap = 60)
        {
            var s = Arena("dot", "dot", gap); int hit = s.Chars[0].Moves[id].Startup, start = Math.Max(1, early - hit + 2), tap = start + hit - 1 - early;
            for (int i = 1; i <= start + hit - 1; i++) s.Step(i == start ? Keys[id] : 0, i == tap || (hold && i > tap) ? Pad.L : 0);
            return s;
        }

        [Test] public void ParryWindowIsSixFrames([Values] bool hold)
        {
            for (int early = 0; early < 12; early++)
            {
                var s = Parry("5H", early, hold);
                Assert.AreEqual(early < Sim.ParryWindow, Did(s, Ev.Parry), "early by " + early); Assert.AreEqual(early >= Sim.ParryWindow, Did(s, Ev.Hit));
                Assert.AreEqual(early < Sim.ParryWindow, s.P[1].Hp == 1000);
            }
        }

        [Test] public void ParryStopsLowsOverheadsAndUppercuts([Values("5L", "2L", "5H", "6H", "4H", "2H")] string id) => Assert.IsTrue(Did(Parry(id, 2), Ev.Parry));

        [Test] public void ParryGivesAFreeHitAndStopsCancels([Values("5L", "5H", "2H")] string id)
        {
            var s = Parry(id, 2); double x = s.P[1].X; Run(s, 11, Pad.Special); Run(s, 1, 0, id == "2H" ? Pad.D | Pad.Light : Pad.Light); // a jab goes over the sweep
            Assert.AreEqual(x, s.P[1].X, "no pushback");
            Assert.Greater(Until(s, z => Did(z, Ev.Hit), 0, 0, 8), 0); Assert.Less(s.P[0].Hp, 1000); Assert.AreEqual(1000, s.P[1].Hp);
        }

        [Test] public void MashingForwardDoesNotParry()
        {
            var s = Arena("dot", "dot", 60); int hit = s.Chars[0].Moves["5H"].Startup;
            // first tap 14 frames early, then every other frame
            for (int i = 0; i < 15; i++) s.Step(i == 15 - hit ? Pad.Heavy : 0, i % 2 == 0 && i != 2 ? Pad.L : 0);
            Assert.IsFalse(Did(s, Ev.Parry));
        }

        [Test] public void ParryNeedsAFreshTapTowardWhileStanding()
        {
            var s = Arena("dot", "dot", 60); Run(s, 10, 0, Pad.L); Until(s, z => Did(z, Ev.Hit) || Did(z, Ev.Parry), Pad.Light, Pad.L, 10); Assert.IsTrue(Did(s, Ev.Hit), "holding forward");
            s = Arena("dot", "dot", 60); Until(s, z => Did(z, Ev.Hit) || Did(z, Ev.Parry), Pad.Light, Pad.L | Pad.D, 10); Assert.IsTrue(Did(s, Ev.Hit), "crouching");
            s = Arena("dot", "dot", 60); s.Step(Pad.Light, Pad.L | Pad.Heavy); Run(s, 3); Assert.IsTrue(Did(s, Ev.Hit), "attacking");
        }

        [Test] public void ThrowsBeatParry() { var s = Arena("dot", "dot", 50); s.Step(Pad.Throw, 0); Assert.Greater(Until(s, z => z.P[1].St == St.Thrown, 0, Pad.L, 10), 0); }

        [Test] public void ProjectilesAndJumpInsCanBeParried()
        {
            var s = Arena("dot", "dot", 300); s.Step(Pad.Special, 0); Until(s, z => z.Shots.Count > 0);
            Until(s, z => z.P[1].X - z.Shots[0].X < 65); Assert.Greater(Until(s, z => Did(z, Ev.Parry), 0, Pad.L, 6), 0); Run(s, 1); Assert.AreEqual(0, s.Shots.Count); Assert.AreEqual(1000, s.P[1].Hp);
            Sim Jump(int tap) { var z = Arena("dot", "dot", 90); for (int i = 0; i < 80 && !Did(z, Ev.Hit) && !Did(z, Ev.Parry); i++) z.Step(i == 0 ? Pad.U : i == 28 ? Pad.Heavy : 0, i == tap ? Pad.L : 0); return z; }
            Assert.IsTrue(Did(Jump(-1), Ev.Hit)); Assert.IsTrue(Enumerable.Range(25, 40).Any(t => Did(Jump(t), Ev.Parry)));
        }

        [Test] public void HardCpuParriesSometimes()
        {
            int n = 0; for (int k = 1; k <= 10; k++) { var r = Rnd(k * 977); var s = new Sim("dot", "brick"); Cpu x = new Cpu(2, r), y = new Cpu(2, r); while (s.Phase != Phase.Match) { s.Step(x.Think(s, 0), y.Think(s, 1)); if (Did(s, Ev.Parry)) n++; } }
            Assert.That(n, Is.InRange(3, 80));
        }

        // The defender starts weaving so the hit lands on the given frame of the weave.
        static Sim Weave(string who, string id, int dir, int frame, double gap = 60)
        {
            var s = Arena(who, "dot", gap); int hit = s.Chars[0].Moves[id].Startup, start = Math.Max(0, frame - hit) + 1, press = start + hit - frame;
            for (int i = 1; i < start + hit; i++) s.Step(i == start ? Keys[id] : 0, i >= press ? Pad.Weave | dir : 0);
            return s;
        }

        [Test] public void DuckingAvoidsAllButLows([Values("5L", "5H", "6H", "4H", "2L", "2H")] string id)
        {
            bool low = id[0] == '2'; Assert.AreEqual(low, Did(Weave("dot", id, Pad.D, 5), Ev.Hit)); Assert.AreEqual(!low, Did(Weave("dot", id, Pad.U, 5), Ev.Hit), "hopping is the reverse");
        }

        [TestCase(1, false)] [TestCase(14, false)] [TestCase(20, true)]
        public void WeaveOnlyProtectsAtTheStart(int frame, bool hit) => Assert.AreEqual(hit, Did(Weave("dot", "5L", Pad.D, frame), Ev.Hit));

        [Test] public void WeaveProtectionLastsFourteenFrames([Values(Pad.U, Pad.D)] int dir)
        {
            var s = Arena("dot", "dot", 400);
            for (int f = 1; f <= 20; f++) { s.Step(Pad.Weave | dir, 0); Assert.AreEqual(St.Weave, s.P[0].St); Assert.AreEqual(f <= 14, s.P[0].Evades(dir == Pad.D ? Guard.Mid : Guard.Low), "frame " + f); }
            s.Step(0, 0); Assert.IsTrue(s.P[0].Free);
        }

        [Test] public void ThrowsCatchDucksButNotHops([Values(Pad.U, Pad.D)] int dir)
        {
            var s = Arena("dot", "dot", 50); s.Step(Pad.Throw, Pad.Weave | dir); bool caught = false; for (int i = 0; i < 8; i++) { s.Step(0, Pad.Weave | dir); caught |= s.P[1].St == St.Thrown; }
            Assert.AreEqual(dir == Pad.D, caught);
        }

        [Test] public void DuckGoesUnderProjectilesAndHopClearsStomp()
        {
            var s = Arena("dot", "dot", 300); s.Step(Pad.Special, 0); Until(s, z => z.Shots.Count > 0 && z.P[1].X - z.Shots[0].X < 60); Run(s, 40, 0, Pad.Weave | Pad.D); Assert.AreEqual(1000, s.P[1].Hp);
            s = Arena("brick", "dot", 300); s.Step(Keys["2S"], 0); Until(s, z => z.Shots.Count > 0 && z.P[1].X - z.Shots[0].X < 60); Run(s, 40, 0, Pad.Weave | Pad.U); Assert.AreEqual(1000, s.P[1].Hp);
        }

        [Test] public void OnePressOneWeaveAndNoJump()
        {
            var s = Arena("dot", "dot", 400); int weaves = 0; for (int i = 0; i < 80; i++) { s.Step(Pad.Weave | Pad.U, 0); if (s.P[0].St == St.Weave && s.P[0].F == 1) weaves++; Assert.IsFalse(s.P[0].Airborne); }
            Assert.AreEqual(1, weaves); Run(s, 10, Pad.U); Assert.IsFalse(s.P[0].Airborne, "letting go of the trigger first"); s.Step(0, 0); Run(s, 8, Pad.U); Assert.IsTrue(s.P[0].Airborne);
            s = Arena("dot", "dot", 400); s.Step(Pad.U, 0); s.Step(Pad.U | Pad.Weave, 0); Assert.AreEqual(St.Weave, s.P[0].St, "stick just before trigger");
        }

        [Test] public void CounterOutOfADuck()
        {
            var s = Arena("dot", "dot", 60); s.Step(Pad.Heavy, 0); Run(s, 5); s.Step(0, Pad.Weave | Pad.D); Run(s, 6); s.Step(0, Pad.Heavy); Assert.Greater(Until(s, z => Did(z, Ev.Hit), 0, 0, 20), 0);
            Assert.AreEqual(1000, s.P[1].Hp); Assert.Less(s.P[0].Hp, 1000);
        }

        [Test] public void MirroredInputsStayMirrored()
        {
            var s = Arena("vee", "vee", 260); var r = Rnd(7); int k = 0;
            for (int i = 0; i < 3000; i++)
            {
                if (i % 5 == 0) k = (int)(r() * 512) | (r() < 0.3 ? Pad.Weave : 0);
                s.Step(k, (k & ~3) | ((k & 1) << 1) | ((k & 2) >> 1));
                Assert.AreEqual(0, s.P[0].X + s.P[1].X, 1e-6, "frame " + i); Assert.AreEqual(s.P[0].Hp, s.P[1].Hp);
            }
        }

        static Sim Play(string a, string b, long seed, int la, int lb)
        {
            var r = Rnd(seed); var s = new Sim(a, b); Cpu x = new Cpu(la, r), y = new Cpu(lb, r);
            for (int n = 0; s.Phase != Phase.Match; n++)
            {
                Assert.Less(n, 60000); s.Step(x.Think(s, 0), y.Think(s, 1));
                foreach (var p in s.P) { Assert.LessOrEqual(Math.Abs(p.X), Sim.Wall); Assert.That(p.Y, Is.InRange(0, 420)); }
            }
            return s;
        }
        [Test] public void CpuMatchesFinishInBounds() { foreach (var a in Ids) foreach (var b in Ids) for (int s = 1; s <= 3; s++) Play(a, b, s * 7919, 1, 1); }
        [Test] public void HardBeatsEasy() => Assert.GreaterOrEqual(Enumerable.Range(1, 20).Count(s => Play("dot", "dot", s * 331, 2, 0).Winner == 0), 15);
        [Test] public void SameSeedSameMatch() { Sim a = Play("dot", "vee", 42, 1, 1), b = Play("dot", "vee", 42, 1, 1); Assert.AreEqual(a.Tick, b.Tick); Assert.AreEqual(a.P[0].X, b.P[0].X); Assert.AreEqual(a.Winner, b.Winner); }
    }
}
