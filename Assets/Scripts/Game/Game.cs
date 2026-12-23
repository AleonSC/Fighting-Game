using System;
using System.Collections.Generic;
using System.Net;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SquareUp
{
    /// <summary>The game loop, menus and on-screen text. Creates itself when Play starts, in any scene.</summary>
    public class Game : MonoBehaviour
    {
        enum Mode { Cpu, Two, Training, Online }
        enum Card { None, Pause, Moves, Results, Lobby, Ended }
        enum Dummy { Stand, Crouch, Jump, Block, Fight }
        static readonly string[] DummyNames = { "stand", "crouch", "jump", "block all", "fight back" };

        const float Frame = 1f / 60f, H = View.H;

        Shapes g; View view; Sfx sfx; Camera cam; Font display, text;
        readonly Controls controls = new Controls();
        Sim sim; Cpu cpu;
        float W = 960, scale = 1, offX, offY, acc, pace = 1 / 60f;

        int[] pick = { 0, 1 };
        Mode mode; int level = 1; Dummy dummy; Card card; int moveTab;
        bool playing, paused, showBoxes, stepOnce, mute;
        Lobby lobby; NetGame net; string friend = "", ended = ""; bool rematch; int matchFrames;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindAnyObjectByType<Game>() == null) new GameObject("Square Up").AddComponent<Game>();
        }

        void Awake()
        {
            QualitySettings.vSyncCount = 1; Application.targetFrameRate = -1;
            Application.runInBackground = true; // an online match can't wait for you to tab back
            cam = Camera.main;
            if (cam == null) { cam = new GameObject("Camera").AddComponent<Camera>(); cam.tag = "MainCamera"; }
            if (FindAnyObjectByType<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();
            cam.orthographic = true; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Ink.Dark;
            cam.transform.SetPositionAndRotation(new Vector3(0, 0, -10), Quaternion.identity);

            g = new Shapes(); view = new View();
            gameObject.AddComponent<MeshFilter>().sharedMesh = g.Mesh;
            gameObject.AddComponent<MeshRenderer>().sharedMaterial = new Material(Resources.Load<Shader>("VertexColor"));
            transform.position = Vector3.zero;
            var src = gameObject.AddComponent<AudioSource>(); src.playOnAwake = false; src.spatialBlend = 0;
            sfx = new Sfx(src);
            display = Resources.Load<Font>("Fonts/DelaGothicOne-Regular"); text = Resources.Load<Font>("Fonts/Outfit-SemiBold");

            pick[0] = Mathf.Clamp(PlayerPrefs.GetInt("p1", 0), 0, 2); pick[1] = Mathf.Clamp(PlayerPrefs.GetInt("p2", 1), 0, 2);
            mode = (Mode)Mathf.Clamp(PlayerPrefs.GetInt("mode", 0), 0, 3); level = Mathf.Clamp(PlayerPrefs.GetInt("level", 1), 0, 2);
            sfx.Mute = mute = PlayerPrefs.GetInt("mute", 0) == 1;
            focus = "go";
        }

        void Save()
        {
            PlayerPrefs.SetInt("p1", pick[0]); PlayerPrefs.SetInt("p2", pick[1]); PlayerPrefs.SetInt("mode", (int)mode);
            PlayerPrefs.SetInt("level", level); PlayerPrefs.SetInt("mute", mute ? 1 : 0);
        }

        /* ---------- flow ---------- */
        void Begin()
        {
            if (mode == Mode.Online) { OpenLobby(); return; }
            bool training = mode == Mode.Training;
            sim = new Sim(Roster.All[pick[0]].Id, Roster.All[pick[1]].Id, training);
            cpu = new Cpu(level); showBoxes = training; paused = false; playing = true; card = Card.None; acc = 0;
            view.Reset(); controls.Clear(); ResetMeter(); Save();
        }
        void OpenLobby()
        {
            Hangup(); Save(); playing = false; card = Card.Lobby; focus = "call";
            lobby = new Lobby(pick[0], PlayerPrefs.GetString("friend", ""));
        }
        void Hangup() { lobby?.Dispose(); lobby = null; net = null; Controls.StopEditing(); }
        void OnDestroy() => Hangup();

        void UpdateLobby()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (Controls.Down(Key.Escape)) { ToMenu(); return; }
            lobby.Typed = Controls.Edit(lobby.Typed);
            lobby.Update(now);
            if (lobby.Net == null || lobby.Net.Status != NetStatus.Playing) return;
            // connected: the sim comes from the netcode
            net = lobby.Net; sim = net.Sim; friend = lobby.NameOf(net.Peer); Controls.StopEditing();
            if (lobby.Typed != "") PlayerPrefs.SetString("friend", lobby.Typed.Trim());
            showBoxes = false; paused = false; playing = true; rematch = false; matchFrames = 0; card = Card.None; acc = 0;
            view.Reset(); controls.Clear();
        }

        void TickOnline()
        {
            if (!net.Ready()) { view.Hold(); return; } // waiting for the other side: keep the presses for the next frame
            net.Advance((card == Card.None ? controls.Take(0) : 0) | (rematch ? Pad.Rematch : 0));
            foreach (var e in net.Roll.Fresh) sfx.Play(e);
            view.Tick(sim, net.Roll.Fresh, net.Roll.Rewinds);
            // only trust the result once it is too old to be rewound
            matchFrames = sim.Phase == Phase.Match ? matchFrames + 1 : 0;
            if (matchFrames == Rollback.MaxGuess + 2) { card = Card.Results; focus = "restart"; }
            else if (matchFrames == 0 && card == Card.Results) { card = Card.None; rematch = false; view.Reset(); controls.Clear(); }
        }
        void CheckConnection()
        {
            if (net == null || net.Status == NetStatus.Playing) return;
            ended = net.Status == NetStatus.Left ? $"{friend} left the match." : net.Status == NetStatus.Lost ? $"The connection to {friend} was lost."
                : "The two games stopped matching, so the match was ended.";
            lastMe = net.Me; Hangup(); card = Card.Ended; focus = "restart";
        }

        void ToMenu() { Hangup(); playing = false; card = Card.None; focus = "go"; }
        void Open(Card c) { card = c; paused = mode != Mode.Online; focus = "resume"; }
        void Resume() { if (card == Card.Ended || sim.Phase == Phase.Match) return; card = Card.None; paused = false; controls.Clear(); }
        void TogglePause()
        {
            if (card == Card.Results || card == Card.Ended) return;
            if (card != Card.None || paused) Resume(); else Open(Card.Pause);
        }
        void StepFrame() { if (!paused) paused = true; else stepOnce = true; }
        void ResetTraining() { bool b = showBoxes; Begin(); showBoxes = b; }

        void Update()
        {
            Layout();
            Navigate();
            if (card == Card.Lobby) UpdateLobby();
            if (net != null) { net.Poll(Time.realtimeSinceStartupAsDouble); CheckConnection(); }
            if (playing && card != Card.Ended)
            {
                Hotkeys();
                controls.Poll(mode == Mode.Two);
                float dt = Mathf.Min(0.1f, Time.unscaledDeltaTime);
                if (Mathf.Abs(dt - Frame) < 0.0012f) dt = Frame; // lock to 60 Hz displays: no dropped or doubled frames
                acc += dt; pace += (dt - pace) * 0.05f;
                int n = 0;
                while (acc >= Frame - 0.00001f && n++ < 5) { acc -= Frame; TickOnce(); }
                if (n >= 5) acc = 0;
            }
            Paint();
        }

        void OnApplicationFocus(bool on) { if (!on && playing && !paused && mode != Mode.Training && mode != Mode.Online) Open(Card.Pause); }

        void Hotkeys()
        {
            if (Controls.Down(Key.Escape, Key.P) || Controls.Start) TogglePause();
            if (card != Card.None) return;
            if (Controls.Down(Key.B)) showBoxes = !showBoxes;
            if (Controls.Down(Key.M)) ToggleMute();
            if (mode != Mode.Training) return;
            if (Controls.Down(Key.N)) StepFrame();
            if (Controls.Down(Key.R)) ResetTraining();
            if (Controls.Down(Key.V)) NextDummy();
        }
        void ToggleMute() { mute = !mute; sfx.Mute = mute; Save(); }
        void NextDummy() => dummy = (Dummy)(((int)dummy + 1) % 5);

        void TickOnce()
        {
            if (mode == Mode.Online) { if (net != null) TickOnline(); return; }
            if (paused && !stepOnce) { view.Hold(); return; }
            stepOnce = false;
            int a = controls.Take(0), b = mode == Mode.Two ? controls.Take(1) : mode == Mode.Cpu ? cpu.Think(sim, 1) : DummyInput();
            sim.Step(a, b);
            foreach (var e in sim.Events) sfx.Play(e);
            view.Tick(sim, sim.Events);
            if (mode == Mode.Training) Measure();
            foreach (var e in sim.Events) if (e.Type == Ev.Match) { Open(Card.Results); focus = "restart"; }
        }

        int DummyInput()
        {
            Fighter p = sim.P[1], o = sim.P[0]; int back = o.X < p.X ? Pad.R : Pad.L;
            switch (dummy)
            {
                case Dummy.Crouch: return Pad.D;
                case Dummy.Jump: return p.Airborne ? 0 : Pad.U;
                case Dummy.Block:
                    bool low = o.St == St.Attack && o.Move.Guard == Guard.Low;
                    foreach (var s in sim.Shots) low |= s.Ground;
                    return back | (low ? Pad.D : 0);
                case Dummy.Fight: return cpu.Think(sim, 1);
                default: return 0;
            }
        }

        /* ---------- training frame meter ---------- */
        enum Cell : byte { Empty, Free, Startup, Active, Recovery, Stun, Safe, Move }
        static readonly Color32[] CellColor = { new Color32(51, 16, 58, 255), new Color32(109, 74, 114, 255), new Color32(47, 201, 138, 255), Ink.HitBox, new Color32(63, 140, 255, 255), Ink.PushBox, Ink.White, new Color32(161, 132, 166, 255) };
        const int MeterLen = 80;
        readonly List<Cell>[] meter = { new List<Cell>(), new List<Cell>() };
        readonly Cell[] last = new Cell[2]; readonly int[] freeAt = new int[2];
        int ticks, quiet; bool contact; int? advantage; Move lastMove;

        void ResetMeter() { meter[0].Clear(); meter[1].Clear(); last[0] = last[1] = Cell.Free; freeAt[0] = freeAt[1] = ticks = quiet = 0; contact = false; advantage = null; lastMove = null; }

        static Cell Kind(Fighter p)
        {
            if (p.Free) return Cell.Free;
            if (p.St == St.Attack) return p.Part == Part.Startup ? Cell.Startup : p.Part == Part.Active ? Cell.Active : Cell.Recovery;
            if (p.St == St.Hit || p.St == St.Block || p.St == St.Thrown || (p.St == St.Air && !p.Invulnerable)) return Cell.Stun;
            return p.Invulnerable || p.Weaving ? Cell.Safe : Cell.Move;
        }
        void Measure()
        {
            foreach (var e in sim.Events) if (e.Type == Ev.Hit || e.Type == Ev.Block) { contact = true; advantage = null; }
            if (sim.Stop > 0) return;
            ticks++;
            Cell a = Kind(sim.P[0]), b = Kind(sim.P[1]);
            if (a != Cell.Free || b != Cell.Free)
            {
                if (quiet > 20) { meter[0].Clear(); meter[1].Clear(); }
                quiet = 0; meter[0].Add(a); meter[1].Add(b);
                foreach (var row in meter) if (row.Count > MeterLen) row.RemoveAt(0);
            }
            else quiet++;
            if (a == Cell.Free && last[0] != Cell.Free) freeAt[0] = ticks;
            if (b == Cell.Free && last[1] != Cell.Free) freeAt[1] = ticks;
            if (contact && a == Cell.Free && b == Cell.Free) { advantage = freeAt[1] - freeAt[0]; contact = false; }
            last[0] = a; last[1] = b;
            if (sim.P[0].St == St.Attack) { if (lastMove != sim.P[0].Move) advantage = null; lastMove = sim.P[0].Move; }
            for (int i = 0; i < 2; i++) if (sim.P[i].Free && sim.P[1 - i].Contact == 0) sim.P[i].Hp = sim.P[i].Char.Hp;
            foreach (var p in sim.P) if (p.Free) p.Meter = Sim.Stock * Sim.MaxCounters; // always ready to practise with
        }

        /* ---------- drawing ---------- */
        void Layout()
        {
            W = Mathf.Clamp(H * Screen.width / Mathf.Max(1, Screen.height), 900, 1200);
            scale = Mathf.Min(Screen.width / W, Screen.height / H);
            offX = (Screen.width - W * scale) / 2; offY = (Screen.height - H * scale) / 2;
            cam.orthographicSize = Screen.height / scale / 2;
        }

        void Paint()
        {
            g.Begin(W, H, 1 / scale);
            if (!playing)
            {
                g.Rect(0, 0, W, H, Ink.Sun);
                if (mode == Mode.Online) g.Circle(W * 0.74f, 306 - 96 * 1.02f, 108 * 1.02f, Ink.SunPale);
                for (int i = 0; i < (mode == Mode.Online ? 1 : 2); i++) View.Portrait(g, Roster.All[pick[i]], i, W * (i == 0 ? 0.26f : 0.74f), 306, 1.02f, Time.unscaledTime * 60);
            }
            else // displays above 60 Hz get frames in between
            { view.Draw(g, sim, W, showBoxes, pace < Frame * 0.9f ? Mathf.Clamp01(acc / Frame) : 1); Bars(); }
            // cover anything that spilled outside the frame
            const float far = 3000;
            g.Rect(-far, -far, far, 2 * far, Ink.Dark); g.Rect(W, -far, far, 2 * far, Ink.Dark); g.Rect(-far, -far, 2 * far, far, Ink.Dark); g.Rect(-far, H, 2 * far, far, Ink.Dark);
            g.End();
        }

        void Bars()
        {
            float w = W / 2 - 62; Color32 ink = showBoxes ? Ink.White : Ink.Dark;
            for (int i = 0; i < 2; i++)
            {
                var p = sim.P[i]; float x0 = i == 1 ? W - 16 - w : 16, hp = (float)p.Hp / p.Char.Hp;
                void Seg(float f, float h, Color32 c) => g.Rect(i == 1 ? x0 : x0 + w * (1 - f), 16, w * f, h, c); // drains toward the centre
                g.Rect(x0 - 4, 12, w + 8, 28, Ink.Dark);
                Seg(1, 20, Ink.Plum); Seg(view.Lag[i], 20, Ink.White); Seg(hp, 20, Ink.Main[i]); Seg(hp, 5, Ink.Light[i]);
                for (int n = 0; n < Sim.MaxCounters; n++) // counters
                {
                    float full = Mathf.Clamp01(p.Meter / (float)Sim.Stock - n), cx = i == 0 ? 16 + n * 48 : W - 58 - n * 48;
                    g.Rect(cx - 2, 67, 46, 13, Ink.Dark); g.Rect(cx, 69, 42, 9, Ink.Plum);
                    g.Rect(i == 0 ? cx : cx + 42 * (1 - full), 69, 42 * full, 9, full >= 1 ? Ink.ParryBox : Ink.Light[i]);
                }
                if (!sim.Endless) for (int r = 0; r < Sim.Wins; r++)
                {
                    float x = i == 1 ? x0 + 8 + r * 20 : x0 + w - 8 - r * 20;
                    if (sim.Won[i] > r) g.Circle(x, 54, 7, Ink.Main[i]);
                    g.Ring(x, 54, 7, 2.5f, ink);
                }
            }
            if (showBoxes) for (int i = 0; i < Legend.Length; i++) g.Rect(16 + LegendX[i], View.Floor - 23, 11, 11, LegendColor[i]);
            if (mode != Mode.Training) return;
            float cw = (W - 32) / MeterLen;
            for (int r = 0; r < 2; r++) for (int j = 0; j < MeterLen; j++) g.Rect(16 + j * cw, View.Floor + 14 + r * 19, cw - 1.5f, 16, CellColor[j < meter[r].Count ? (int)meter[r][j] : 0]);
        }
        static readonly string[] Legend = { "Hit", "Hurt", "Throw", "Push", "Parry", "Weave", "Invulnerable" };
        static readonly float[] LegendX = { 0, 48, 104, 170, 228, 288, 354 };
        static readonly Color32[] LegendColor = { Ink.HitBox, Ink.HurtBox, Ink.ThrowBox, Ink.PushBox, Ink.ParryBox, Ink.WeaveBox, Ink.White };

        /* ---------- text and buttons ----------
         * IMGUI only paints here. Clicks and focus are handled in Navigate() through the Input System. */
        class Button { public string Id; public Rect R; public Action Do; }
        readonly List<Button> buttons = new List<Button>(), building = new List<Button>();
        string focus = "go"; bool keyFocus;
        GUIStyle style;

        void Navigate()
        {
            if (Controls.Click(out var at))
            {
                var p = new Vector2((at.x - offX) / scale, (at.y - offY) / scale); keyFocus = false;
                foreach (var b in buttons) if (b.R.Contains(p)) { focus = b.Id; b.Do(); return; }
            }
            if (playing && card == Card.None) return; // the keys belong to the fighters
            var cur = buttons.Find(b => b.Id == focus) ?? (buttons.Count > 0 ? buttons[0] : null);
            if (cur == null) return;
            var nav = Controls.Nav;
            if (nav != Vector2.zero)
            {
                keyFocus = true; Button best = null; float score = 1e9f;
                foreach (var b in buttons)
                {
                    var d = b.R.center - cur.R.center; float along = Vector2.Dot(d, nav), across = Mathf.Abs(nav.x != 0 ? d.y : d.x);
                    if (b == cur || along < 4) continue;
                    if (along + across * 2.5f < score) { score = along + across * 2.5f; best = b; }
                }
                if (best != null) focus = best.Id;
            }
            else if (Controls.Confirm) { keyFocus = true; cur.Do(); }
        }

        Rect Px(float x, float y, float w, float h) => new Rect(offX + x * scale, offY + y * scale, w * scale, h * scale);
        void Fill(float x, float y, float w, float h, Color c, float r = 0) => GUI.DrawTexture(Px(x, y, w, h), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, c, 0, r * scale);
        /// <summary>anchor: -1 left, 0 centre, 1 right. y is the vertical middle of the line.</summary>
        void Label(string s, float x, float y, float size, Color c, int anchor = -1, bool big = false)
        {
            style.font = big ? display : text; style.fontSize = Mathf.Max(1, Mathf.RoundToInt(size * scale)); style.normal.textColor = c;
            style.alignment = anchor < 0 ? TextAnchor.MiddleLeft : anchor == 0 ? TextAnchor.MiddleCenter : TextAnchor.MiddleRight;
            GUI.Label(Px(anchor < 0 ? x : anchor == 0 ? x - 600 : x - 1200, y - size, 1200, size * 2), s, style);
        }
        void Btn(string id, string s, float x, float y, float w, float h, bool on, Color onColor, Action act, bool dark = false, float size = 16, bool big = false)
        {
            building.Add(new Button { Id = id, R = new Rect(x, y, w, h), Do = act });
            if (keyFocus && focus == id && (!playing || card != Card.None)) Fill(x - 4, y - 4, w + 8, h + 8, card != Card.None || !playing ? (Color)Ink.Light[0] : Color.white, 9);
            Color bg = on ? onColor : dark ? (Color)Ink.Plum : (Color)Ink.Paper;
            Fill(x, y, w, h, bg, 6);
            Label(s, x + w / 2, y + h / 2, size, bg.grayscale > 0.55f ? (Color)Ink.Dark : Color.white, 0, big);
        }

        void OnGUI()
        {
            if (UnityEngine.Event.current.type != EventType.Repaint) return;
            if (style == null) style = new GUIStyle { wordWrap = false, clipping = TextClipping.Overflow };
            building.Clear();
            if (!playing) { if (card == Card.Lobby) LobbyCard(); else Menu(); } else { Hud(); if (card == Card.None) Toolbar(); else Panel(); }
            buttons.Clear(); buttons.AddRange(building);
        }

        void Menu()
        {
            Label("Square Up", W / 2, 44, 52, Ink.Dark, 0, true);
            for (int i = 0; i < 2; i++)
            {
                float cx = W * (i == 0 ? 0.26f : 0.74f); int side = i; var c = Roster.All[pick[i]];
                if (i == 1 && mode == Mode.Online)
                {
                    Label("?", cx, 208, 110, Ink.Dark, 0, true); Label("Your friend", cx, 336, 28, Ink.Dark, 0, true); Label("Picks on their own computer", cx, 360, 16, Ink.Dark, 0);
                    continue;
                }
                Label(c.Name, cx, 336, 28, Ink.Dark, 0, true); Label(c.Style, cx, 360, 16, Ink.Dark, 0);
                for (int n = 0; n < 3; n++) { int k = n; Btn($"p{i}{n}", Roster.All[n].Name, cx - 142 + n * 97, 378, 90, 38, pick[i] == n, Ink.Main[i], () => { pick[side] = k; Save(); }); }
            }
            string[] modes = { "Vs CPU", "2 players", "Online", "Training" }; Mode[] order = { Mode.Cpu, Mode.Two, Mode.Online, Mode.Training };
            bool lv = mode == Mode.Cpu || mode == Mode.Training; float x = W / 2 - (lv ? 358 : 209);
            for (int n = 0; n < 4; n++) { var k = order[n]; Btn("m" + n, modes[n], x + n * 106, 432, 100, 38, mode == k, Ink.Dark, () => { mode = k; Save(); }); }
            if (lv) for (int n = 0; n < 3; n++) { int k = n; Btn("l" + n, Cpu.Levels[n], x + 448 + n * 91, 432, 85, 38, level == n, Ink.Dark, () => { level = k; Save(); }); }
            Btn("go", mode == Mode.Training ? "Train" : mode == Mode.Online ? "Connect" : "Fight", W / 2 - 95, 482, 190, 48, true, Ink.Dark, Begin, false, 23, true);
        }

        void Hud()
        {
            Color ink = showBoxes ? Color.white : (Color)Ink.Dark;
            string[] who = mode == Mode.Two ? new[] { "P1", "P2" } : mode == Mode.Cpu ? new[] { "You", "CPU" } : mode == Mode.Online ? (Me == 0 ? new[] { "You", friend } : new[] { friend, "You" }) : new[] { "You", "Dummy" };
            for (int i = 0; i < 2; i++)
            {
                float x = i == 0 ? 16 : W - 16; int anchor = i == 0 ? -1 : 1; var hurt = sim.P[1 - i];
                Label($"{sim.Chars[i].Name} ({who[i]})", x, 54, 17, ink, anchor);
                if (hurt.Combo > 1) { Label($"{hurt.Combo} hits", x, 104, 32, ink, anchor, true); Label($"{hurt.ComboDamage} damage", x, 134, 17, ink, anchor); }
            }
            if (!sim.Endless) Label(Mathf.CeilToInt(sim.Time / 60f).ToString(), W / 2, 28, 36, ink, 0, true);
            string big = sim.Phase == Phase.Intro ? (sim.PhaseT < 50 ? "Round " + sim.Round : "Ready") : sim.Phase == Phase.Over ? sim.Reason
                : sim.Phase == Phase.Fight && !sim.Endless && sim.Time > Sim.RoundFrames - 35 ? "Fight" : "";
            if (big != "" && card == Card.None)
            {
                for (int a = 0; a < 12; a++) Label(big, W / 2 + Mathf.Cos(a * Mathf.PI / 6) * 7, 205 + Mathf.Sin(a * Mathf.PI / 6) * 7, 82, Ink.Dark, 0, true);
                Label(big, W / 2, 205, 82, Color.white, 0, true);
            }
            if (card == Card.None && (sim.P[0].St == St.Clash || sim.P[0].Dueling))
            {
                string clash = sim.ClashCount > 1 ? "Clash x" + sim.ClashCount : "Clash";
                for (int a = 0; a < 8; a++) Label(clash, W / 2 + Mathf.Cos(a * Mathf.PI / 4) * 4, 130 + Mathf.Sin(a * Mathf.PI / 4) * 4, 46, Ink.Dark, 0, true);
                Label(clash, W / 2, 130, 46, Color.white, 0, true);
            }
            if (net != null && card == Card.None) Label(net.Waiting ? $"Waiting for {friend}..." : $"{Mathf.RoundToInt((float)net.Ping * 1000)} ms", W - 16, 521, 15, Color.white, 1);
            if (showBoxes) for (int i = 0; i < Legend.Length; i++) Label(Legend[i], 31 + LegendX[i], View.Floor - 17, 14, LegendColor[i]);
            if (mode != Mode.Training) return;
            string info = lastMove == null ? "Attack to see its frame data"
                : $"{lastMove.Name}: startup {lastMove.Startup}, active {lastMove.Active}, recovery {lastMove.Recovery}" + (advantage.HasValue ? $", advantage {(advantage > 0 ? "+" : "")}{advantage}" : "");
            Label(info, 16, View.Floor + 64, 16, Color.white);
            Cell[] key = { Cell.Startup, Cell.Active, Cell.Recovery, Cell.Stun };
            for (int i = 0; i < 4; i++) Label(key[i].ToString(), W - 262 + i * 70 + (i == 3 ? 12 : 0), View.Floor + 64, 15, CellColor[(int)key[i]]);
        }

        void Toolbar()
        {
            const float y = 508, h = 27; float x = 16; Color on = Ink.Sun;
            void Add(string id, string s, float w, bool lit, Action act) { Btn(id, s, x, y, w, h, true, lit ? on : (Color)Ink.Dark, act, true, 14); x += w + 6; }
            Add("pause", mode == Mode.Online ? "Menu (P)" : paused ? "Resume (P)" : "Pause (P)", 98, false, TogglePause);
            Add("boxes", "Hitboxes (B)", 106, showBoxes, () => showBoxes = !showBoxes);
            if (mode == Mode.Training)
            {
                Add("step", "Step frame (N)", 116, false, StepFrame);
                Add("reset", "Reset (R)", 84, false, ResetTraining);
                Add("dummy", $"Dummy: {DummyNames[(int)dummy]} (V)", 184, false, NextDummy);
            }
            if (mode != Mode.Online) Add("moves", "Moves", 66, false, () => { moveTab = pick[0]; Open(Card.Moves); });
            Add("mute", "Mute (M)", 82, mute, ToggleMute);
        }

        int lastMe; int Me => net != null ? net.Me : mode == Mode.Online ? lastMe : 0;

        void LobbyCard()
        {
            Fill(0, 0, W, H, Ink.Fade(Ink.Dark, 0.8f));
            const float pw = 640, ph = 460; float x = (W - pw) / 2, y = (H - ph) / 2; Color ink = Ink.Dark;
            Fill(x, y, pw, ph, Ink.Paper, 10); x += 26; float right = x + pw - 52;
            Label("Play online", x, y + 42, 32, ink, -1, true);
            var n = lobby.Net; double now = Time.realtimeSinceStartupAsDouble;
            Btn("menu", "Back", right - 90, y + 22, 90, 38, true, Ink.Plum, ToMenu);
            if (n == null) { Label(lobby.Problem, x, y + 100, 16, ink); return; }

            if (n.Status == NetStatus.WrongVersion)
            {
                Label("You and your friend have different versions of the game.", x, y + 100, 17, ink); Label("Both get the latest one, then try again.", x, y + 126, 17, ink); return;
            }
            if (n.Status == NetStatus.Calling)
            {
                string who = n.Peer.Address.Equals(lastCalled) ? lobby.Calling : lobby.NameOf(n.Peer);
                Label($"Calling {who}...", x, y + 110, 20, ink);
                if (now - lobby.CallingSince > 5) { Label("No answer yet. They need this Play online screen open.", x, y + 146, 16, ink); Label("If they do, their firewall may be blocking the game.", x, y + 170, 16, ink); }
                Btn("hang", "Stop calling", x, y + 210, 130, 42, true, Ink.Plum, n.Hang); return;
            }
            Label($"Your Tailscale address is {lobby.Address}", x, y + 90, 17, ink);
            Label("Friends can call you while this is open, or you can call them.", x, y + 115, 16, ink);
            Label("On your tailnet", x, y + 156, 18, ink);
            int shown = Mathf.Min(6, lobby.Devices.Count);
            if (shown == 0) Label("No other computers found. Type an address below instead.", x, y + 184, 16, ink);
            for (int i = 0; i < shown; i++)
            {
                var d = lobby.Devices[i]; string name = d.Name.Length > 20 ? d.Name.Substring(0, 19) + "..." : d.Name;
                Btn("d" + i, name, x + i % 3 * 198, y + 176 + i / 3 * 48, 190, 42, true, Ink.Plum, () => { lastCalled = d.Address; lobby.Call(d.Name, d.Address, Time.realtimeSinceStartupAsDouble); });
            }
            Label("Or type an address or device name", x, y + 306, 18, ink);
            Fill(x, y + 326, 448, 44, ink, 6); Fill(x + 2, y + 328, 444, 40, Color.white, 5);
            Label(lobby.Typed + (now % 1 < 0.5 ? "|" : ""), x + 14, y + 348, 17, ink);
            Btn("call", "Call", x + 458, y + 326, 130, 44, true, Ink.Main[0], () => { lastCalled = null; lobby.CallTyped(); });
            Label(lobby.Problem, x, y + 400, 16, ink);
        }
        IPAddress lastCalled;

        void Panel()
        {
            Fill(0, 0, W, H, Ink.Fade(Ink.Dark, 0.8f));
            float pw = card == Card.Moves ? 760 : 640, ph = card == Card.Moves ? 520 : card == Card.Pause ? 490 : 200, x = (W - pw) / 2, y = (H - ph) / 2;
            Fill(x, y, pw, ph, Ink.Paper, 10); x += 26;
            Color ink = Ink.Dark;
            if (card == Card.Moves) { MoveList(x, y, pw - 52); return; }
            string title = card == Card.Ended ? "Match over" : card == Card.Pause ? (mode == Mode.Online ? "Menu" : "Paused") : sim.Winner < 0 ? "Draw" : mode == Mode.Two ? $"Player {sim.Winner + 1} wins" : sim.Winner == Me ? "You win" : mode == Mode.Online ? "You lose" : "CPU wins";
            Label(title, x, y + 42, 32, ink, -1, true);
            float by = y + ph - 62, bx = x;
            void Add(string id, string s, float w, Action act) { Btn(id, s, bx, by, w, 40, false, ink, act, true); bx += w + 10; }
            if (card == Card.Ended) { Label(ended, x, y + 88, 18, ink); Add("restart", "Play online", 130, OpenLobby); Add("menu", "Main menu", 120, ToMenu); return; }
            if (card == Card.Results && mode == Mode.Online)
            {
                Label(rematch ? $"Waiting for {friend}..." : sim.Ready[1 - Me] ? $"{friend} wants a rematch." : $"{sim.Won[Me]} - {sim.Won[1 - Me]}", x, y + 88, 18, ink);
                if (!rematch) Add("restart", "Rematch", 110, () => rematch = true);
                Add("menu", "Leave", 90, ToMenu); return;
            }
            if (card == Card.Results)
            {
                Label($"{sim.Chars[0].Name} {sim.Won[0]} - {sim.Won[1]} {sim.Chars[1].Name}", x, y + 88, 18, ink);
                Add("restart", "Rematch", 110, Begin); Add("menu", "Change fighters", 160, ToMenu); return;
            }
            string[] lines = mode == Mode.Two
                ? new[] { "P1: WASD, F light, G heavy, H special, T throw, Left Shift dash, Q weave", "P2: arrows to move, then , light, . heavy, / special, ; throw", "P2: Right Shift dash, Right Ctrl weave. Numpad 1, 2, 3, 5, 0, 4 also work" }
                : new[] { "WASD or arrows to move", "F light, G heavy, H special, T throw (or J, K, L, I)", "Space or Shift to dash, hold Q to weave", "Gamepad: X light, Y heavy, B special, A throw, RT dash, LT weave" };
            float ly = y + 84;
            foreach (var s in lines) { Label(s, x, ly, 16, ink); ly += 23; }
            ly += 10;
            foreach (var s in new[] { "Hold away to block. Add down to block lows.", "Tap toward just before a hit lands to parry it.", "Dash to dodge, or to cut an attack short. Double tap and hold to sprint.",
                "Hold weave, then press down to duck or up to hop over lows and throws.", "Tap weave just before a hit to teleport behind them. Costs a counter.",
                "Press up in the air to double jump. Press throw to escape a throw.", "Knocked down or falling, press any attack fast to recover.", "Equal hits clash. Press again: the stronger hit wins.",
                "Lights cancel into heavies, heavies into specials. Uppercut, then hold up, to juggle.", "Glows: white block either way, green crouch, orange stand, purple can't." }) { Label(s, x, ly, 16, ink); ly += 23; }
            if (mode == Mode.Online) { Label("The match keeps going while this is open.", x + 250, y + 42, 15, ink); Add("resume", "Resume", 100, Resume); Add("menu", "Leave match", 130, ToMenu); return; }
            Add("resume", "Resume", 100, Resume); Add("moves", "Moves", 90, () => { moveTab = pick[0]; card = Card.Moves; }); Add("restart", "Restart", 100, Begin); Add("menu", "Change fighters", 160, ToMenu);
        }

        void MoveList(float x, float y, float w)
        {
            Color ink = Ink.Dark; var c = Roster.All[moveTab];
            Label("Moves", x, y + 34, 28, ink, -1, true);
            for (int n = 0; n < 3; n++) { int k = n; Btn("t" + n, Roster.All[n].Name, x + w - 288 + n * 97, y + 16, 90, 36, moveTab == n, Ink.Main[0], () => moveTab = k, true); }
            string[] head = { "Input", "Move", "Startup", "On hit", "On block", "Damage", "Block" };
            float[] col = { 0, 110, 330, 410, 500, 590, w };
            string Num(int? v) => v.HasValue ? (v > 0 ? "+" : "") + v : "-";
            void Row(string[] s, float ry) { for (int i = 0; i < s.Length; i++) Label(s[i], x + col[i], ry, 16, ink, i < 2 ? -1 : 1); }
            Row(head, y + 76);
            float r = y + 102;
            foreach (var id in c.Order)
            {
                var m = c.Moves[id];
                Fill(x, r - 13, w, 1, Ink.Fade(Ink.Dark, 0.2f));
                Row(new[] { m.Input, m.Name, m.Startup.ToString(), m.Knockdown || m.Launch > 0 ? "Down" : Num(m.OnHit), Num(m.OnBlock), m.Damage.ToString(),
                    m.Guard == Guard.Low ? "Crouching" : m.Guard == Guard.High ? "Standing" : m.Guard == Guard.Throw ? "No" : "Either" }, r);
                r += 26.5f;
            }
            Label("Startup is the frame a move first hits. On hit and on block: frames ahead (+) or behind (-).", x, y + 436, 14, ink);
            Btn("resume", "Back to the fight", x, y + 458, 170, 42, false, ink, Resume, true);
        }
    }
}
