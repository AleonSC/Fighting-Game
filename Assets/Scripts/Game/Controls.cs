using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace SquareUp
{
    /// <summary>Turns keyboards and gamepads into input masks. Change the key maps here to rebind.</summary>
    public class Controls
    {
        static readonly Dictionary<Key, int> P1 = new Dictionary<Key, int>
        {
            { Key.A, Pad.L }, { Key.D, Pad.R }, { Key.W, Pad.U }, { Key.S, Pad.D },
            { Key.F, Pad.Light }, { Key.G, Pad.Heavy }, { Key.H, Pad.Special }, { Key.T, Pad.Throw },
            { Key.LeftShift, Pad.Dash }, { Key.Space, Pad.Dash }, { Key.Q, Pad.Weave },
        };
        static readonly Dictionary<Key, int> P2 = new Dictionary<Key, int>
        {
            { Key.LeftArrow, Pad.L }, { Key.RightArrow, Pad.R }, { Key.UpArrow, Pad.U }, { Key.DownArrow, Pad.D },
            { Key.Comma, Pad.Light }, { Key.Period, Pad.Heavy }, { Key.Slash, Pad.Special }, { Key.Semicolon, Pad.Throw },
            { Key.Numpad1, Pad.Light }, { Key.Numpad2, Pad.Heavy }, { Key.Numpad3, Pad.Special }, { Key.Numpad5, Pad.Throw },
            { Key.RightShift, Pad.Dash }, { Key.Numpad0, Pad.Dash }, { Key.RightCtrl, Pad.Weave }, { Key.Numpad4, Pad.Weave },
        };
        static readonly Dictionary<Key, int> SoloExtra = new Dictionary<Key, int>
        {
            { Key.J, Pad.Light }, { Key.K, Pad.Heavy }, { Key.L, Pad.Special }, { Key.I, Pad.Throw },
        };

        readonly int[] held = new int[2], fresh = new int[2]; // fresh keeps taps shorter than one frame
        readonly int[] blocked = new int[2];
        bool cleared;

        static void Read(Dictionary<Key, int> map, ref int held, ref int fresh)
        {
            var kb = Keyboard.current; if (kb == null) return;
            foreach (var e in map)
            {
                var k = kb[e.Key];
                if (k.isPressed) held |= e.Value;
                if (k.wasPressedThisFrame) fresh |= e.Value;
            }
        }
        static void Read(Gamepad p, ref int held, ref int fresh)
        {
            int h = 0, f = 0;
            void B(ButtonControl b, int bit) { if (b.isPressed) h |= bit; if (b.wasPressedThisFrame) f |= bit; }
            B(p.dpad.left, Pad.L); B(p.dpad.right, Pad.R); B(p.dpad.up, Pad.U); B(p.dpad.down, Pad.D);
            B(p.buttonWest, Pad.Light); B(p.buttonNorth, Pad.Heavy); B(p.rightShoulder, Pad.Heavy);
            B(p.buttonEast, Pad.Special); B(p.rightTrigger, Pad.Dash); B(p.leftTrigger, Pad.Weave); B(p.buttonSouth, Pad.Throw); B(p.leftShoulder, Pad.Throw);
            var s = p.leftStick.ReadValue();
            if (s.x < -0.45f) h |= Pad.L; if (s.x > 0.45f) h |= Pad.R; if (s.y > 0.5f) h |= Pad.U; if (s.y < -0.5f) h |= Pad.D;
            held |= h; fresh |= f;
        }

        /// <summary>Call once per rendered frame.</summary>
        public void Poll(bool two)
        {
            held[0] = held[1] = 0;
            Read(P1, ref held[0], ref fresh[0]);
            int other = two ? 1 : 0;
            Read(P2, ref held[other], ref fresh[other]);
            if (!two) Read(SoloExtra, ref held[0], ref fresh[0]);
            var pads = Gamepad.all;
            for (int i = 0; i < pads.Count && i < 2; i++)
            {
                int who = !two ? 0 : pads.Count > 1 ? i : 1; // one pad in a two player game goes to player 2
                if (two || i == 0) Read(pads[i], ref held[who], ref fresh[who]);
            }
            for (int i = 0; i < 2; i++) // the press that closed a menu must not also attack
            {
                if (cleared) { blocked[i] = held[i] & ~15; fresh[i] = 0; }
                blocked[i] &= held[i]; held[i] &= ~blocked[i];
            }
            cleared = false;
        }
        /// <summary>Call once per simulated frame.</summary>
        public int Take(int player) { int m = held[player] | fresh[player]; fresh[player] = 0; return m; }
        public void Clear() { fresh[0] = fresh[1] = 0; cleared = true; }

        public static bool Down(params Key[] keys)
        {
            var kb = Keyboard.current;
            if (kb != null) foreach (var k in keys) if (kb[k].wasPressedThisFrame) return true;
            return false;
        }
        /* typing, for the online address box */
        static string typed = ""; static Keyboard listening;
        static void OnText(char c) { if (!char.IsControl(c) && c != ' ' && typed.Length < 80) typed += c; }
        /// <summary>Applies this frame's typing, backspace and paste to the text.</summary>
        public static string Edit(string text)
        {
            var kb = Keyboard.current; if (kb == null) return text;
            if (listening != kb) { if (listening != null) listening.onTextInput -= OnText; kb.onTextInput += OnText; listening = kb; typed = ""; }
            bool command = kb[Key.LeftCtrl].isPressed || kb[Key.RightCtrl].isPressed || kb[Key.LeftMeta].isPressed || kb[Key.RightMeta].isPressed;
            if (command) { typed = ""; if (kb[Key.V].wasPressedThisFrame) text = (GUIUtility.systemCopyBuffer ?? "").Trim(); }
            text += typed; typed = "";
            if (kb[Key.Backspace].wasPressedThisFrame && text.Length > 0) text = command ? "" : text.Substring(0, text.Length - 1);
            return text.Length > 60 ? text.Substring(0, 60) : text;
        }
        public static void StopEditing() { if (listening != null) listening.onTextInput -= OnText; listening = null; typed = ""; }

        static bool AnyPad(System.Func<Gamepad, bool> f) { foreach (var p in Gamepad.all) if (f(p)) return true; return false; }
        public static bool Start => AnyPad(p => p.startButton.wasPressedThisFrame);
        public static bool Confirm => Down(Key.Enter, Key.NumpadEnter) || (listening == null && Down(Key.Space)) || AnyPad(p => p.buttonSouth.wasPressedThisFrame);
        public static Vector2 Nav
        {
            get
            {
                Vector2 v = Vector2.zero; bool letters = listening == null;
                if (Down(Key.LeftArrow) || (letters && Down(Key.A)) || AnyPad(p => p.dpad.left.wasPressedThisFrame || p.leftStick.left.wasPressedThisFrame)) v.x = -1;
                if (Down(Key.RightArrow) || (letters && Down(Key.D)) || AnyPad(p => p.dpad.right.wasPressedThisFrame || p.leftStick.right.wasPressedThisFrame)) v.x = 1;
                if (Down(Key.UpArrow) || (letters && Down(Key.W)) || AnyPad(p => p.dpad.up.wasPressedThisFrame || p.leftStick.up.wasPressedThisFrame)) v.y = -1;
                if (Down(Key.DownArrow) || (letters && Down(Key.S)) || AnyPad(p => p.dpad.down.wasPressedThisFrame || p.leftStick.down.wasPressedThisFrame)) v.y = 1;
                return v;
            }
        }
        /// <summary>True on click or tap, with the position in pixels from the top left.</summary>
        public static bool Click(out Vector2 at)
        {
            at = Vector2.zero; var p = Pointer.current;
            if (p == null) return false;
            at = p.position.ReadValue(); at.y = Screen.height - at.y;
            return p.press.wasPressedThisFrame;
        }
    }
}
