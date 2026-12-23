using System.Collections.Generic;
using UnityEngine;

namespace SquareUp
{
    public static class Ink
    {
        static Color32 Hex(int v) => new Color32((byte)(v >> 16), (byte)(v >> 8), (byte)v, 255);
        public static readonly Color32 Dark = Hex(0x2b0d2e), Plum = Hex(0x4a1a4f), PlumLit = Hex(0x642a6a), Board = Hex(0x592260), Sun = Hex(0xffc21a), SunPale = Hex(0xffe48a), Paper = Hex(0xfff8e0), White = Hex(0xffffff),
            HillFar = Hex(0xffae14), HillNear = Hex(0xff9414), Fence = Hex(0xe8740c), Lab = Hex(0x1c0a20), Grid = Hex(0x40204a), Alarm = Hex(0xff3b1f),
            HitBox = Hex(0xff2f2f), HurtBox = Hex(0x3fe08f), ThrowBox = Hex(0xc65cff), PushBox = Hex(0xffd54a), ArmorBox = Hex(0xff9d2e), ParryBox = Hex(0x4cc9ff), WeaveBox = Hex(0xff8ad8),
            CueLow = Hex(0x3be88f), CueHigh = Hex(0xff6a1f), CueThrow = Hex(0xb65cff);
        public static readonly Color32[] Main = { Hex(0x1746e0), Hex(0xcf1150) }, Deep = { Hex(0x0c2c9c), Hex(0x8a0a3a) }, Light = { Hex(0x5f8bff), Hex(0xff5c8f) };
        public static Color32 Fade(Color32 c, float a) { c.a = (byte)(a * 255); return c; }
    }

    /// <summary>Draws the fight. Reads the simulation, never changes it.</summary>
    public class View
    {
        public const float H = 540, Floor = 428;

        class Ghost { public double[] Q; public float X, Y, Turn; public int Side, Age; public Shape Shape; public float K; }
        readonly List<Ghost> ghosts = new List<Ghost>();
        class Fx { public Event E; public int Age, Life; public float Turn; public bool Dust; }

        readonly List<Fx> fx = new List<Fx>();
        readonly int[] flash = new int[2];
        readonly List<Vector2>[] trail = { new List<Vector2>(), new List<Vector2>() };
        public readonly float[] Lag = { 1, 1 };
        int clock, rewinds; float width = 960;

        /// <summary>Everything that moves, as of one simulated frame. Fast displays draw a blend of the last two.</summary>
        class Snap
        {
            public readonly double[][] Pose = new double[2][];
            public readonly float[] X = new float[2], Y = new float[2], Turn = new float[2], Wind = new float[2], Lift = new float[2], Spin = new float[2];
            public readonly float?[] Shot = new float?[2];
            public float Cam, Zoom = 1, Shake;
        }
        Snap was = new Snap(), now = new Snap();
        Motion[] body = { new Motion(), new Motion() };

        public void Reset()
        {
            fx.Clear(); ghosts.Clear(); was = now = new Snap(); body = new[] { new Motion(), new Motion() };
            for (int i = 0; i < 2; i++) { flash[i] = 0; trail[i].Clear(); Lag[i] = 1; }
        }

        /// <summary>Call once per simulated frame.</summary>
        public void Tick(Sim s, List<Event> events, int corrections = 0)
        {
            clock++;
            bool corrected = corrections != rewinds; rewinds = corrections;
            was = now; now = new Snap { Cam = was.Cam, Zoom = was.Zoom, Shake = was.Shake * 0.8f };
            foreach (var e in events)
            {
                switch (e.Type)
                {
                    case Ev.Hit: case Ev.Block: case Ev.Parry: case Ev.Armor: case Ev.Clash: case Ev.Tech: case Ev.Recover: case Ev.Vanish: case Ev.Appear: case Ev.Shoot: case Ev.AirJump: case Ev.Cancel:
                        fx.Add(new Fx { E = e, Life = e.Type == Ev.Hit ? 13 : e.Type == Ev.Parry || e.Type == Ev.Clash || e.Type == Ev.Vanish || e.Type == Ev.Appear ? 18 : 10, Turn = Random.value * 6 }); break;
                    case Ev.Thud: case Ev.Land: case Ev.Stomp: case Ev.Jump: case Ev.Dash:
                        if (e.Type == Ev.Dash && e.Y > 0) break;
                        fx.Add(new Fx { E = e, Life = 14, Dust = true }); break;
                }
                if (e.Type == Ev.Parry) flash[(e.Dir > 0) == (s.P[0].X < s.P[1].X) ? 1 : 0] = 4;
                if (e.Type == Ev.Hit) { now.Shake = e.Pow * 2.4f; if (e.Dir != 0) flash[(e.Dir > 0) == (s.P[0].X < s.P[1].X) ? 1 : 0] = 4; }
                if (e.Type == Ev.Clash) now.Shake = 1 + e.Pow * 2;
                if (e.Type == Ev.Thud) now.Shake = 4;
            }
            fx.RemoveAll(f => ++f.Age >= f.Life);
            if (s.Stop == 0) ghosts.RemoveAll(h => ++h.Age >= 10);

            for (int i = 0; i < 2; i++)
            {
                var p = s.P[i];
                float k = (float)p.Char.Scale; var m = body[i];
                m.Tick(p, clock, s.Stop > 0, corrected);
                var q = m.Pose;
                now.Pose[i] = q; now.X[i] = m.X; now.Y[i] = m.Y; now.Turn[i] = m.Turn; now.Wind[i] = m.Wind; now.Lift[i] = m.Lift; now.Spin[i] = m.Spin;
                if (Mathf.Abs(was.Spin[i] - m.Spin) > 3) was.Spin[i] = m.Spin; // a finished turn is no turn
                if (was.Pose[i] == null || m.Jumped) { was.Pose[i] = q; was.X[i] = m.X; was.Y[i] = m.Y; was.Turn[i] = m.Turn; was.Wind[i] = m.Wind; was.Lift[i] = m.Lift; }

                if ((p.Dodging || p.Weaving) && p.F % 2 == 1 && s.Stop == 0) ghosts.Add(new Ghost { Q = q, X = m.X, Y = m.Y, Turn = m.Turn, Side = i, Shape = p.Char.Shape, K = k });

                var t = trail[i];
                if (p.St == St.Attack && p.Move.Grab == 0 && p.Move.Shot == null && p.F >= p.Move.Startup - 2 && p.F <= p.Move.Startup + p.Move.Active)
                {
                    t.Add(new Vector2((float)p.X + p.Face * (float)q[p.Move.Limb] * k, (float)p.Y + (float)q[p.Move.Limb + 1] * k));
                    if (t.Count > 6) t.RemoveAt(0);
                }
                else if (s.Stop == 0) t.RemoveRange(0, Mathf.Min(2, t.Count));

                float h = (float)p.Hp / p.Char.Hp;
                if (h > Lag[i]) Lag[i] = h; else if (p.Combo == 0 || p.St == St.Down) Lag[i] += (h - Lag[i]) * 0.12f;
                if (flash[i] > 0) flash[i]--;
            }
            foreach (var o in s.Shots) now.Shot[o.Owner] = (float)o.X;
            Camera(s);
        }
        /// <summary>Call instead of Tick when the fight stood still for a frame.</summary>
        public void Hold() => was = now;

        void Camera(Sim s)
        {
            float ax = now.X[0], bx = now.X[1], lim = Mathf.Max(0, (float)Sim.Wall + 45 - width / 2), edge = width / 2 - 40;
            float cam = now.Cam + (Mathf.Clamp((ax + bx) / 2, -lim, lim) - now.Cam) * 0.2f;
            cam = Mathf.Clamp(cam, Mathf.Max(ax, bx) - edge, Mathf.Min(ax, bx) + edge); // both fighters stay in view
            now.Cam = Mathf.Clamp(cam, -lim, lim);
            // zoom out just enough to keep the highest head below the health bars, then drift back
            float Top(Fighter p) => (float)(p.Y + 190 * p.Char.Scale);
            float want = Mathf.Clamp((Floor - 46) / Mathf.Max(Top(s.P[0]), Top(s.P[1])), 0.75f, 1);
            now.Zoom += (want - now.Zoom) * (want < now.Zoom ? 0.35f : 0.1f);
        }

        internal static void Bob(double[] q, float t, float size) { double b = System.Math.Sin(t) * size; for (int j = 1; j < 10; j += 2) q[j] += b; }

        /// <summary>blend: how far to draw between the last two frames, 1 being the latest.</summary>
        public void Draw(Shapes g, Sim s, float W, bool lab, float blend)
        {
            width = W;
            if (lab) blend = 1; // the hitbox view shows exact frames
            float Mid(float a, float b) => a + (b - a) * blend;
            float time = clock - 1 + blend, zoom = Mid(was.Zoom, now.Zoom), camX = Mid(was.Cam, now.Cam), shake = Mid(was.Shake, now.Shake);
            Fighter A = s.P[0], B = s.P[1];
            float sx = shake > 0.4f ? Mathf.Sin(time * 2.1f) * shake : 0;
            float X(double x) => (float)x - camX + W / 2 + sx;
            float Y(double y) => Floor - (float)y;
            float[] px = new float[2], py = new float[2];
            for (int i = 0; i < 2; i++)
            {
                bool exact = lab || now.Pose[i] == null;
                px[i] = exact ? (float)s.P[i].X : Mid(was.X[i], now.X[i]); py[i] = exact ? (float)s.P[i].Y : Mid(was.Y[i], now.Y[i]);
            }

            g.Save(); g.Translate(W / 2, Floor); g.Scale(zoom, zoom); g.Translate(-W / 2, -Floor);

            Stage(g, W, lab, X);
            int front = B.St != St.Attack && B.St != St.Throwing || A.St == St.Attack || A.St == St.Throwing ? 0 : 1; // attacker in front
            for (int j = 0; j < 2; j++)
            {
                var p = s.P[j]; if (!lab && Solid(p) == 0) continue;
                g.Ellipse(X(px[j]), Floor + 9, Mathf.Max(16, 44 * (float)p.Char.Scale - py[j] * 0.1f), 6, Ink.Fade(Ink.Lab, 0.4f));
            }
            if (!lab) foreach (var h in ghosts) // afterimages while a dash can't be hit
            {
                g.Alpha = 0.32f * (1 - (h.Age - 1 + blend) / 10f);
                Body(g, h.Q, h.Shape, h.Side, X(h.X), Y(h.Y), h.Turn, h.K, 0, 0, 0, true, false);
            }
            g.Alpha = 1;
            for (int j = 0; j < 2; j++)
            {
                int i = j == 0 ? 1 - front : front; var p = s.P[i]; var t = trail[i];
                if (!lab) Swoosh(g, t, blend, X, Y, p.St == St.Attack ? Cue(p.Move.Guard) : Ink.White);
                float solid = lab ? 1 : Solid(p); if (solid == 0) continue;
                g.Alpha = solid;
                float buzz = s.Stop > 0 && (p.St == St.Hit || p.St == St.Air) ? (s.Stop % 2 == 0 ? -3 : 3) : 0;
                bool white = (flash[i] > 0 && !lab) || solid < 1 || (p.Armored && clock % 6 < 3), sore = p.St == St.Hit || p.St == St.Air || p.St == St.Down || p.St == St.Thrown;
                if (lab || now.Pose[i] == null) Body(g, p.GetPose(), p.Char.Shape, i, X(p.X) + buzz, Y(p.Y), p.Face, (float)p.Char.Scale, time + i * 70, (float)System.Math.Abs(p.Vx), 0, white, sore);
                else Body(g, Pose.Mix(was.Pose[i], now.Pose[i], blend), p.Char.Shape, i, X(px[i]) + buzz, Y(py[i]), Mid(was.Turn[i], now.Turn[i]), (float)p.Char.Scale, time + i * 70,
                    Mid(was.Wind[i], now.Wind[i]), Mid(was.Lift[i], now.Lift[i]), white, sore, Mid(was.Spin[i], now.Spin[i]));
                g.Alpha = 1;
                Telegraph(g, p, lab || now.Pose[i] == null ? p.GetPose() : Pose.Mix(was.Pose[i], now.Pose[i], blend), X(px[i]), Y(py[i]), lab ? p.Face : Mid(was.Turn[i], now.Turn[i]), blend);
            }
            foreach (var o in s.Shots) { float to = (float)o.X, from = was.Shot[o.Owner] ?? to; Shot(g, o, X(Mathf.Abs(to - from) < 40 ? Mid(from, to) : to), Y(o.Y)); }
            foreach (var f in fx) Effect(g, f, (f.Age - 1 + blend) / f.Life, X(f.E.X), Y(f.E.Y), lab);
            if (lab) DrawBoxes(g, s, X, Y);
            g.Restore();
        }

        /// <summary>How to defend: white either way, green crouching, orange standing, violet can't be blocked.</summary>
        public static Color32 Cue(Guard g) => g == Guard.Low ? Ink.CueLow : g == Guard.High ? Ink.CueHigh : g == Guard.Throw ? Ink.CueThrow : Ink.White;

        /// <summary>A glow on the fist or foot that is about to hit, with a ring that closes as it lands.</summary>
        static void Telegraph(Shapes g, Fighter p, double[] q, float x, float y, float turn, float blend)
        {
            if (p.St != St.Attack || p.Part == Part.Recovery || p.Contact > 0) return;
            var m = p.Move; float k = (float)p.Char.Scale, t = Mathf.Clamp01((p.F - 1 + blend) / m.Startup);
            float tx = x + turn * (float)q[m.Limb] * k, ty = y - ((float)q[m.Limb + 1] + (m.Limb == Pose.FootF ? 4 : 0)) * k, r = (11 + 5 * t) * k;
            var c = Cue(m.Guard);
            g.Circle(tx, ty, r + 3, Ink.Dark); g.Circle(tx, ty, r, c); g.Circle(tx, ty, r * 0.45f, m.Guard == Guard.Mid ? Ink.PushBox : Ink.White);
            if (t >= 1 || (!m.Heavy && !m.Special && m.Grab == 0)) return;
            float ring = r + 4 + 34 * (1 - t);
            g.Ring(tx, ty, ring, 7, Ink.Fade(Ink.Dark, 0.35f + 0.5f * t)); g.Ring(tx, ty, ring, 3.5f, Ink.Fade(c, 0.4f + 0.6f * t));
        }

        /// <summary>How visible a fighter is: a teleport blinks out, then back in.</summary>
        static float Solid(Fighter p) => p.St != St.Teleport ? 1 : p.F < Sim.TeleAppear ? (p.F < 2 ? 0.6f : 0) : Mathf.Min(1, 0.4f + (p.F - Sim.TeleAppear) * 0.3f);

        /// <summary>The body breaking up into streaks, or pulling back together.</summary>
        static void Streaks(Shapes g, float x, float y, float u, int side, bool appear)
        {
            float v = appear ? 1 - u : u;
            for (int n = 0; n < 11; n++)
            {
                float d = n % 2 == 0 ? 1 : -1, wide = (26 + n * 37 % 23) * (1 - u) + 4, at = x + d * (6 + 70 * v * v * (0.6f + n * 13 % 7 / 10f)), h = y - 10 - n * 16;
                g.Rect(at - wide - 2, h - 4, wide * 2 + 4, 8 * (1 - u) + 2, Ink.Fade(Ink.Dark, 0.8f * (1 - u)));
                g.Rect(at - wide, h - 2, wide * 2, 5 * (1 - u) + 1, Ink.Fade(n % 3 == 0 ? Ink.White : Ink.Light[side], 1 - u));
            }
        }

        readonly List<Vector2> curve = new List<Vector2>();
        /// <summary>The sweep behind a strike, rounded off between frames.</summary>
        void Swoosh(Shapes g, List<Vector2> t, float blend, System.Func<double, float> X, System.Func<double, float> Y, Color32 color)
        {
            if (t.Count < 2) return;
            curve.Clear(); const int cuts = 5;
            void Add(Vector2 v) // skipping repeats, from a limb held still
            {
                var at = new Vector2(X(v.x), Y(v.y));
                if (curve.Count == 0 || (at - curve[curve.Count - 1]).magnitude > 0.5f) curve.Add(at);
            }
            for (int n = 0; n + 1 < t.Count; n++)
            {
                Vector2 a = t[Mathf.Max(0, n - 1)], b = t[n], c = t[n + 1], d = t[Mathf.Min(t.Count - 1, n + 2)];
                float end = n + 2 == t.Count ? blend : 1;
                for (int i = 0; i < cuts; i++)
                {
                    float u = end * i / cuts, u2 = u * u, u3 = u2 * u;
                    var v = (b * 2 + (c - a) * u + (a * 2 - b * 5 + c * 4 - d) * u2 + (b * 3 - a - c * 3 + d) * u3) * 0.5f;
                    Add(v);
                }
                if (n + 2 == t.Count) Add(b + (c - b) * end);
            }
            g.Ribbon(curve, 12, 34, Ink.Fade(Ink.Dark, 0.3f)); g.Ribbon(curve, 8, 27, Ink.Fade(color, 0.9f));
        }

        static void Stage(Shapes g, float W, bool lab, System.Func<double, float> X)
        {
            float cam = W / 2 - X(0);
            if (lab)
            {
                g.Rect(-200, -300, W + 400, H + 400, Ink.Lab);
                for (int x = -700; x <= 700; x += 50) g.Rect(X(x), -300, 1, Floor + 300, Ink.Grid);
                for (float y = Floor; y > -300; y -= 50) g.Rect(-200, y, W + 400, 1, Ink.Grid);
                g.Rect(-200, Floor, W + 400, 250, Ink.Plum);
            }
            else
            {
                g.Rect(-200, -300, W + 400, H + 400, Ink.Sun);
                g.Circle(W / 2 - cam * 0.08f, 262, 178, Ink.SunPale);
                g.Hill(W, Floor, 330, 34, 150, cam * 0.15f + 90, Ink.HillFar);
                g.Hill(W, Floor, 380, 22, 95, cam * 0.35f + 400, Ink.HillNear);
                for (int x = -1080; x <= 1080; x += 90) g.Rect(x - cam * 0.7f + W / 2 - 5, 378, 10, 50, Ink.Fence);
                g.Rect(-200, 390, W + 400, 8, Ink.Fence);
                g.Rect(-200, Floor, W + 400, 250, Ink.Plum);
                for (int x = -960; x < 960; x += 160)
                {
                    float a = X(x), b = X(x + 80);
                    g.Path(); g.To(a, Floor); g.To(b, Floor); g.To((b - W / 2) * 1.47f + W / 2, H + 38); g.To((a - W / 2) * 1.47f + W / 2, H + 38); g.Fill(Ink.Board);
                }
                g.Rect(-200, Floor, W + 400, 7, Ink.PlumLit);
            }
            if (lab) { g.Rect(X(-Sim.Wall) - 2, 0, 2, Floor, Ink.PushBox); g.Rect(X(Sim.Wall), 0, 2, Floor, Ink.PushBox); }
        }

        static void Shot(Shapes g, Projectile o, float x, float y)
        {
            float d = o.Vx > 0 ? 1 : -1, r = (float)o.R;
            if (o.Ground)
            {
                for (int n = 0; n < 3; n++) { float w = x - d * n * 16; g.Path(); g.To(w - 10, Floor + 2); g.To(w + d * 8, Floor - 34 + n * 9); g.To(w + 10, Floor + 2); g.Fill(Ink.Light[o.Owner]); }
                return;
            }
            for (int n = 3; n > 0; n--) g.Circle(x - d * n * 13, y, r - n * 3, Ink.Fade(Ink.Light[o.Owner], 0.2f * (4 - n)));
            g.Circle(x, y, r, Ink.Main[o.Owner]); g.Circle(x, y, r * 0.55f, Ink.White);
        }

        static void Effect(Shapes g, Fx f, float u, float x, float y, bool lab)
        {
            float size = 16 + f.E.Pow * 13;
            if (f.Dust)
            {
                foreach (int d in new[] { -1, 1 }) g.Circle(x + d * (12 + u * 34 * f.E.Pow), Floor - 2 - u * 8, (5 + 4 * f.E.Pow) * (1 - u * 0.5f), Ink.Fade(Ink.Paper, 0.7f * (1 - u)));
            }
            else if (f.E.Type == Ev.Hit)
            {
                if (lab) return; // keep the boxes readable
                g.Alpha = 1 - u * u;
                g.Burst(x, y, 8, size * 0.42f * (1 + u), size * (0.9f + u * 0.9f) + 5, f.Turn, f.E.Counter ? Ink.Alarm : Ink.Dark);
                g.Burst(x, y, 8, size * 0.36f * (1 - u), size * (0.9f + u * 0.5f) * (1 - u * 0.6f), f.Turn, Ink.White);
                g.Alpha = 1;
            }
            else if (f.E.Type == Ev.Vanish || f.E.Type == Ev.Appear) Streaks(g, x, y, u, f.E.Dir, f.E.Type == Ev.Appear);
            else if (f.E.Type == Ev.Clash)
            {
                g.Ring(x, y, size * (0.6f + 1.4f * Mathf.Sqrt(u)), 8 * (1 - u) + 1, Ink.Fade(Ink.White, 1 - u));
                if (lab) return;
                g.Burst(x, y, 6, size * 0.4f * (1 - u), size * 1.8f * (1 - u * 0.7f), f.Turn, Ink.Fade(Ink.Dark, 1 - u));
                g.Burst(x, y, 6, size * 0.3f * (1 - u), size * 1.45f * (1 - u), f.Turn, Ink.White);
            }
            else if (f.E.Type == Ev.Parry)
            {
                g.Ring(x, y, 20 + 70 * Mathf.Sqrt(u), 9 * (1 - u) + 1, Ink.Fade(Ink.Main[0], 1 - u));
                g.Ring(x, y, 12 + 52 * Mathf.Sqrt(u), 7 * (1 - u) + 1, Ink.Fade(Ink.White, 1 - u));
                if (!lab) g.Burst(x, y, 4, 9 * (1 - u), 46 * (1 - u), 0, Ink.White);
            }
            else g.Ring(x, y, size * (0.5f + u), 7 * (1 - u) + 1, Ink.Fade(f.E.Type == Ev.Armor ? Ink.Alarm : Ink.White, 1 - u));
        }

        static void DrawBoxes(Shapes g, Sim s, System.Func<double, float> X, System.Func<double, float> Y)
        {
            void One(Box b, Color32 c, float fill)
            {
                float x = X(b.X0), y = Y(b.Y1), w = (float)(b.X1 - b.X0), h = (float)(b.Y1 - b.Y0);
                g.Rect(x, y, w, h, Ink.Fade(c, fill)); g.Frame(x, y, w, h, 2, c);
            }
            var B = new[] { s.P[0].GetBoxes(), s.P[1].GetBoxes() };
            foreach (var b in B)
            {
                One(b.Push, Ink.PushBox, 0);
                foreach (var h in b.Hurt) One(h, b.Invulnerable ? Ink.White : b.Armored ? Ink.ArmorBox : b.Parrying ? Ink.ParryBox : b.Weaving ? Ink.WeaveBox : Ink.HurtBox, b.Invulnerable ? 0.06f : 0.19f);
            }
            foreach (var b in B) { if (b.Hit.HasValue) One(b.Hit.Value, Ink.HitBox, 0.5f); if (b.Grab.HasValue) One(b.Grab.Value, Ink.ThrowBox, 0.45f); }
            foreach (var o in s.Shots) One(o.Box, Ink.HitBox, 0.4f);
        }

        /* ---------- the characters ---------- */
        static void Limb(Shapes g, float ax, float ay, float bx, float by, float len, float bend, float w, Color32 c)
        {
            float dx = bx - ax, dy = by - ay, d = Mathf.Max(1, Mathf.Sqrt(dx * dx + dy * dy)), h = Mathf.Sqrt(Mathf.Max(0, len * len - d * d / 4)) * bend;
            float mx = (ax + bx) / 2 + dy / d * h, my = (ay + by) / 2 - dx / d * h;
            g.Line(ax, ay, mx, my, w, c); g.Line(mx, my, bx, by, w, c);
        }
        static void Foot(Shapes g, float x, float y, float hx, float hy, Color32 c)
        {
            g.Save(); g.Translate(x, y + (y < 2 ? 7 : 0));
            if (y > 24) g.Rotate(Mathf.Atan2(y - hy, x - hx) + 1.2f); // follows the leg once off the floor
            g.RoundRect(-10, -7, 25, 14, 7, c); g.Restore();
        }

        public static void Body(Shapes g, double[] pose, Shape shape, int side, float x, float y, float turn, float k, float t, float wind, float lift, bool white, bool sore, float spin = 0)
        {
            float Q(int i) => (float)pose[i];
            Color32 main = white ? Ink.White : Ink.Main[side], deep = white ? Ink.White : Ink.Deep[side], lite = white ? Ink.White : Ink.Light[side], pale = white ? Ink.White : Ink.Paper;
            float hx = Q(0), hy = Q(1), cx = Q(2), cy = Q(3), ex = Q(4), ey = Q(5);
            float w = shape == Shape.Square ? 19 : shape == Shape.Triangle ? 13 : 15;
            g.Save(); g.Translate(x, y); g.Scale((turn < 0 ? -1 : 1) * Mathf.Max(0.35f, Mathf.Abs(turn)) * k, -k); // narrows while turning round
            if (spin != 0) { g.Translate(hx + 8, hy + 12); g.Rotate(spin); g.Translate(-hx - 8, -hy - 12); }

            Limb(g, cx - 4, cy, Q(8), Q(9), 37, 1, w, deep); g.Circle(Q(8), Q(9), 11, deep);
            Limb(g, hx - 4, hy, Q(12), Q(13), 45, -1, w + 2, deep); Foot(g, Q(12), Q(13), hx, hy, deep);

            // the torso echoes the head
            float a = Mathf.Atan2(cy - hy, cx - hx), L = Mathf.Sqrt((cx - hx) * (cx - hx) + (cy - hy) * (cy - hy));
            float belt = shape == Shape.Triangle ? 10 : shape == Shape.Square ? 23 : 18;
            g.Save(); g.Translate(hx, hy); g.Rotate(a);
            if (shape == Shape.Circle) g.RoundRect(-13, -18, L + 27, 36, 18, main);
            else if (shape == Shape.Square) g.RoundRect(-10, -23, L + 22, 46, 5, main);
            else { g.Path(); g.To(-12, -8); g.To(L + 12, -25); g.To(L + 12, 25); g.To(-12, 8); g.Fill(main); }
            g.Rect(-4, -belt, 7, belt * 2, pale); g.Restore();

            // headband tails
            float gust = wind;
            for (int n = 0; n < 2; n++)
            {
                float wave = Mathf.Sin(t / 9 + n * 1.4f) * 5;
                g.Curve(ex - 18, ey + 8, ex - 32, ey + 10 + wave - n * 6 - lift * 0.6f, ex - 46 - gust * 1.5f, ey - 4 - n * 11 - wave + gust * 2 - lift * 1.8f, 6, pale);
            }

            g.Save(); g.Translate(ex, ey); g.Rotate(Mathf.Clamp(a - Mathf.PI / 2, -1.6f, 1.6f) * 0.6f);
            bool tri = shape == Shape.Triangle;
            if (shape == Shape.Circle) g.Circle(0, 0, 24, main);
            else if (shape == Shape.Square) g.RoundRect(-23, -22, 46, 45, 5, main);
            else
            {
                g.Line(-25, 20, 28, 20, 6, main); g.Line(28, 20, 2, -25, 6, main); g.Line(2, -25, -25, 20, 6, main);
                g.Path(); g.To(-25, 20); g.To(28, 20); g.To(2, -25); g.Fill(main);
            }
            float band = tri ? 25 : 23; g.Rect(-band, 8, band * 2, 6, pale);
            if (!white)
            {
                bool shut = sore || t % 190 < 6; float eye = tri ? 3 : 4, step = tri ? 10 : 11, up = tri ? 0 : -3;
                for (int n = 0; n < 2; n++)
                {
                    g.Ellipse(eye + n * step, up, 4, shut ? 1.3f : 6, Ink.White);
                    if (!shut) g.Circle(eye + 1.5f + n * step, up - 0.5f, 2.3f, Ink.Dark);
                }
            }
            g.Restore();

            Limb(g, hx + 4, hy, Q(10), Q(11), 45, -1, w + 2, main); Foot(g, Q(10), Q(11), hx, hy, main);
            Limb(g, cx + 4, cy, Q(6), Q(7), 37, 1, w, lite); g.Circle(Q(6), Q(7), 11, pale);
            g.Restore();
        }

        /// <summary>A fighter standing in front of the sun, for the menu.</summary>
        public static void Portrait(Shapes g, Character c, int side, float x, float floor, float k, float t)
        {
            g.Circle(x, floor - 96 * k, 108 * k, Ink.SunPale);
            g.Ellipse(x, floor + 4, 62 * k, 8, Ink.Dark);
            var q = (double[])Pose.Idle.Clone(); Bob(q, t / 11 + side * 2, 2);
            Body(g, q, c.Shape, side, x + (side == 0 ? -8 : 8) * k, floor, side == 0 ? 1 : -1, k * (float)c.Scale, t + side * 70, 0, 0, false, false);
        }
    }
}
