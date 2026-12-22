using System;
using UnityEngine;

namespace SquareUp
{
    /// <summary>
    /// How one fighter is drawn, updated once per simulated frame. It only smooths the picture: hitboxes come
    /// from the sim, and an attack is always drawn exactly where it hits.
    ///
    /// When the state changes, the difference between the old and new pose is kept as an offset that springs
    /// back to zero, so nothing snaps and movement carries through.
    /// </summary>
    public class Motion
    {
        public double[] Pose { get; private set; }  // what to draw
        public float X, Y;
        public float Turn;                          // 1 faces right, -1 left, between while turning round
        public bool Jumped { get; private set; }     // moved without crossing the space between
        public float Spin;                          // whole-body roll, in radians
        public float Wind, Lift;                    // smoothed speed, for the headband

        readonly double[] off = new double[14], vel = new double[14], start = new double[14], speed = new double[14];
        double[] goal;
        St st; Move move; int f, face; bool low;
        double stride, slide;

        /// <summary>How fast each state settles: higher is snappier.</summary>
        static double Snap(St s)
        {
            switch (s)
            {
                case St.Hit: case St.Block: case St.Parry: return 0.9;
                case St.Weave: case St.Flip: case St.Rise: return 0.7;
                case St.Clash: return 1.3;
                case St.Down: return 0.5;
                case St.Air: case St.Land: case St.Dash: case St.BackDash: case St.AirDash: case St.Thrown: case St.Throwing: return 0.55;
                case St.Jump: case St.PreJump: return 0.45;
                case St.Win: return 0.25;
                default: return 0.38;
            }
        }

        public void Tick(Fighter p, int clock, bool frozen, bool corrected)
        {
            bool fresh = Pose == null || (p.St == St.Teleport && st == St.Teleport && f < Sim.TeleAppear && p.F >= Sim.TeleAppear) || Math.Abs(p.X - X) > 120; // first frame, or a new round
            Jumped = fresh;
            bool attack = p.St == St.Attack, changed = p.St != st || p.Move != move || p.F < f || p.Low != low
                || (p.St == St.Throwing && f < 20 && p.F >= 20); // the grab turns into a toss

            // sideways jumps: being grabbed, or an online correction
            if (fresh) slide = 0;
            else if (corrected) slide = X - (frozen ? p.X : p.PrevX);
            else if (p.St == St.Thrown && st != St.Thrown) slide = X - p.X;
            else if (!frozen) slide *= 0.7;
            if (Math.Abs(slide) < 0.05) slide = 0;
            X = (float)(p.X + slide); Y = (float)p.Y;

            if (fresh || (face != p.Face && Turn == 0)) Turn = p.Face;
            else if (!frozen || attack) Turn = Mathf.Clamp(Turn + p.Face * (attack ? 0.7f : 0.34f), -1, 1);
            if (!frozen) { Wind += ((float)Math.Abs(p.Vx) - Wind) * 0.2f; Lift += ((p.Airborne ? (float)p.Vy : 0) - Lift) * 0.2f; }

            if (!frozen || goal == null || changed || p.F != f) goal = Goal(p, clock, changed);
            if (fresh) { Array.Clear(off, 0, 14); Array.Clear(vel, 0, 14); Pose = (double[])goal.Clone(); }
            else if (changed)
            {
                for (int i = 0; i < 14; i++)
                {
                    off[i] = start[i] = Pose[i] - goal[i];
                    vel[i] = Math.Max(-8, Math.Min(8, speed[i] * 0.7)); // carry the old movement through
                }
                if (p.St == St.Land) foreach (int i in new[] { 1, 3, 5, 7, 9 }) vel[i] -= 5; // sink into the landing
            }

            // flips and rolls turn once, easing out
            float turnBy = p.St == St.Flip ? Ease(p.F / (float)Sim.FlipTotal) : p.St == St.Rise && Rolling(p) ? Ease((p.F - 2) / 11f) : 0;
            if (p.St == St.Rise && p.F <= 1) roll = Math.Sign(p.Vx) * p.Face; else if (p.St == St.Flip) roll = p.Vx * p.Face > 0 ? 1 : -1;
            Spin = -roll * turnBy * Mathf.PI * 2;
            double w = Snap(p.St), e = Math.Exp(-w), left = attack ? Math.Max(0, 1 - (double)p.F / p.Move.Startup) : 0;
            bool react = p.St == St.Hit || p.St == St.Block || p.St == St.Parry || p.St == St.Air || p.St == St.Clash; // recoil during the freeze too
            var next = new double[14];
            for (int i = 0; i < 14; i++)
            {
                if (attack) { off[i] = start[i] * left * left; vel[i] = 0; } // gone by the first active frame
                else if (!frozen || react)
                {
                    double a = vel[i] + w * off[i]; off[i] = (off[i] + a) * e; vel[i] = (vel[i] - w * a) * e;
                    if ((i == 11 || i == 13) && p.St == St.Land) { off[i] *= 0.4; vel[i] = 0; } // feet plant first, the body follows
                }
                next[i] = goal[i] + off[i];
                if ((i == 11 || i == 13) && !p.Airborne) next[i] = Math.Max(0, next[i]); // feet stay out of the floor
                speed[i] = next[i] - Pose[i];
            }
            Pose = next;
            st = p.St; move = p.Move; f = p.F; face = p.Face; low = p.Low;
        }

        int roll;
        bool Rolling(Fighter p) => p.F <= 1 ? p.Vx != 0 : roll != 0;
        static float Ease(float t) { t = Mathf.Clamp01(t); return t * (2 - t); }

        /// <summary>The sim's pose, plus the life it doesn't need to know about.</summary>
        double[] Goal(Fighter p, int clock, bool changed)
        {
            double at = p.F;
            if (p.St == St.Attack && p.Part == Part.Recovery) // ease back to rest
            {
                var m = p.Move; double u = (at - m.Startup - m.Active + 1) / (m.Recovery + 1), t = Math.Max(0, (u - 0.25) / 0.75);
                at = (0.25 + 0.75 * t * t * (3 - 2 * t)) * (m.Recovery + 1) - 1 + m.Startup + m.Active;
                if (u <= 0.25) at = p.F;
            }
            var q = (double[])p.PoseAt(at).Clone();
            if (p.St == St.WalkF || p.St == St.WalkB)
            {
                stride = changed && st != St.WalkF && st != St.WalkB ? 0 : stride + p.Vx * p.Face / (15 * p.Char.Scale);
                double c = Math.Cos(stride), n = Math.Sin(stride);
                q[10] = 26 * c; q[11] = 13 * Math.Max(0, -n); q[12] = -26 * c; q[13] = 13 * Math.Max(0, n);
                double dip = 1.5 * Math.Cos(stride * 2); // the body rises as the feet pass
                for (int i = 1; i < 10; i += 2) q[i] -= dip;
                q[6] -= 3 * c; q[8] += 3 * c;
            }
            else if (p.St == St.Sprint) // long, high strides with the arms pumping
            {
                stride = changed ? 0 : stride + p.Vx * p.Face / (25 * p.Char.Scale);
                double c = Math.Cos(stride), n = Math.Sin(stride), up = 4 * Math.Abs(n);
                q[10] = q[0] + 44 * c; q[11] = 30 * Math.Max(0, -n); q[12] = q[0] - 44 * c; q[13] = 30 * Math.Max(0, n);
                for (int i = 1; i < 10; i += 2) q[i] += up;
                q[6] -= 20 * c; q[7] += 8 * c; q[8] += 26 * c; q[9] -= 6 * c;
            }
            else if (p.St == St.Idle) View.Bob(q, clock / 11f + p.Index * 2, 1.8f);
            else if (p.St == St.Jump) // stretch, tuck at the top, reach for the floor
            {
                double v = Math.Max(-1, Math.Min(1, p.Vy / 13)), tuck = 1 - Math.Abs(v);
                q[11] += 9 * tuck - 7 * Math.Abs(v); q[13] += 9 * tuck - 9 * Math.Abs(v);
                q[7] -= 6 * v; q[9] -= 9 * v; q[12] -= 5 * v;
            }
            return q;
        }
    }
}
