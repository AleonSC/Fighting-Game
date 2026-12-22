using System;
using System.Collections.Generic;

namespace SquareUp
{
    /// <summary>
    /// Keeps two copies of a fight identical from inputs alone. Your own inputs apply after Delay
    /// frames; the opponent's are guessed until they arrive, and a wrong guess rewinds and replays.
    /// </summary>
    public class Rollback
    {
        public const int Delay = 2, MaxGuess = 8;
        const int Ring = 128, CheckEvery = 30;

        public readonly Sim Sim;
        public readonly int Me;
        public int Frame { get; private set; }                       // next frame to simulate
        public int LastLocal { get; private set; } = Delay - 1;      // newest frame with a local input
        public int LastRemote { get; private set; } = Delay - 1;     // newest frame with a real remote input
        public int Rewinds { get; private set; }

        /// <summary>Events to show and hear: this frame's, plus any a rewind revealed late.</summary>
        public readonly List<Event> Fresh = new List<Event>();

        readonly int[] local = new int[Ring], remote = new int[Ring], guessed = new int[Ring];
        readonly SimState[] saved = new SimState[Ring];
        readonly List<Event>[] events = new List<Event>[Ring];
        int wrong = int.MaxValue;

        // checksums of frames both sides have real inputs for
        int nextCheck = CheckEvery;
        readonly Dictionary<int, int> mine = new Dictionary<int, int>(), theirs = new Dictionary<int, int>();
        public int CheckFrame { get; private set; }
        public int CheckHash { get; private set; }
        public bool Desync { get; private set; }

        public Rollback(Sim sim, int me)
        {
            Sim = sim; Me = me;
            for (int i = 0; i < Ring; i++) events[i] = new List<Event>();
        }

        /// <summary>False when the opponent is too far behind to keep guessing.</summary>
        public bool CanAdvance => Frame - LastRemote <= MaxGuess;
        public int Local(int frame) => local[frame % Ring];

        public void AddRemote(int frame, int mask)
        {
            if (frame != LastRemote + 1 || frame >= Frame + Ring / 2) return; // already have it, or a gap that will be resent
            LastRemote = frame; remote[frame % Ring] = mask;
            if (frame < Frame && guessed[frame % Ring] != mask) wrong = Math.Min(wrong, frame);
        }

        public void Advance(int mask)
        {
            Fresh.Clear();
            Rewind();
            LastLocal = Frame + Delay; local[LastLocal % Ring] = mask;
            Simulate(false);
            Check();
        }

        void Rewind()
        {
            if (wrong >= Frame) { wrong = int.MaxValue; return; }
            int target = Frame; Frame = wrong; wrong = int.MaxValue; Rewinds++;
            Sim.Load(saved[Frame % Ring]);
            while (Frame < target) Simulate(true);
        }

        void Simulate(bool again)
        {
            int i = Frame % Ring, them = remote[Math.Min(Frame, LastRemote) % Ring]; // guess: still holding the same thing
            saved[i] = Sim.Save(); guessed[i] = them;
            if (Me == 0) Sim.Step(local[i], them); else Sim.Step(them, local[i]);
            foreach (var e in Sim.Events)
                if (!again || !events[i].Exists(o => o.Type == e.Type && o.Dir == e.Dir)) Fresh.Add(e);
            events[i].Clear(); events[i].AddRange(Sim.Events);
            Frame++;
        }

        void Check()
        {
            while (nextCheck < Frame && nextCheck <= LastRemote + 1)
            {
                CheckFrame = nextCheck; CheckHash = saved[nextCheck % Ring].Hash();
                mine[CheckFrame] = CheckHash; mine.Remove(CheckFrame - CheckEvery * 20); theirs.Remove(CheckFrame - CheckEvery * 20);
                Compare(CheckFrame); nextCheck += CheckEvery;
            }
        }
        public void AddCheck(int frame, int hash) { if (frame <= 0 || frame < nextCheck - CheckEvery * 10 || frame > nextCheck + CheckEvery * 10) return; theirs[frame] = hash; Compare(frame); }
        void Compare(int f) { if (mine.TryGetValue(f, out int a) && theirs.TryGetValue(f, out int b) && a != b) Desync = true; }
    }
}
