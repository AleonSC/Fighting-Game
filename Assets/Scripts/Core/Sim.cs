using System;
using System.Collections.Generic;

namespace SquareUp
{
    public enum St { Idle, WalkF, WalkB, Crouch, PreJump, Jump, Dash, BackDash, AirDash, Weave, Attack, Hit, Block, Parry, Air, Down, Wake, Land, Throwing, Thrown, Win, Flip, Rise, Clash, Teleport, Sprint }
    public enum Part { None, Startup, Active, Recovery }
    public enum Phase { Intro, Fight, Over, Match }
    public enum Ev { Swing, Hit, Block, Parry, Armor, Shoot, Stomp, Clash, Tech, Grab, Jump, AirJump, Dash, Land, Thud, Go, Ko, Match, Recover, Vanish, Appear, Cancel }

    public struct Event { public Ev Type; public double X, Y; public int Pow, Dir; public bool Counter; }

    /// <summary>World-space box, y up.</summary>
    public struct Box
    {
        public double X0, Y0, X1, Y1;
        public Box(double x0, double y0, double x1, double y1) { X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; }
        public bool Overlaps(Box b) => X0 < b.X1 && b.X0 < X1 && Y0 < b.Y1 && b.Y0 < Y1;
    }

    public class Boxes
    {
        public readonly List<Box> Hurt = new List<Box>(5);
        public Box? Hit, Grab;
        public Box Push;
        public bool Invulnerable, Armored, Parrying, Weaving;
    }

    /// <summary>FNV-1a. Positions count to 1/1024 px.</summary>
    public class Hash
    {
        uint h = 2166136261;
        public int Value => unchecked((int)h);
        public void Add(int v) { unchecked { for (int i = 0; i < 4; i++) { h = (h ^ (byte)(v >> (i * 8))) * 16777619; } } }
        public void Add(double v) => Add((int)Math.Round(v * 1024));
        public void Add(bool v) => Add(v ? 1 : 0);
    }

    /// <summary>A saved moment of a fight.</summary>
    public class SimState
    {
        internal Fighter A, B; internal Projectile[] Shots;
        internal int Won0, Won1, Round, Tick, Stop, Time, PhaseT, Last, Winner; internal Phase Phase; internal string Reason; internal bool Ready0, Ready1; internal int ClashCount;
        public int Hash()
        {
            var h = new Hash();
            foreach (var v in new[] { Won0, Won1, Round, Tick, Stop, Time, PhaseT, Last, (int)Phase, Shots.Length, ClashCount }) h.Add(v);
            A.AddTo(h); B.AddTo(h);
            foreach (var s in Shots) { h.Add(s.Owner); h.Add(s.X); h.Add(s.Y); h.Add(s.Life); }
            return h.Value;
        }
    }

    public class Projectile { public Projectile Copy() => (Projectile)MemberwiseClone(); public int Owner; public Move Move; public double X, Y, Vx, R; public int Life; public bool Ground; public Box Box => new Box(X - R, Y - R, X + R, Y + R); }

    public class Fighter
    {
        public Character Char;
        public int Index;
        public double X, Y, Vx, Vy, Push, PrevX;
        public int Face, F, Contact, ContactF, Stun, Dur, Hp, Juggle, Combo, ComboDamage, LandRec, ThrowSafe;
        public St St = St.Idle;
        public Move Move, ThrownBy;
        public bool CanAirJump, CanAirDash; // one of each per jump
        public bool Low, Knocked, AirUsed, ArmorUsed, PushMelee;
        public int Held, PrevHeld;
        // input buffer and double tap
        internal int BufBtn, BufDirs, BufT, TapDir, TapT, DashReq, DashT;
        internal int WeaveReq, WeaveT; internal bool UpUsed; // UpUsed: this press of up was a weave, so it can't also jump
        internal int ParryT, ParryDir, ParryWait; // frames left in the window, the way it faces, frames until another can open

        public int Meter;                      // counters, in frames: Sim.Stock buys one teleport
        public int Counters => Meter / Sim.Stock;
        internal int TeleT, TeleWait, Daze;    // teleport window, frames until another try, frames an attacker is left standing
        public int Rush { get; internal set; } // this dash cut an attack short: it can attack after this many frames, but dodges nothing
        internal int Rushed;                   // dash cancels used against this fighter in the current combo
        internal bool Chase;                   // this jump follows a launched opponent
        internal int RunDir;                   // still holding the second tap of a double tap this way
        internal int Pick, Duel; // the strength chosen in a clash, and the one now being swung
        public bool Dueling => Duel > 0;

        public bool Airborne => Y > 0 || St == St.Jump || St == St.Flip || St == St.AirDash || St == St.Air;
        public bool Free => St == St.Idle || St == St.WalkF || St == St.WalkB || St == St.Crouch || St == St.Parry;
        /// <summary>Able to block or parry.</summary>
        public bool Guarding => !Airborne && (Free || (St == St.Land && Dur <= 4));
        public bool TeleportReady => TeleT > 0 && Counters > 0 && (Guarding || St == St.Jump || St == St.Sprint);
        public bool Parrying => ParryT > 0 && Guarding;
        public double HalfWidth => 24 * Char.Scale;
        internal int Toward => Face > 0 ? Pad.R : Pad.L;
        internal int Away => Face > 0 ? Pad.L : Pad.R;

        internal Fighter Copy() => (Fighter)MemberwiseClone();
        internal void AddTo(Hash h)
        {
            h.Add(X); h.Add(Y); h.Add(Vx); h.Add(Vy); h.Add(Push);
            foreach (var v in new[] { Face, F, Contact, ContactF, Stun, Dur, Hp, Juggle, Combo, LandRec, ThrowSafe, (int)St, Held, BufBtn, BufT, DashReq, TapT, ParryT, ParryDir, ParryWait, WeaveReq, WeaveT, Pick, Duel, Meter, TeleT, TeleWait, Daze, RunDir, Rush, Rushed }) h.Add(v);
            h.Add(Low); h.Add(Knocked); h.Add(AirUsed); h.Add(CanAirJump); h.Add(CanAirDash); h.Add(UpUsed); h.Add(Chase);
        }
        // Snapping to a fine grid each frame keeps different processors in step online.
        internal void Snap() { X = Sim.Grid(X); Y = Sim.Grid(Y); Vx = Sim.Grid(Vx); Vy = Sim.Grid(Vy); }

        internal void Set(St s) { St = s; F = 0; Duel = 0; Rush = 0; if (s != St.Attack) Move = null; }

        public Part Part => St != St.Attack ? Part.None : F < Move.Startup ? Part.Startup : F < Move.Startup + Move.Active ? Part.Active : Part.Recovery;

        static bool In(int[] r, int f) => r != null && f >= r[0] && f <= r[1];
        public bool Armored => St == St.Attack && !ArmorUsed && In(Move.Armor, F);
        /// <summary>The start of every dash passes through strikes, projectiles and throws. The end does not.</summary>
        public bool Dodging => Rush == 0 && ((St == St.Dash && F <= Sim.DashDodge) || (St == St.BackDash && F <= Sim.BackDodge) || (St == St.AirDash && F <= Sim.AirDodge));
        public bool Weaving => St == St.Weave && F <= Sim.WeaveDodge;
        /// <summary>A duck (Low) goes under everything but lows and throws. A hop clears only those two.</summary>
        public bool Evades(Guard g) => Weaving && Low != (g == Guard.Low || g == Guard.Throw);
        public bool Invulnerable =>
            St == St.Down || St == St.Wake || St == St.Thrown || St == St.Throwing || St == St.Win || St == St.Flip || St == St.Rise || St == St.Clash || St == St.Teleport || Duel > 0 ||
            Dodging || (St == St.Air && Juggle >= Sim.MaxJuggle) || (St == St.Attack && In(Move.Invuln, F));

        public double[] GetPose() => PoseAt(F);
        /// <summary>The pose this state has at a given frame, which can fall between frames.</summary>
        public double[] PoseAt(double f)
        {
            switch (St)
            {
                case St.Attack:
                {
                    var m = Move;
                    var rest = m.Air || (m.Hop != null && f >= m.Startup) ? Pose.Jump : m.Low ? Pose.Crouch : Pose.Idle;
                    if (f < m.Startup)
                    {
                        double t = f / m.Startup;
                        // wind up early, hold it so it can be read, then snap
                        if (t < 0.4) { t /= 0.4; return Pose.Mix(rest, m.Windup, t * (2 - t)); }
                        t = Math.Max(0, (t - 0.65) / 0.35);
                        return Pose.Mix(m.Windup, m.Strike, t * t);
                    }
                    if (f < m.Startup + m.Active) return m.Strike;
                    double u = (f - m.Startup - m.Active + 1) / (m.Recovery + 1);
                    return Pose.Mix(m.Strike, rest, u < 0.25 ? 0 : (u - 0.25) / 0.75);
                }
                case St.Crouch: return Pose.Crouch;
                case St.PreJump: return Pose.Mix(Pose.Idle, Pose.Crouch, 0.6);
                case St.Land: return Pose.Mix(Pose.Crouch, Pose.Idle, Dur > 4 ? Math.Max(0, f / Dur - 0.2) : 0.4);
                case St.Jump: return Pose.Jump;
                case St.Weave:
                {
                    double t = Math.Min(1, f / Sim.WeaveTotal);
                    if (!Low) return Pose.Mix(Pose.Idle, Pose.Hop, Math.Min(1, 1.25 * Math.Sin(t * Math.PI)));
                    // under and round: lean back, roll through to the front, come up
                    return Pose.Mix(Pose.Idle, Pose.Mix(Pose.DuckBack, Pose.DuckFront, Math.Max(0, Math.Min(1, (t - 0.15) / 0.6))), Math.Min(1, Math.Min(f / 3, (1 - t) * 4)));
                }
                case St.Dash: return Pose.Dash;
                case St.BackDash: return Pose.BackDash;
                case St.AirDash: return Vx * Face > 0 ? Pose.AirDash : Pose.Jump;
                case St.Parry: return Pose.Parry;
                case St.Block: return Low ? Pose.BlockLow : Pose.Block;
                case St.Hit: return Pose.Mix(Low ? Pose.HitLow : Pose.Hit, Low ? Pose.Crouch : Pose.Idle, Stun < 6 ? 1 - Stun / 6.0 : 0);
                case St.Air: case St.Thrown: return Pose.Air;
                case St.Down: return Pose.Down;
                case St.Wake: return f < 9 ? Pose.Mix(Pose.Down, Pose.Crouch, f / 9.0) : Pose.Mix(Pose.Crouch, Pose.Idle, (f - 9) / 9.0);
                case St.Throwing: return f < 20 ? Pose.Grab : f < 32 ? Pose.Toss : Pose.Mix(Pose.Toss, Pose.Idle, (f - 32) / 10.0);
                case St.Teleport: return Pose.Idle;
                case St.Sprint: return Vx * Face >= 0 ? Pose.Run : Pose.RunBack;
                case St.Flip: return Pose.Mix(Pose.Ball, Pose.Jump, Math.Max(0, f / Sim.FlipTotal * 2 - 1));
                case St.Rise: return f < 6 ? Pose.Mix(Pose.Down, Pose.Ball, f / 6) : f < 12 ? Pose.Ball : Pose.Mix(Pose.Ball, Pose.Idle, Math.Min(1, (f - 12) / (Sim.RiseTotal - 12)));
                case St.Clash: return Move == null ? Pose.Idle : Pose.Mix(Move.Strike, Pose.Idle, Math.Min(1, f / 8.0));
                case St.Win: return Pose.Mix(Pose.Idle, Pose.Win, Math.Min(1, f / 12.0));
                default: return Pose.Idle;
            }
        }

        Box World(double x0, double y0, double x1, double y1)
        {
            double k = Char.Scale, a = X + Face * x0 * k, b = X + Face * x1 * k;
            return new Box(Math.Min(a, b), Y + y0 * k, Math.Max(a, b), Y + y1 * k);
        }

        /// <summary>Hit, hurt, throw and push boxes, all derived from the current pose.</summary>
        public Boxes GetBoxes()
        {
            var q = GetPose();
            bool low = St == St.Crouch || St == St.PreJump || St == St.Land || (Low && (St == St.Block || St == St.Hit || St == St.Weave)) || (St == St.Attack && Move.Low);
            var o = new Boxes { Push = World(-24, 0, 24, low ? 96 : 140), Invulnerable = Invulnerable, Armored = Armored, Parrying = Parrying, Weaving = Weaving };
            if (St == St.Down || St == St.Wake) o.Push.Y1 = Y + 30;
            double hx = q[0], hy = q[1], cx = q[2], cy = q[3];
            o.Hurt.Add(World(q[4] - 22, q[5] - 22, q[4] + 22, q[5] + 24));
            o.Hurt.Add(World(Math.Min(hx, cx) - 20, Math.Min(hy, cy) - 6, Math.Max(hx, cx) + 20, Math.Max(hy, cy) + 12));
            o.Hurt.Add(World(hx - 24, Airborne || (St == St.Weave && !Low) ? Math.Min(Math.Min(q[11], q[13]), hy - 10) : 0, hx + 26, hy));
            if (St != St.Attack) return o;

            // The striking limb is vulnerable along its length, but not its last 12 px.
            var m = Move;
            int root = m.Limb == Pose.HandF ? Pose.Chest : Pose.Hip;
            double rx = q[root], ry = q[root + 1], tx = q[m.Limb], ty = q[m.Limb + 1];
            double mx = (rx + tx) / 2, my = (ry + ty) / 2, ex = tx - 12;
            o.Hurt.Add(World(Math.Min(rx, mx), Math.Min(ry, my) - 7, Math.Max(rx, mx), Math.Max(ry, my) + 7));
            if (ex > mx) o.Hurt.Add(World(mx, Math.Min(my, ty) - 7, ex, Math.Max(my, ty) + 7));
            if (Part == Part.Active)
            {
                if (m.Grab > 0) o.Grab = World(0, 50, m.Grab, 130);
                else if (m.Shot == null) o.Hit = World(Math.Min(tx - 34, mx), ty - (m.Deep > 0 ? m.Deep : 13), tx + 11, ty + 13);
            }
            return o;
        }
    }

    /// <summary>
    /// The fight. Pure and deterministic: Step(a, b) advances exactly one 60 Hz frame from two input masks.
    /// No UnityEngine code, so it can be tested, replayed or rolled back on its own.
    /// </summary>
    public class Sim
    {
        public const double Wall = 640;
        public const int Wins = 2, RoundFrames = 99 * 60;
        const double MaxGap = 840, Gravity = 0.75;
        const double BraceRange = 180;
        const int BufferFrames = 6;
        public const int DashDodge = 9, BackDodge = 7, AirDodge = 8; // invulnerable frames
        const int DashTotal = 16, BackTotal = 22, AirTotal = 14;
        public const int MaxRush = 2, RushAct = 4, RushBlocked = 9; // dash cancels per combo, and how soon each can attack
        public const int WeaveDodge = 14, WeaveTotal = 20, WeaveAttack = 8; // can attack after frame 8, which ends the dodge
        public const int FlipFrom = 24, FlipTotal = 12;   // frames falling before you can recover, length of the flip
        public const int MaxJuggle = 6; // hits on a falling opponent before they can't be hit until they land
        public const int RiseWindow = 10, RiseTotal = 18; // frames on the floor in which a press gets you straight up
        public const int ClashLeeway = 3, ClashMin = 6, ClashTotal = 16, ClashSwing = 4;
        public const int Stock = 720, MaxCounters = 3, MeterHit = 100, MeterBlock = 100; // one counter every 12 s, sooner for hitting and blocking
        public const int TeleWindow = 12, TeleLock = 30, TeleTotal = 12, TeleAppear = 8;
        public const int ParryWindow = 6, ParryLock = 20; // a tap parries for 6 frames, and mashing won't open another for 20
        const double JumpSpeed = 15, AirJumpSpeed = 11;

        public readonly Character[] Chars;
        public readonly bool Endless;
        public readonly Fighter[] P = new Fighter[2];
        public readonly List<Projectile> Shots = new List<Projectile>();
        public readonly List<Event> Events = new List<Event>();
        public readonly int[] Won = new int[2];
        public int Round, Tick, Stop, Time, PhaseT, Last = -1, Winner = -1;
        public int ClashCount; // how long the current clash has gone on
        public Phase Phase;
        public string Reason = "";
        public readonly bool[] Ready = new bool[2]; // wants a rematch

        public Sim(string a, string b, bool endless = false)
        {
            Chars = new[] { Roster.Get(a), Roster.Get(b) };
            Endless = endless;
            NewRound();
        }

        void NewRound()
        {
            Round++;
            for (int i = 0; i < 2; i++) P[i] = new Fighter { Char = Chars[i], Index = i, X = i == 0 ? -130 : 130, Face = i == 0 ? 1 : -1, Hp = Chars[i].Hp };
            Shots.Clear(); Stop = 0; Time = RoundFrames; Phase = Endless ? Phase.Fight : Phase.Intro; PhaseT = 0; Last = -1;
        }

        void Emit(Ev t, double x = 0, double y = 0, int pow = 1, bool counter = false, int dir = 0) =>
            Events.Add(new Event { Type = t, X = x, Y = y, Pow = pow, Counter = counter, Dir = dir });

        internal static double Grid(double v) => Math.Round(v * 1024) / 1024;

        public SimState Save()
        {
            var s = new SimState { A = P[0].Copy(), B = P[1].Copy(), Shots = new Projectile[Shots.Count], Won0 = Won[0], Won1 = Won[1], Round = Round, Tick = Tick, Stop = Stop, Time = Time,
                PhaseT = PhaseT, Last = Last, Winner = Winner, Phase = Phase, Reason = Reason, Ready0 = Ready[0], Ready1 = Ready[1], ClashCount = ClashCount };
            for (int i = 0; i < s.Shots.Length; i++) s.Shots[i] = Shots[i].Copy();
            return s;
        }
        public void Load(SimState s)
        {
            P[0] = s.A.Copy(); P[1] = s.B.Copy(); Shots.Clear(); foreach (var o in s.Shots) Shots.Add(o.Copy());
            Won[0] = s.Won0; Won[1] = s.Won1; Round = s.Round; Tick = s.Tick; Stop = s.Stop; Time = s.Time; PhaseT = s.PhaseT; Last = s.Last; Winner = s.Winner;
            Phase = s.Phase; Reason = s.Reason; ClashCount = s.ClashCount; Ready[0] = s.Ready0; Ready[1] = s.Ready1;
        }

        /* ---------- one frame ---------- */
        public void Step(int a, int b)
        {
            Events.Clear(); Tick++;
            bool live = Phase == Phase.Fight, frozen = Stop > 0;
            ReadInput(P[0], live ? a : 0, frozen); ReadInput(P[1], live ? b : 0, frozen);
            if (frozen) { Stop--; return; }
            if (Phase == Phase.Intro && ++PhaseT > 80) { Phase = Phase.Fight; PhaseT = 0; Emit(Ev.Go); }
            if (Phase == Phase.Match)
            {
                Ready[0] |= (a & Pad.Rematch) != 0; Ready[1] |= (b & Pad.Rematch) != 0;
                if (Ready[0] && Ready[1]) { Ready[0] = Ready[1] = false; Won[0] = Won[1] = Round = 0; Winner = -1; NewRound(); }
                return;
            }

            if (Phase == Phase.Fight) foreach (var p in P) Charge(p, 1);
            Update(P[0], P[1]); Update(P[1], P[0]);
            if (P[0].St == St.Clash && P[1].St == St.Clash) ClashPicks();
            Physics(P[0], P[1]); Physics(P[1], P[0]);
            Separate(P[0], P[1]);
            foreach (var s in Shots) { s.X += s.Vx; s.Life--; if (Math.Abs(s.X) > Wall + 40) s.Life = 0; }
            if (Shots.Count == 2 && Shots[0].Owner != Shots[1].Owner && Shots[0].Box.Overlaps(Shots[1].Box))
            {
                Emit(Ev.Clash, (Shots[0].X + Shots[1].X) / 2, Shots[0].Y);
                Shots[0].Life = Shots[1].Life = 0;
            }
            Shots.RemoveAll(s => s.Life <= 0);
            if (Phase == Phase.Fight) Contacts();
            Shots.RemoveAll(s => s.Life <= 0);
            P[0].Snap(); P[1].Snap();
            foreach (var s in Shots) { s.X = Grid(s.X); s.Y = Grid(s.Y); }
            if (!Endless) Rules();
        }

        void Rules()
        {
            if (Phase == Phase.Fight)
            {
                Time--;
                int a = P[0].Hp, b = P[1].Hp;
                if (a > 0 && b > 0 && Time > 0) return;
                bool ko = a <= 0 || b <= 0;
                Last = a == b ? -1 : a > b ? 0 : 1;
                Reason = ko ? (Last < 0 ? "Double KO" : "KO") : Last < 0 ? "Draw" : "Time";
                if (Last < 0) { Won[0]++; Won[1]++; } else Won[Last]++;
                Phase = Phase.Over; PhaseT = 0; Shots.Clear();
                if (ko) Stop = 26;
                Emit(Ev.Ko);
            }
            else if (Phase == Phase.Over && ++PhaseT > 170)
            {
                if (Won[0] < Wins && Won[1] < Wins) { NewRound(); return; }
                Phase = Phase.Match; Winner = Won[0] == Won[1] ? -1 : Won[0] > Won[1] ? 0 : 1;
                Emit(Ev.Match);
            }
        }

        /* ---------- input ---------- */
        static void ReadInput(Fighter p, int i, bool frozen)
        {
            if ((i & 3) == 3) i &= ~3; // opposite directions cancel out
            if ((i & 12) == 12) i &= ~12;
            int press = i & ~p.Held & Pad.Buttons;
            p.PrevHeld = p.Held; p.Held = i;
            if (p.BufT > 0 && !frozen) p.BufT--;
            if (press != 0)
            {
                p.BufBtn = (press & Pad.Throw) != 0 ? Pad.Throw : (press & Pad.Special) != 0 ? Pad.Special : (press & Pad.Heavy) != 0 ? Pad.Heavy : Pad.Light;
                p.BufDirs = i; p.BufT = BufferFrames;
            }
            int d = i & 3;
            if (p.TapT > 0) p.TapT--;
            if (p.DashReq != 0 && !frozen && p.DashT-- <= 0) p.DashReq = 0;
            if ((i & ~p.PrevHeld & Pad.Dash) != 0) { p.DashReq = d != 0 ? d : p.Away; p.DashT = BufferFrames; } // no direction: dodge away
            if (d != p.RunDir) p.RunDir = 0;
            // weave: down or up with the button held, in either order
            if ((i & Pad.U) == 0) p.UpUsed = false;
            if (p.WeaveReq != 0 && !frozen && p.WeaveT-- <= 0) p.WeaveReq = 0;
            int lean = (i & Pad.Weave) != 0 ? i & 12 : 0;
            if (lean != 0 && lean != ((p.PrevHeld & Pad.Weave) != 0 ? p.PrevHeld & 12 : 0)) { p.WeaveReq = lean; p.WeaveT = BufferFrames; }
            if (lean == Pad.U) p.UpUsed = true;
            // a tap of weave on its own opens the teleport window. It only costs a counter if it saves you.
            if (!frozen) { if (p.TeleT > 0) p.TeleT--; if (p.TeleWait > 0) p.TeleWait--; }
            if ((i & ~p.PrevHeld & Pad.Weave) != 0 && lean == 0 && p.TeleWait == 0) { p.TeleT = TeleWindow; p.TeleWait = TeleLock; }
            if (lean != 0) p.TeleT = 0;
            // a fresh tap toward the opponent opens the parry window
            if (!frozen) { if (p.ParryT > 0) p.ParryT--; if (p.ParryWait > 0) p.ParryWait--; }
            if (d == p.Toward && d != (p.PrevHeld & 3) && (i & Pad.D) == 0 && p.ParryWait == 0) { p.ParryT = ParryWindow; p.ParryDir = d; p.ParryWait = ParryLock; }
            // double tap inside 12 frames
            if (d != 0 && (i & Pad.D) == 0 && d != (p.PrevHeld & 3))
            {
                if (p.TapDir == d && p.TapT > 0) { p.DashReq = p.RunDir = d; p.DashT = 4; p.TapT = 0; p.TapDir = 0; }
                else { p.TapDir = d; p.TapT = 12; }
            }
        }

        static string Pick(Fighter p)
        {
            int b = p.BufBtn, i = p.BufDirs;
            bool dn = (i & Pad.D) != 0, fw = (i & p.Toward) != 0, bk = (i & p.Away) != 0;
            if (p.Airborne) return p.AirUsed ? null : b == Pad.Light ? "jL" : b == Pad.Heavy ? "jH" : null;
            if (b == Pad.Light) return dn ? "2L" : "5L";
            if (b == Pad.Heavy) return dn ? "2H" : fw ? "6H" : bk ? "4H" : "5H";
            if (b == Pad.Special) return dn ? "2S" : fw ? "6S" : "5S";
            return "T";
        }

        bool Start(Fighter p, string id)
        {
            var m = p.Char.Moves[id];
            if (m.Shot != null) foreach (var s in Shots) if (s.Owner == p.Index) return false; // one on screen
            p.St = St.Attack; p.Move = m; p.F = 1; p.Contact = 0; p.ContactF = 0; p.ArmorUsed = false; p.BufT = 0; p.Low = m.Low;
            if (m.Air) { p.AirUsed = true; p.LandRec = 4; } else p.Vx = 0;
            Emit(Ev.Swing, p.X, 0, m.Heavy || m.Special ? 2 : 1);
            return true;
        }

        bool UseBuffer(Fighter p)
        {
            if (p.BufT <= 0) return false;
            var id = Pick(p);
            return id != null && Start(p, id);
        }

        /* ---------- per-fighter update ---------- */
        void Neutral(Fighter p, Fighter o)
        {
            p.Vx = 0; p.Combo = 0; p.ComboDamage = 0; p.Juggle = 0; p.Rushed = 0; p.Low = false;
            if (o.X != p.X) p.Face = o.X > p.X ? 1 : -1;
            if (Phase == Phase.Over)
            {
                if (Last == p.Index) p.Set(St.Win); else if (p.St != St.Idle) p.Set(St.Idle);
                return;
            }
            if (UseBuffer(p)) return;
            int i = p.Held; var c = p.Char;
            if (p.WeaveReq != 0) { StartWeave(p); return; }
            if ((i & Pad.U) != 0 && !p.UpUsed) { p.Set(St.PreJump); p.F = 1; return; }
            if (p.DashReq != 0) { StartDash(p); return; }
            var next = St.Idle;
            if ((i & Pad.D) != 0) next = St.Crouch;
            else if ((i & p.Toward) != 0) { next = St.WalkF; p.Vx = p.Face * c.Walk; }
            else if ((i & p.Away) != 0) { next = St.WalkB; p.Vx = -p.Face * c.Back;
                // bracing for an attack nearby: without this, holding away would walk out of slow moves instead of blocking them
                if (o.Part == Part.Startup && Math.Abs(o.X - p.X) < BraceRange) p.Vx /= 2;
            }
            if (p.St != next) p.Set(next);
        }

        void StartDash(Fighter p)
        {
            bool f = p.DashReq == p.Toward;
            p.DashReq = 0; p.Set(f ? St.Dash : St.BackDash); p.F = 1;
            p.Vx = p.Face * (f ? p.Char.Dash : 1 - p.Char.Dash);
            Emit(Ev.Dash, p.X);
        }

        // Cut an attack short with a dash: at once if it touched, or halfway through its recovery if it missed.
        bool DashCancel(Fighter p, Fighter o)
        {
            var m = p.Move;
            if (p.DashReq == 0 || m.Grab > 0 || p.Contact == Parried || p.Dueling || (p.Airborne && !(m.Air && p.CanAirDash))) return false;
            if (p.Contact == 0 && p.F < m.Startup + m.Active + m.Recovery / 2) return false;
            bool combo = o.St == St.Hit || o.St == St.Air;
            if (combo && o.Rushed >= MaxRush) return false;
            if (combo) o.Rushed++;
            int act = p.Contact == 1 ? RushBlocked : RushAct;
            Emit(Ev.Cancel, p.X, p.Y + 90, 2);
            p.Low = false; if (o.X != p.X) p.Face = o.X > p.X ? 1 : -1;
            if (p.Airborne) { p.AirUsed = false; AirMove(p, o); } else StartDash(p);
            p.Rush = act;
            return true;
        }

        static void Charge(Fighter p, int n) => p.Meter = Math.Min(Stock * MaxCounters, p.Meter + n);

        // Gone before the hit lands, back behind whoever threw it, who is left finishing the move.
        void Teleport(Fighter p, Fighter o, bool melee)
        {
            p.Meter -= Stock; p.TeleT = 0; p.TeleWait = 0;
            Emit(Ev.Vanish, p.X, p.Y, 1, false, p.Index);
            p.Set(St.Teleport); p.Low = false; p.Vx = p.Vy = p.Push = 0; p.BufT = 0; p.DashReq = p.WeaveReq = 0;
            if (melee) { o.Contact = Parried; o.Daze = TeleTotal; }
        }
        void Reappear(Fighter p, Fighter o)
        {
            int side = o.X > p.X || (o.X == p.X && p.Face > 0) ? 1 : -1; double lim = Wall - p.HalfWidth, gap = p.HalfWidth + o.HalfWidth + 8;
            p.X = o.X + side * gap; p.Y = 0;
            if (Math.Abs(p.X) > lim) { p.X = side * lim; o.X = p.X - side * gap; } // no room by the wall: make some
            p.PrevX = p.X; p.Face = -side;
            Emit(Ev.Appear, p.X, 0, 1, false, p.Index);
        }

        void StartWeave(Fighter p)
        {
            p.Set(St.Weave); p.F = 1; p.Low = p.WeaveReq == Pad.D; p.WeaveReq = 0; p.Vx = 0;
            Emit(Ev.Dash, p.X);
        }

        void ToNeutral(Fighter p, Fighter o) { p.Set(St.Idle); Neutral(p, o); }

        void Update(Fighter p, Fighter o)
        {
            p.F++;
            if (p.ThrowSafe > 0) p.ThrowSafe--;
            if (p.Daze > 0) { p.Daze--; p.F--; p.Vx = 0; return; }
            switch (p.St)
            {
                case St.Idle: case St.WalkF: case St.WalkB: case St.Crouch: Neutral(p, o); break;
                case St.Parry: // free to act at once: this only holds the pose until you do
                    p.Vx = 0;
                    if (p.F > 10 || p.Held != 0 || p.BufT > 0 || p.DashReq != 0 || p.WeaveReq != 0 || Phase != Phase.Fight) ToNeutral(p, o);
                    break;
                case St.Weave:
                    p.Vx = 0;
                    if (p.F > WeaveAttack && UseBuffer(p)) break;
                    if (p.F > WeaveTotal) ToNeutral(p, o);
                    break;
                case St.PreJump:
                    if (p.WeaveReq != 0) { StartWeave(p); break; } // up came just before the button
                    if (p.F > 4)
                    {
                        int d = p.Held & 3;
                        p.Set(St.Jump); p.Vy = JumpSpeed; p.Vx = d == Pad.R ? p.Char.Jump : d == Pad.L ? -p.Char.Jump : 0;
                        p.AirUsed = false; p.LandRec = 0; p.CanAirJump = p.CanAirDash = true; Emit(Ev.Jump, p.X);
                        if (p.Chase) p.Vx = o.Vx + p.Face * Math.Max(0, Math.Min(8, (Math.Abs(o.X - p.X) - 48) / 10));
                        p.Chase = false;
                    }
                    break;
                case St.Jump: if (!UseBuffer(p)) AirMove(p, o); break;
                case St.AirDash:
                    if (p.F > (p.Rush > 0 ? p.Rush : AirDodge) && UseBuffer(p)) { p.Vx = Math.Sign(p.Vx) * p.Char.Jump; p.Vy = 0; break; }
                    if (p.F > AirTotal) { p.Vx = Math.Sign(p.Vx) * p.Char.Jump * 0.5; p.Vy = 0; p.Set(St.Jump); }
                    break;
                case St.Attack: UpdateAttack(p, o); break;
                case St.Dash:
                    if (p.F > (p.Rush > 0 ? p.Rush : DashDodge) && UseBuffer(p)) break; // no attacking while invulnerable
                    if (p.F > DashTotal) { if (p.RunDir != 0) p.Set(St.Sprint); else ToNeutral(p, o); }
                    break;
                case St.BackDash:
                    if (p.F > 14 && p.RunDir != 0) { p.Set(St.Sprint); break; }
                    if (p.F > 14) p.Vx = 0;
                    if (p.F > BackTotal) ToNeutral(p, o);
                    break;
                case St.Land: p.Vx = 0; if (p.F > p.Dur) ToNeutral(p, o); break;
                case St.Hit: case St.Block:
                    p.Vx = 0;
                    if (p.St == St.Block) p.Low = (p.Held & Pad.D) != 0;
                    if (p.Stun > 0) p.Stun--; else { p.ThrowSafe = 5; ToNeutral(p, o); }
                    break;
                case St.Clash:
                    if (o.St != St.Clash || Phase != Phase.Fight) { ToNeutral(p, o); break; }
                    if (p.BufT > 0) { if (p.Pick == 0 && p.BufBtn != Pad.Throw) p.Pick = p.BufBtn == Pad.Light ? 1 : p.BufBtn == Pad.Heavy ? 2 : 3; p.BufT = 0; } // the first press counts
                    p.Vx = -p.Face * (150 * (p.Char.Scale + o.Char.Scale) / 2 - Math.Abs(o.X - p.X)) * 0.1; // settle at arm's length
                    break;
                case St.Air:
                    if (p.F > FlipFrom && p.BufT > 0 && p.Hp > 0 && p.Y > 15 && Phase == Phase.Fight)
                    {
                        int d = p.Held & 3; p.BufT = 0; p.Set(St.Flip); p.F = 1; p.Knocked = false; p.Juggle = 0;
                        p.Vy = 8; p.Vx = d == Pad.R ? p.Char.Jump : d == Pad.L ? -p.Char.Jump : 0;
                        p.AirUsed = false; p.LandRec = 0; p.CanAirJump = p.CanAirDash = true;
                        Emit(Ev.Recover, p.X, p.Y + 80);
                    }
                    break;
                case St.Sprint: // until you let go. No blocking on the run
                    if (o.X != p.X) p.Face = o.X > p.X ? 1 : -1;
                    if (UseBuffer(p)) break;
                    if (p.RunDir == 0 || p.DashReq != 0 || p.WeaveReq != 0 || (p.Held & (Pad.U | Pad.D)) != 0 || Phase != Phase.Fight) { ToNeutral(p, o); break; }
                    p.Vx = p.RunDir == p.Toward ? p.Face * p.Char.Sprint : -p.Face * p.Char.SprintBack;
                    break;
                case St.Teleport:
                    if (p.F == TeleAppear) Reappear(p, o);
                    if (p.F > TeleTotal) { p.ThrowSafe = 5; ToNeutral(p, o); }
                    break;
                case St.Flip: if (p.F > FlipTotal) { p.Set(St.Jump); if (o.X != p.X) p.Face = o.X > p.X ? 1 : -1; } break;
                case St.Rise:
                    if (p.F > 13) p.Vx = 0;
                    if (p.F > RiseTotal) { p.ThrowSafe = 5; ToNeutral(p, o); }
                    break;
                case St.Down:
                    p.Vx = 0;
                    if (p.F <= RiseWindow && p.BufT > 0 && p.Hp > 0 && Phase == Phase.Fight) // straight up, or a roll with a direction held
                    {
                        int d = p.Held & 3; p.BufT = 0; p.Set(St.Rise); p.F = 1; p.Vx = d == Pad.R ? 8 : d == Pad.L ? -8 : 0;
                        Emit(Ev.Recover, p.X, 50); break;
                    }
                    if (p.F > 28 && p.Hp > 0) p.Set(St.Wake); break;
                case St.Wake: if (p.F > 18) { p.ThrowSafe = 5; ToNeutral(p, o); } break;
                case St.Throwing: if (p.F > 42) ToNeutral(p, o); break;
                case St.Thrown:
                    if (p.ThrownBy.Tech && p.F <= 8 && p.BufT > 0 && p.BufBtn == Pad.Throw) BreakThrow();
                    else if (p.F == 24)
                    {
                        Hurt(p, p.ThrownBy.Damage);
                        p.Set(St.Air); p.BufT = 0; p.Knocked = true; p.Juggle = 9; p.Vx = o.Face * 5; p.Vy = 7;
                        Emit(Ev.Hit, p.X, 90, 3); Stop = 8;
                    }
                    else { p.Y = p.F < 20 ? Math.Min(40, p.F * 2) : 40; p.X = o.X + o.Face * 56; }
                    break;
            }
        }

        // Double jump and air dash, one of each before landing. Both turn to face the opponent.
        void AirMove(Fighter p, Fighter o)
        {
            if (p.CanAirDash && p.DashReq != 0)
            {
                int dir = p.DashReq == Pad.R ? 1 : -1;
                if (o.X != p.X) p.Face = o.X > p.X ? 1 : -1;
                p.CanAirDash = false; p.DashReq = 0; p.Set(St.AirDash); p.F = 1; p.LandRec = Math.Max(p.LandRec, 4);
                p.Vx = dir * (dir == p.Face ? p.Char.Dash : p.Char.Dash - 1); p.Vy = 0;
                Emit(Ev.Dash, p.X, p.Y);
            }
            else if (p.CanAirJump && (p.Held & ~p.PrevHeld & Pad.U) != 0)
            {
                int d = p.Held & 3;
                if (o.X != p.X) p.Face = o.X > p.X ? 1 : -1;
                p.CanAirJump = false; p.F = 0; p.Vy = AirJumpSpeed; p.Vx = d == Pad.R ? p.Char.Jump : d == Pad.L ? -p.Char.Jump : 0;
                Emit(Ev.AirJump, p.X, p.Y);
            }
        }

        void BreakThrow()
        {
            foreach (var z in P) { z.Set(St.Block); z.Stun = 14; z.Low = false; z.BufT = 0; z.Y = 0; z.Vx = 0; z.ThrowSafe = 20; z.Push = -z.Face * 11; }
            Emit(Ev.Tech, (P[0].X + P[1].X) / 2, 120);
        }

        void UpdateAttack(Fighter p, Fighter o)
        {
            var m = p.Move;
            if (p.Contact > 0 && p.Contact != Parried && p.BufT > 0 && p.F - p.ContactF <= 10 && m.Cancel != "")
            {
                var id = Pick(p);
                if (id != null)
                {
                    var n = p.Char.Moves[id];
                    if (((n.Special && m.Cancel.Contains("S")) || (n.Heavy && !n.Special && m.Cancel.Contains("H")) || (!n.Heavy && !n.Special && m.Cancel.Contains("L"))) && Start(p, id)) return;
                }
            }
            if (DashCancel(p, o)) return;
            if (p.Contact == 2 && p.F - p.ContactF <= 12)
            {
                // launchers can be followed into the air by holding up
                if (m.Launch > 0 && !m.Special && (p.Held & Pad.U) != 0 && !p.UpUsed) { p.Set(St.PreJump); p.F = 1; p.Low = false; p.Chase = true; return; }
                // a juggling air hit can flow into a double jump
                if (m.Air && !p.AirUsed && p.CanAirJump && (p.Held & ~p.PrevHeld & Pad.U) != 0) { p.Set(St.Jump); AirMove(p, o); return; }
            }
            if (p.F > m.Total)
            {
                if (p.Airborne) { if (!m.Air) p.AirUsed = true; p.Set(St.Jump); } else ToNeutral(p, o);
                return;
            }
            if (m.Go != null) p.Vx = p.F >= m.Go.From && p.F <= m.Go.To && p.Contact == 0 ? p.Face * m.Go.Speed : 0;
            if (m.Hop != null && p.F == m.Hop.Frame) { p.Vx = p.Face * m.Hop.Vx; p.Vy = m.Hop.Vy; p.Y = 0.01; p.LandRec = m.Land; p.CanAirJump = p.CanAirDash = false; }
            if (m.Shot != null && p.F == m.Startup)
            {
                var q = m.Shot; double k = p.Char.Scale;
                var s = new Projectile { Owner = p.Index, Move = m, X = p.X + p.Face * q.X * k, Y = q.Y * (q.Ground ? 1 : k), Vx = p.Face * q.V, R = q.R, Life = q.Life, Ground = q.Ground };
                Shots.Add(s); Emit(q.Ground ? Ev.Stomp : Ev.Shoot, s.X, s.Y);
            }
        }

        /* ---------- movement ---------- */
        void Physics(Fighter p, Fighter o)
        {
            p.PrevX = p.X;
            if (p.St == St.Thrown || p.St == St.Teleport || p.Daze > 0) { Clamp(p); return; }
            p.X += p.Vx;
            if (p.Push != 0)
            {
                p.X += p.Push; p.Push -= Math.Sign(p.Push);
                double over = Clamp(p); // cornered: the attacker slides back instead
                if (over != 0 && p.PushMelee && !o.Airborne) o.X -= over;
            }
            if (p.Airborne)
            {
                if (p.St != St.AirDash) { p.Y += p.Vy; p.Vy -= Gravity; }
                if (p.Y <= 0) Land(p);
            }
            Clamp(p);
        }

        void Land(Fighter p)
        {
            p.Y = 0; p.Vy = 0; p.Vx = 0;
            if (p.St == St.Air && (p.Knocked || p.Hp <= 0)) { p.Set(St.Down); Emit(Ev.Thud, p.X, 0, 2); return; }
            p.Dur = p.LandRec > 0 ? p.LandRec : 2; p.LandRec = 0; p.Set(St.Land); p.Low = false;
            Emit(Ev.Land, p.X);
        }

        static double Clamp(Fighter p)
        {
            double lim = Wall - p.HalfWidth, x = Math.Max(-lim, Math.Min(lim, p.X)), over = p.X - x;
            p.X = x; return over;
        }

        static void Separate(Fighter a, Fighter b)
        {
            bool Ghost(Fighter p) => p.St == St.Thrown || p.St == St.Throwing || p.St == St.Down || p.St == St.Teleport;
            if (!Ghost(a) && !Ghost(b))
            {
                Box A = a.GetBoxes().Push, B = b.GetBoxes().Push;
                double gap = a.HalfWidth + b.HalfWidth - Math.Abs(a.X - b.X);
                if (gap > 0 && A.Y0 < B.Y1 && B.Y0 < A.Y1)
                {
                    int s = a.X == b.X ? -a.Face : a.X < b.X ? -1 : 1;
                    a.X += s * gap / 2; b.X -= s * gap / 2;
                    double oa = Clamp(a), ob = Clamp(b);
                    if (oa != 0) b.X -= oa;
                    if (ob != 0) a.X -= ob;
                }
            }
            double far = Math.Abs(a.X - b.X) - MaxGap;
            if (far > 0) // share the excess between whoever moved apart this frame
            {
                int s = a.X < b.X ? -1 : 1;
                double ma = Math.Max(0, (a.X - a.PrevX) * s), mb = Math.Max(0, (b.PrevX - b.X) * s), sum = ma + mb;
                if (sum > 0) { a.X -= s * far * ma / sum; b.X += s * far * mb / sum; }
            }
        }

        /* ---------- contact ---------- */
        static int Round0(double v) => (int)Math.Floor(v + 0.5);

        static void Hurt(Fighter p, double dmg)
        {
            p.Combo++;
            int d = Math.Max(1, Round0(dmg * Math.Max(0.3, 1 - 0.1 * (p.Combo - 1)))); // combo scaling
            p.ComboDamage += d; p.Hp = Math.Max(0, p.Hp - d);
        }

        // dir is the way the defender gets knocked: +1 right, -1 left
        static bool Blocks(Fighter d, Guard g, int dir)
        {
            if (d.Airborne) return false;
            if (d.St != St.Block && !(d.Guarding && (d.Held & (dir > 0 ? Pad.R : Pad.L)) != 0)) return false;
            bool low = (d.Held & Pad.D) != 0;
            return g == Guard.Low ? low : g != Guard.High || !low;
        }

        struct Contact { public Fighter A, D; public Move M; public int Dir; public double X, Y; public bool Melee; }

        const int Parried = 3; // Fighter.Contact: 1 blocked, 2 hit, 3 parried

        void Strike(Contact c)
        {
            Fighter a = c.A, d = c.D; Move m = c.M;
            int pow = m.Special ? 3 : m.Heavy ? 2 : 1;
            void Touch(int kind) { if (c.Melee) { a.Contact = kind; a.ContactF = a.F; } }
            if (d.TeleportReady) { Teleport(d, a, c.Melee); return; }
            d.Daze = 0;
            Stop = Math.Max(Stop, pow == 3 ? 12 : pow == 2 ? 10 : 7);

            if (d.Parrying && d.ParryDir == (c.Dir > 0 ? Pad.L : Pad.R))
            {
                // no damage or pushback. The attacker has to finish the move and can't cancel it; the defender can act now.
                Stop = Math.Max(Stop, 12); Touch(Parried);
                d.Set(St.Parry); d.Low = false; d.Vx = d.Push = 0; d.Face = -c.Dir;
                d.ParryT = 1; d.ParryWait = 0; Charge(d, MeterBlock); // covers anything else landing this frame; the next hit needs a new tap
                Emit(Ev.Parry, c.X, c.Y, 2, false, c.Dir); return;
            }
            if (d.Armored)
            {
                d.ArmorUsed = true; d.Hp = Math.Max(1, d.Hp - Round0(m.Damage / 2.0));
                Touch(1); Emit(Ev.Armor, c.X, c.Y, pow); return;
            }
            d.Push = c.Dir * m.Push; d.PushMelee = c.Melee;
            if (Blocks(d, m.Guard, c.Dir))
            {
                Touch(1); Charge(d, MeterBlock);
                if (m.Special) d.Hp = Math.Max(1, d.Hp - Round0(m.Damage * 0.1)); // chip never kills
                d.Low = (d.Held & Pad.D) != 0; d.Set(St.Block); d.Stun = m.BlockStun; d.Vx = 0; d.Face = -c.Dir;
                Emit(Ev.Block, c.X, c.Y, pow); return;
            }
            Touch(2); Charge(a, MeterHit);
            bool counter = d.St == St.Attack && d.Part != Part.Recovery, wasAir = d.Airborne;
            bool low = d.St == St.Crouch || ((d.St == St.Hit || d.St == St.Attack) && d.Low);
            if (d.St != St.Hit && d.St != St.Air) { d.Combo = 0; d.ComboDamage = 0; d.Rushed = 0; }
            Hurt(d, m.Damage * (counter ? 1.2 : 1));
            d.BufT = 0; d.Face = -c.Dir;
            if (wasAir || m.Knockdown || m.Launch > 0 || d.Hp <= 0)
            {
                bool kd = m.Knockdown || m.Launch > 0 || d.Hp <= 0 || (d.Knocked && d.St == St.Air);
                d.Juggle = d.St == St.Air ? d.Juggle + 1 : 1;
                d.Set(St.Air); d.Knocked = kd; d.Push = 0; d.Vx = c.Dir * (m.Launch > 0 || (d.Juggle > 1 && !m.Knockdown) ? 2 : 4);
                // each juggle hit lifts a little less than the last
                d.Vy = d.Juggle > 1 ? Math.Max(4, (m.Launch > 0 ? 11 : m.Heavy ? 9 : 8) - 0.7 * (d.Juggle - 2)) : d.Y > 100 ? 7 : m.Launch > 0 ? m.Launch : 6;
                if (d.Y > 170) d.Vy = Math.Min(d.Vy, 5);
                if (c.Melee && m.Air) { a.AirUsed = false; a.Vy = d.Vy + 1.5; a.Vx = d.Vx + c.Dir; } // float up together, ready to hit again
                d.Y = Math.Max(d.Y, 0.01); d.LandRec = 0;
            }
            else { d.Set(St.Hit); d.Low = low; d.Stun = m.HitStun + (counter ? 4 : 0); d.Vx = 0; }
            Emit(Ev.Hit, c.X, c.Y, pow, counter, c.Dir);
        }

        static bool Meet(Box h, List<Box> list, ref Contact c)
        {
            foreach (var b in list)
                if (h.Overlaps(b))
                {
                    c.X = (Math.Max(h.X0, b.X0) + Math.Min(h.X1, b.X1)) / 2; c.Y = (Math.Max(h.Y0, b.Y0) + Math.Min(h.Y1, b.Y1)) / 2;
                    return true;
                }
            return false;
        }

        /* ---------- clashes ---------- */
        // Two equal moves landing together, or within a few frames, cancel out.
        static bool Clashes(Fighter a, Fighter d) =>
            a.Move.Rank > 0 && d.St == St.Attack && d.Move.Rank == a.Move.Rank && d.Contact == 0 && !a.Airborne && !d.Airborne
            && d.F >= d.Move.Startup - ClashLeeway && d.F < d.Move.Startup + d.Move.Active;

        void StartClash(int count)
        {
            ClashCount = count;
            int pow = P[0].Move.Rank;
            foreach (var p in P) { var m = p.Move; p.Set(St.Clash); p.Move = m; p.Pick = 0; p.BufT = 0; p.DashReq = p.WeaveReq = 0; p.Vx = p.Push = 0; p.Low = false; p.Combo = 0; p.ComboDamage = 0; }
            Emit(Ev.Clash, (P[0].X + P[1].X) / 2, 122, Math.Min(3, pow + (count > 2 ? 1 : 0)));
            Stop = Math.Max(Stop, 8);
        }

        // Both pressed: swing again and settle it on impact. One pressed: they attack and the other is free to defend.
        void ClashPicks()
        {
            Fighter a = P[0], b = P[1];
            bool both = a.Pick > 0 && b.Pick > 0;
            if (a.F < ClashMin || (!both && a.F < ClashTotal)) return;
            int pa = a.Pick, pb = b.Pick; a.Pick = b.Pick = 0;
            a.Set(St.Idle); b.Set(St.Idle);
            foreach (var p in P)
            {
                int rank = p == a ? pa : pb; if (rank == 0) continue;
                Start(p, rank == 1 ? "5L" : rank == 2 ? "5H" : Melee(p.Char));
                if (both) { p.Duel = rank; p.F = p.Move.Startup - ClashSwing; } // so both land on the same frame
            }
        }
        static string Melee(Character c) { var m = c.Moves["5S"]; return m.Shot == null ? "5S" : "6S"; }

        void Settle()
        {
            Fighter a = P[0], b = P[1];
            if (a.F < a.Move.Startup) return;
            if (a.Duel == b.Duel) { StartClash(ClashCount + 1); return; }
            Fighter w = a.Duel > b.Duel ? a : b, l = w == a ? b : a;
            w.Duel = l.Duel = 0; l.Contact = Parried;
            Strike(new Contact { A = w, D = l, M = w.Move, Dir = l.X == w.X ? w.Face : l.X > w.X ? 1 : -1, X = (a.X + b.X) / 2, Y = 122, Melee = true });
        }

        readonly List<Contact> todo = new List<Contact>();

        void Contacts()
        {
            if (P[0].Dueling && P[1].Dueling) { Settle(); return; }
            var B = new[] { P[0].GetBoxes(), P[1].GetBoxes() };
            todo.Clear(); // collect first, apply after: simultaneous hits trade
            for (int i = 0; i < 2; i++)
            {
                Fighter a = P[i], d = P[1 - i];
                if (a.St != St.Attack || a.Contact > 0 || B[1 - i].Invulnerable || d.Evades(a.Move.Guard) || !B[i].Hit.HasValue) continue;
                var c = new Contact { A = a, D = d, M = a.Move, Dir = d.X == a.X ? a.Face : d.X > a.X ? 1 : -1, Melee = true };
                if (Meet(B[i].Hit.Value, B[1 - i].Hurt, ref c)) todo.Add(c);
            }
            foreach (var s in Shots)
            {
                if (B[1 - s.Owner].Invulnerable || P[1 - s.Owner].Evades(s.Move.Guard)) continue;
                var c = new Contact { A = P[s.Owner], D = P[1 - s.Owner], M = s.Move, Dir = Math.Sign(s.Vx) };
                if (Meet(s.Box, B[1 - s.Owner].Hurt, ref c)) { s.Life = 0; todo.Add(c); }
            }
            foreach (var c in todo) if (c.Melee && Clashes(c.A, c.D)) { StartClash(1); return; }
            if (todo.Count > 0) { foreach (var c in todo) Strike(c); return; } // strikes beat throws

            bool g0 = Grabs(0, B), g1 = Grabs(1, B);
            if (g0 && g1) BreakThrow();
            else if (g0 || g1)
            {
                Fighter a = P[g0 ? 0 : 1], d = P[g0 ? 1 : 0];
                if (d.TeleportReady) { Teleport(d, a, true); return; }
                d.ThrownBy = a.Move; a.Set(St.Throwing); d.Set(St.Thrown);
                d.Face = -a.Face; d.Combo = 0; d.ComboDamage = 0; d.Vx = d.Push = a.Vx = a.Push = 0;
                Emit(Ev.Grab, d.X, 120);
            }
        }

        bool Grabs(int i, Boxes[] B)
        {
            Fighter a = P[i], d = P[1 - i];
            return B[i].Grab.HasValue && a.Contact == 0 && !B[1 - i].Invulnerable && !d.Evades(Guard.Throw) && !d.Airborne && d.St != St.PreJump && d.St != St.Hit && d.St != St.Block
                && d.ThrowSafe == 0 && B[i].Grab.Value.Overlaps(B[1 - i].Push);
        }
    }
}
