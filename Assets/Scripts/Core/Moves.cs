using System.Collections.Generic;

namespace SquareUp
{
    /// <summary>Button and direction bits.</summary>
    public static class Pad
    {
        public const int L = 1, R = 2, U = 4, D = 8, Light = 16, Heavy = 32, Special = 64, Throw = 128, Dash = 256;
        public const int Rematch = 512; // online only: asks for another match
        public const int Weave = 1024; // hold, then down to duck or up to hop
        public const int Buttons = Light | Heavy | Special | Throw;
    }

    public enum Guard { Mid, Low, High, Throw }
    public enum Shape { Circle, Triangle, Square }

    /// <summary>
    /// Poses are 7 points as x,y pairs: hip, chest, head, front hand, back hand, front foot, back foot.
    /// x is forward, y is up, feet at 0. Everything you see AND every hitbox comes from these.
    /// </summary>
    public static class Pose
    {
        public const int Hip = 0, Chest = 2, Head = 4, HandF = 6, HandB = 8, FootF = 10, FootB = 12;
        public static readonly double[]
            Idle    = { 0,80, 4,126, 10,160, 40,128, 26,112, 24,0, -24,0 },
            Crouch  = { -4,44, 6,84, 14,114, 42,88, 28,74, 28,0, -26,0 },
            Jump    = { 0,88, 4,130, 10,162, 36,138, -18,118, 20,40, -14,28 },
            Block   = { -6,78, -6,124, -4,156, 26,152, 24,130, 22,0, -28,0 },
            BlockLow = { -8,42, -2,82, 2,110, 30,108, 28,88, 26,0, -28,0 },
            DuckBack = { -8,38, -14,66, -22,82, 14,84, 4,72, 26,0, -28,0 },
            DuckFront = { 4,36, 24,60, 42,74, 58,80, 34,66, 28,0, -28,0 },
            Hop     = { 0,122, 8,166, 18,196, 42,172, -20,166, 26,76, -12,70 },
            Run     = { 10,76, 28,114, 42,144, 46,106, -4,98, 30,0, -30,0 },
            RunBack = { -8,78, -14,122, -10,154, 26,126, 14,108, 28,0, -30,0 },
            Ball    = { 0,48, 12,76, 24,94, 34,58, 26,54, 22,30, 4,26 },
            Parry   = { 8,78, 14,124, 20,158, 62,150, -10,106, 34,0, -28,0 },
            Hit     = { -4,80, -16,122, -26,150, 10,108, -34,100, 22,0, -26,0 },
            HitLow  = { -8,42, -10,80, -18,106, 16,70, -34,66, 26,0, -28,0 },
            Air     = { 0,72, -18,100, -40,116, 8,128, -46,140, 42,66, 32,46 },
            Down    = { 0,10, -44,12, -74,18, -30,6, -62,4, 46,6, 40,4 },
            Dash    = { 8,74, 20,118, 30,148, 34,112, -10,106, 44,4, -34,8 },
            BackDash = { -6,78, 2,124, 8,156, 36,132, 22,114, 34,10, -30,4 },
            AirDash = { 8,84, 26,114, 42,138, 44,102, -12,108, -16,56, -40,44 },
            Win     = { 0,82, 0,130, 0,164, 34,196, -34,196, 22,0, -22,0 },
            Grab    = { 6,78, 16,122, 24,154, 60,130, 60,112, 30,0, -28,0 },
            Toss    = { 8,76, 22,116, 34,144, 74,96, 66,84, 34,0, -26,0 };

        public static double[] Mix(double[] a, double[] b, double t)
        {
            var r = new double[14];
            for (int i = 0; i < 14; i++) r[i] = a[i] + (b[i] - a[i]) * t;
            return r;
        }
    }

    public class Dash { public int From, To; public double Speed; }
    public class Hop { public int Frame; public double Vx, Vy; }
    public class Shot { public double X, Y, V, R; public int Life; public bool Ground; }

    /// <summary>
    /// One move. A move with Startup N first hits on its Nth frame.
    /// OnHit/OnBlock are frame advantage; stun is worked out from them. Airborne moves and
    /// projectiles set HitStun/BlockStun directly instead.
    /// </summary>
    public class Move
    {
        public string Id, Name, Input;
        public int Startup, Active, Recovery, Damage;
        public int? OnHit, OnBlock;
        public int HitStun, BlockStun, Push;
        public Guard Guard;
        public int Limb = Pose.HandF;       // the striking point of the pose
        public string Cancel = "";          // L: into lights, H: into heavies, S: into specials
        public bool Heavy, Special, Air, Low, Knockdown, Tech;
        public double Launch, Deep, Grab;   // Deep extends the hitbox down along a rising arm
        public int Land;                    // landing recovery after a Hop
        public int[] Invuln, Armor;         // first and last frame
        public Dash Go;
        public Hop Hop;
        public Shot Shot;
        public double[] Windup, Strike;
        public int Total => Startup + Active - 1 + Recovery;
        /// <summary>What wins a clash: light, then heavy, then special. 0 can't clash.</summary>
        public int Rank => Shot != null || Grab > 0 || Air ? 0 : Special ? 3 : Heavy ? 2 : 1;
        public Move Copy() => (Move)MemberwiseClone();
    }

    public class Character
    {
        public string Id, Name, Style;
        public Shape Shape;
        public int Hp, Slow;                // Slow adds startup to every normal
        public double Scale, Walk, Back, Jump, Dash, Power;
        public double Sprint => Walk * 2;
        public double SprintBack => Back * 1.9;
        public Dictionary<string, Move> Moves = new Dictionary<string, Move>();
        public List<string> Order = new List<string>();
    }

    public static class Roster
    {
        static Move[] Normals() => new[]
        {
            new Move { Id = "5L", Name = "Jab", Input = "L", Startup = 4, Active = 3, Recovery = 7, Damage = 30, OnHit = 5, OnBlock = 2, Push = 6, Cancel = "HS",
                Windup = new double[] { -4,80, -8,125, -4,158, -4,122, 32,120, 24,0, -26,0 }, Strike = new double[] { 2,79, 12,126, 20,158, 82,136, 22,114, 26,0, -26,0 } },
            new Move { Id = "2L", Name = "Low kick", Input = "Down L", Low = true, Startup = 5, Active = 3, Recovery = 9, Damage = 25, OnHit = 3, OnBlock = 0, Push = 6, Guard = Guard.Low, Limb = Pose.FootF, Cancel = "HS",
                Windup = new double[] { -10,44, -8,84, -2,114, 34,90, 20,74, 0,22, -28,0 }, Strike = new double[] { -6,42, -4,82, 2,112, 34,86, 16,72, 78,8, -26,0 } },
            new Move { Id = "5H", Name = "Roundhouse", Input = "H", Startup = 11, Active = 4, Recovery = 17, Damage = 80, OnHit = 4, OnBlock = -5, Push = 10, Limb = Pose.FootF, Cancel = "S", Heavy = true,
                Windup = new double[] { -8,80, -18,124, -20,157, 26,140, -34,112, 30,74, -20,0 }, Strike = new double[] { 14,84, -6,124, -14,154, 20,134, -26,104, 104,108, -4,0 } },
            new Move { Id = "6H", Name = "Hammer", Input = "Toward H", Startup = 20, Active = 3, Recovery = 18, Damage = 70, OnHit = 3, OnBlock = -6, Push = 8, Guard = Guard.High, Heavy = true,
                Windup = new double[] { -6,82, -8,130, -4,162, -8,196, 18,120, 20,0, -26,0 }, Strike = new double[] { 14,68, 34,104, 46,130, 86,82, 10,92, 40,0, -28,0 } },
            new Move { Id = "4H", Name = "Uppercut", Input = "Away H", Startup = 10, Active = 4, Recovery = 24, Damage = 70, OnHit = 0, OnBlock = -14, Push = 3, Cancel = "S", Heavy = true, Launch = 14, Deep = 84,
                Windup = new double[] { -6,50, 6,90, 18,118, -12,40, 30,96, 28,0, -26,0 }, Strike = new double[] { 8,86, 14,132, 10,164, 58,190, -14,112, 26,0, -18,0 } },
            new Move { Id = "2H", Name = "Sweep", Input = "Down H", Low = true, Startup = 13, Active = 4, Recovery = 22, Damage = 75, OnHit = 0, OnBlock = -12, Push = 6, Guard = Guard.Low, Limb = Pose.FootF, Heavy = true, Knockdown = true,
                Windup = new double[] { -14,46, -4,82, 0,112, 36,60, -38,78, -30,28, -24,0 }, Strike = new double[] { 14,34, -10,66, -18,94, 14,72, -36,30, 112,8, -20,0 } },
            new Move { Id = "jL", Name = "Air knee", Input = "Jump L", Air = true, Startup = 5, Active = 8, Recovery = 10, Damage = 35, HitStun = 14, BlockStun = 10, Push = 5, Guard = Guard.High, Limb = Pose.FootF, Cancel = "LH",
                Windup = new double[] { 0,88, 4,130, 10,162, 34,140, -18,118, 24,60, -14,30 }, Strike = new double[] { 4,86, 0,130, 6,162, 26,144, -24,116, 50,60, -16,24 } },
            new Move { Id = "jH", Name = "Air kick", Input = "Jump H", Air = true, Startup = 8, Active = 6, Recovery = 14, Damage = 70, HitStun = 20, BlockStun = 15, Push = 8, Guard = Guard.High, Limb = Pose.FootF, Heavy = true,
                Windup = new double[] { 0,88, 0,130, 4,162, 30,144, -22,120, 26,70, -10,40 }, Strike = new double[] { 6,86, -8,128, -10,160, 14,140, -40,124, 80,36, -4,48 } },
            new Move { Id = "T", Name = "Throw", Input = "T", Startup = 5, Active = 2, Recovery = 24, Damage = 110, Grab = 50, Tech = true, Guard = Guard.Throw, Windup = Pose.Idle, Strike = Pose.Grab },
        };

        public static readonly Character[] All = Build();
        /// <summary>Changes whenever any fighter or move does, so mismatched builds refuse to play each other.</summary>
        public static readonly int RulesHash = HashRules();
        static int HashRules()
        {
            var h = new Hash(); h.Add(7); // bump this when the rules in Sim change
            foreach (var c in All)
            {
                h.Add(c.Hp); h.Add(c.Scale); h.Add(c.Walk); h.Add(c.Back); h.Add(c.Jump); h.Add(c.Dash);
                foreach (var id in c.Order)
                {
                    var m = c.Moves[id];
                    foreach (int v in new[] { m.Startup, m.Active, m.Recovery, m.Damage, m.HitStun, m.BlockStun, m.Push, (int)m.Guard, m.Limb, m.Cancel.Length, m.Land }) h.Add(v);
                    h.Add(m.Launch); h.Add(m.Deep); h.Add(m.Grab);
                    if (m.Go != null) { h.Add(m.Go.From); h.Add(m.Go.To); h.Add(m.Go.Speed); }
                    if (m.Hop != null) { h.Add(m.Hop.Frame); h.Add(m.Hop.Vx); h.Add(m.Hop.Vy); }
                    if (m.Shot != null) { h.Add(m.Shot.X); h.Add(m.Shot.Y); h.Add(m.Shot.V); h.Add(m.Shot.R); h.Add(m.Shot.Life); }
                    foreach (var r in new[] { m.Invuln, m.Armor }) if (r != null) { h.Add(r[0]); h.Add(r[1]); }
                    foreach (var v in m.Windup) h.Add(v);
                    foreach (var v in m.Strike) h.Add(v);
                }
            }
            return h.Value;
        }

        public static Character Get(string id)
        {
            foreach (var c in All) if (c.Id == id) return c;
            return All[0];
        }

        static Character[] Build()
        {
            var dot = new Character { Id = "dot", Name = "Dot", Shape = Shape.Circle, Style = "Keeps you out", Hp = 1000, Scale = 1, Walk = 3.5, Back = 2.75, Jump = 4.5, Dash = 11, Power = 1 };
            var vee = new Character { Id = "vee", Name = "Vee", Shape = Shape.Triangle, Style = "Fast, stays close", Hp = 950, Scale = 0.92, Walk = 4.5, Back = 3.5, Jump = 5.5, Dash = 13.5, Power = 1.04 };
            var brick = new Character { Id = "brick", Name = "Brick", Shape = Shape.Square, Style = "Slow, grabs hard", Hp = 1000, Scale = 1.14, Walk = 2.75, Back = 2.25, Jump = 4, Dash = 10.5, Power = 1.11, Slow = 1 };

            Finish(dot,
                new Move { Id = "5S", Name = "Pulse", Input = "S", Startup = 14, Active = 1, Recovery = 30, Damage = 60, HitStun = 26, BlockStun = 21, Push = 9, Shot = new Shot { X = 78, Y = 112, V = 6, R = 17, Life = 200 },
                    Windup = new double[] { -8,76, -10,120, -6,152, -20,112, -26,104, 24,0, -30,0 }, Strike = new double[] { 8,74, 18,118, 26,148, 74,116, 70,106, 36,0, -30,0 } },
                new Move { Id = "6S", Name = "Shoulder skip", Input = "Toward S", Startup = 14, Active = 5, Recovery = 18, Damage = 80, OnHit = 0, OnBlock = -7, Push = 8, Knockdown = true, Go = new Dash { From = 4, To = 16, Speed = 10 },
                    Windup = new double[] { -6,64, -4,106, 4,136, -6,96, -16,90, 26,0, -28,0 }, Strike = new double[] { 10,72, 28,112, 32,146, 58,108, 0,92, 44,0, -38,0 } },
                new Move { Id = "2S", Name = "Rise", Input = "Down S", Startup = 5, Active = 10, Recovery = 18, Damage = 100, HitStun = 20, BlockStun = 14, Push = 5, Knockdown = true, Launch = 9, Deep = 96, Invuln = new[] { 1, 7 }, Hop = new Hop { Frame = 6, Vx = 2, Vy = 11 }, Land = 20,
                    Windup = new double[] { -2,46, 6,86, 14,116, 24,54, 18,80, 28,0, -26,0 }, Strike = new double[] { 6,84, 14,130, 8,162, 40,200, -18,110, 14,38, -8,10 } });

            Finish(vee,
                new Move { Id = "5S", Name = "Lunge", Input = "S", Startup = 13, Active = 4, Recovery = 17, Damage = 75, OnHit = 2, OnBlock = -4, Push = 9, Go = new Dash { From = 4, To = 14, Speed = 11 },
                    Windup = new double[] { -10,72, -14,116, -8,148, -30,110, 24,122, 24,0, -34,0 }, Strike = new double[] { 16,68, 34,110, 44,140, 104,114, -14,100, 52,0, -40,0 } },
                new Move { Id = "6S", Name = "Flip kick", Input = "Toward S", Startup = 20, Active = 8, Recovery = 10, Damage = 80, HitStun = 22, BlockStun = 15, Push = 8, Guard = Guard.High, Knockdown = true, Limb = Pose.FootF, Hop = new Hop { Frame = 5, Vx = 6, Vy = 10 }, Land = 12,
                    Windup = new double[] { 0,96, -14,64, -30,42, -34,72, -10,34, 4,146, 24,132 }, Strike = new double[] { 4,84, -10,124, -16,154, 12,132, -44,116, 74,52, 0,46 } },
                new Move { Id = "2S", Name = "Slide", Input = "Down S", Low = true, Startup = 9, Active = 10, Recovery = 16, Damage = 60, OnHit = 0, OnBlock = -13, Push = 7, Guard = Guard.Low, Knockdown = true, Limb = Pose.FootF, Go = new Dash { From = 3, To = 18, Speed = 9 },
                    Windup = new double[] { -4,40, -2,78, 6,106, 30,74, -20,60, 34,4, -24,0 }, Strike = new double[] { -4,20, -38,44, -52,68, -10,58, -54,8, 80,10, 30,6 } });

            Finish(brick,
                new Move { Id = "5S", Name = "Bulldoze", Input = "S", Startup = 18, Active = 5, Recovery = 22, Damage = 90, OnHit = 0, OnBlock = -9, Push = 10, Knockdown = true, Go = new Dash { From = 6, To = 21, Speed = 8 }, Armor = new[] { 3, 17 },
                    Windup = new double[] { -8,70, -10,112, -4,144, -6,104, -20,96, 24,0, -32,0 }, Strike = new double[] { 12,68, 34,106, 40,138, 66,104, 6,88, 48,0, -40,0 } },
                new Move { Id = "6S", Name = "Pile drop", Input = "Toward S", Startup = 8, Active = 2, Recovery = 38, Damage = 150, Grab = 66, Guard = Guard.Throw,
                    Windup = new double[] { -4,78, -4,124, 2,156, 20,160, -10,164, 24,0, -26,0 }, Strike = new double[] { 14,74, 28,116, 38,146, 82,124, 82,104, 44,0, -32,0 } },
                new Move { Id = "2S", Name = "Stomp", Input = "Down S", Startup = 17, Active = 1, Recovery = 27, Damage = 70, HitStun = 24, BlockStun = 20, Push = 6, Guard = Guard.Low, Knockdown = true, Limb = Pose.FootF, Shot = new Shot { X = 56, Y = 14, V = 8, R = 14, Life = 24, Ground = true },
                    Windup = new double[] { -4,84, -8,130, -4,162, 20,160, -34,150, 28,66, -18,0 }, Strike = new double[] { 4,66, 14,106, 22,134, 40,84, -20,80, 42,0, -26,0 } });

            return new[] { dot, vee, brick };
        }

        static void Finish(Character c, params Move[] specials)
        {
            var list = new List<Move>(Normals());
            foreach (var s in specials) { s.Special = true; list.Add(s); }
            foreach (var m in list)
            {
                if (!m.Special && m.Grab == 0)
                {
                    m.Startup += c.Slow;
                    m.Damage = (int)System.Math.Floor(m.Damage * c.Power + 0.5);
                }
                // advantage at first contact -> stun length
                if (m.OnHit.HasValue) m.HitStun = m.OnHit.Value + m.Total - m.Startup;
                if (m.OnBlock.HasValue) m.BlockStun = m.OnBlock.Value + m.Total - m.Startup;
                c.Moves[m.Id] = m; c.Order.Add(m.Id);
            }
        }
    }
}
