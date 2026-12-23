using System;
using System.Collections.Generic;

namespace SquareUp
{
    /// <summary>CPU opponent. It only presses buttons, and only sees the player React frames late.</summary>
    public class Cpu
    {
        public static readonly string[] Levels = { "Easy", "Normal", "Hard" };

        struct Look { public St St; public Move Move; public int F; public double Y; }

        readonly int react, wait;
        readonly double block, punish, confirm, antiAir, tech, parry;
        readonly Queue<int> plan = new Queue<int>();
        readonly Queue<Look> seen = new Queue<Look>();
        readonly Func<double> rnd;
        string decided = "";

        public Cpu(int level, Func<double> random = null)
        {
            rnd = random ?? new Random().NextDouble;
            if (level <= 0) { react = 28; block = 0.35; punish = 0.25; confirm = 0.2; antiAir = 0.2; tech = 0.1; parry = 0; wait = 26; }
            else if (level == 1) { react = 19; block = 0.62; punish = 0.6; confirm = 0.6; antiAir = 0.5; tech = 0.35; parry = 0.08; wait = 12; }
            else { react = 13; block = 0.85; punish = 0.9; confirm = 0.92; antiAir = 0.8; tech = 0.6; parry = 0.2; wait = 4; }
        }

        bool Yes(double p) => rnd() < p;
        void Hold(int mask, int frames) { for (int i = 0; i < frames; i++) plan.Enqueue(mask); }
        void Tap(int dir, int button) { plan.Enqueue(dir | button); plan.Enqueue(dir | button); plan.Enqueue(dir); }
        // forward has to be a fresh press, timed to land just before the hit
        void Parry(int fwd, int hitIn) { Hold(0, Math.Max(1, hitIn - 3)); Hold(fwd, 4); }
        // slip the hit, then counter
        void Weave(int dir, int hitIn) { Hold(0, Math.Max(0, hitIn - 6)); Hold(Pad.Weave | dir, 2); Hold(0, 9); Tap(0, Pad.Heavy); }
        int Next() => plan.Count > 0 ? plan.Dequeue() : 0;

        public int Think(Sim s, int i)
        {
            Fighter me = s.P[i], o = s.P[1 - i];
            seen.Enqueue(new Look { St = o.St, Move = o.Move, F = o.F, Y = o.Y });
            if (seen.Count > react) seen.Dequeue();
            if (s.Phase != Phase.Fight) { plan.Clear(); return 0; }
            var v = seen.Peek(); var mv = v.Move;
            int fwd = o.X > me.X ? Pad.R : Pad.L, back = fwd ^ 3;
            double gap = Math.Abs(o.X - me.X), near = 125 * me.Char.Scale;
            string id = me.Char.Id;

            if (me.St == St.Thrown)
            {
                if (me.F == 5 && s.Stop == 0 && Yes(tech)) return Pad.Throw;
                plan.Clear(); return 0;
            }
            if ((me.St == St.Down && me.F == 4) || (me.St == St.Air && me.F == Sim.FlipFrom + 4)) // recover
            {
                plan.Clear(); if (!Yes(tech)) return 0;
                return Pad.Light | (Yes(0.4) ? back : Yes(0.3) ? fwd : 0);
            }
            if (me.St == St.Clash)
            {
                plan.Clear(); if (me.F != 3 || s.Stop > 0) return 0;
                double c = rnd(); return c < 0.4 ? Pad.Light : c < 0.7 ? Pad.Heavy : c < 0.85 ? Pad.Special : 0; // or wait, and block
            }
            if (me.St == St.Attack && me.Contact > 0) // hit confirm, one decision per connecting move
            {
                string key = me.Move.Id + me.ContactF + ":" + o.Combo;
                if (decided != key)
                {
                    decided = key; plan.Clear();
                    if (me.Contact == 2 && Yes(confirm))
                    {
                        if (me.Move.Id == "4H" && Yes(0.6)) Hold(Pad.U, 8);
                        else if (me.Move.Air && Yes(0.6)) Tap(0, Pad.Light);
                        else if (!me.Move.Air && o.St == St.Hit && Yes(me.Move.Heavy ? 0.6 : 0.2)) { Tap(fwd, Pad.Dash); Hold(0, 1); Tap(0, Pad.Light); }
                        else if (me.Move.Cancel.Contains("H")) Tap(0, Pad.Heavy);
                        else if (me.Move.Cancel != "") Tap(me.Move.Id == "4H" && id == "dot" ? Pad.D : 0, Pad.Special);
                    }
                    else if (me.Contact == 1 && me.Move.Heavy && Yes(confirm * 0.4)) Tap(Yes(0.5) ? back : fwd, Pad.Dash);
                }
            }
            if (plan.Count > 0) return plan.Dequeue();
            if (!me.Free && me.St != St.Jump && me.St != St.Block) return 0;
            bool juggling = o.St == St.Air && !o.Invulnerable && me.St != St.Block;
            if (me.St == St.Jump)
            {
                if (juggling && !me.AirUsed) { if (gap < 80 && o.Y - me.Y < 30 && o.Y - me.Y > -80 && Yes(confirm)) Tap(0, Yes(0.6) ? Pad.Light : Pad.Heavy); }
                else if (!me.AirUsed && me.Vy < -3 && gap < 130 && me.Y > 25) Tap(0, Pad.Heavy);
                else if (me.CanAirDash && me.F > 10 && gap > 150 && Yes(0.03)) Tap(fwd, Pad.Dash);
                else if (me.CanAirJump && me.F > 14 && Yes(0.015)) Tap(fwd, Pad.U);
                return Next();
            }

            if (juggling && me.Free && o.Vy < 0 && o.Y < 95 && o.Y > 20 && gap < 105 && Yes(confirm * 0.4)) { Tap(0, Yes(0.7) ? Pad.Light : Pad.Heavy); return Next(); }

            // defend against what was seen
            Projectile shot = null;
            foreach (var p in s.Shots) if (p.Owner != i && Math.Abs(p.X - me.X) < 130 && Math.Sign(p.Vx) == Math.Sign(me.X - p.X)) { shot = p; break; }
            if (shot != null && me.Free && Yes(parry)) { Parry(fwd, (int)((Math.Abs(shot.X - me.X) - shot.R - 24) / Math.Abs(shot.Vx))); return Next(); }
            if (shot != null && me.Free && Yes(block * 0.3)) { Tap(fwd, Pad.Dash); return Next(); } // dodge through it
            if (shot != null && Yes(block + 0.1)) { Hold(shot.Ground ? back | Pad.D : back, 12); return Next(); }
            bool swinging = mv != null && v.St == St.Attack;
            int hitIn = swinging ? mv.Startup - v.F - react : 0; // only slow moves leave time to react
            if (me.Free && hitIn > 1 && hitIn < 12 && mv.Grab == 0 && mv.Shot == null && gap < 210 && Yes(parry)) { Parry(fwd, hitIn); return Next(); }
            if (me.Free && me.Counters > 0 && hitIn > 1 && hitIn < 12 && mv.Shot == null && gap < 180 && Yes(parry * 1.5)) { Hold(0, Math.Max(1, hitIn - 5)); Hold(Pad.Weave, 2); Hold(0, Sim.TeleTotal + 2); Tap(0, Pad.Heavy); return Next(); }
            if (me.Free && hitIn > 1 && hitIn < 12 && mv.Shot == null && gap < 210 && Yes(parry * 0.6)) { Weave(mv.Guard == Guard.Low || mv.Grab > 0 ? Pad.U : Pad.D, hitIn); return Next(); }
            if (me.Free && swinging && v.F < mv.Startup && gap < 210 && Yes(block * 0.12)) { Tap(back, Pad.Dash); return Next(); }
            if (me.St == St.Block || (swinging && v.F < mv.Startup + mv.Active && gap < 210))
            {
                if (Yes(block)) { Hold(mv != null && mv.Guard == Guard.High ? back : back | Pad.D, 7); return Next(); }
                Hold(0, 6); return 0;
            }
            if (v.Y > 30 && gap < 130 && o.Y > 20 && Yes(antiAir))
            {
                if (id == "dot") Tap(Pad.D, Pad.Special); else Tap(back, Pad.Heavy);
                return Next();
            }
            if (((swinging && v.F >= mv.Startup + mv.Active) || (v.St == St.Land && o.Dur > 6)) && gap < near + 20 && Yes(punish)) { Tap(gap < 85 && Yes(0.4) ? back : 0, Pad.Heavy); return Next(); }

            // neutral game
            double r = rnd();
            if (gap > 260)
            {
                if (id == "dot" && r < 0.4) Tap(0, Pad.Special);
                else if (r < 0.55) Hold(fwd, 18);
                else if (r < 0.75) { Hold(fwd, 2); Hold(0, 1); Hold(fwd, 2); Hold(0, 14); }
                else if (r < 0.8) { Hold(fwd, 2); Hold(0, 1); Hold(fwd, 32); }
                else if (r < 0.87) Hold(fwd | Pad.U, 6);
                else Hold(id == "dot" ? back : 0, 12);
            }
            else if (gap > near)
            {
                if (r < 0.36) Hold(fwd, 9);
                else if (r < 0.5) Hold(back, 10);
                else if (r < 0.6) Hold(fwd | Pad.U, 6);
                else if (r < 0.72) Tap(0, Pad.Special);
                else if (r < 0.8) Tap(id == "brick" ? Pad.D : fwd, Pad.Special);
                else if (r < 0.88) Tap(Pad.D, Pad.Heavy);
                else Hold(0, 5);
            }
            else if (o.St == St.Down || o.St == St.Wake) Hold(r < 0.6 ? 0 : back, 8);
            else if (r < 0.26) Tap(0, Pad.Light);
            else if (r < 0.44) Tap(Pad.D, Pad.Light);
            else if (r < 0.55) Tap(0, Pad.Heavy);
            else if (r < 0.63) Tap(Pad.D, Pad.Heavy);
            else if (r < 0.69) Tap(fwd, Pad.Heavy);
            else if (r < 0.82)
            {
                if (gap >= 80) Hold(fwd, 6);
                else if (id == "brick" && Yes(0.3)) Tap(fwd, Pad.Special);
                else Tap(0, Pad.Throw);
            }
            else Hold(back | (Yes(0.5) ? Pad.D : 0), 14);
            Hold(0, (int)Math.Floor(rnd() * wait));
            return Next();
        }
    }
}
