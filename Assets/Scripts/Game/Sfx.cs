using System;
using System.Collections.Generic;
using UnityEngine;

namespace SquareUp
{
    /// <summary>Synthesised sound effects, so there are no audio files to manage.</summary>
    public class Sfx
    {
        const int Rate = 44100;
        readonly AudioSource source;
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        readonly System.Random rnd = new System.Random(1);
        public bool Mute;

        public Sfx(AudioSource s)
        {
            source = s;
            Add("swing1", 0.08f, d => Hiss(d, 1300, 0.35f)); Add("swing2", 0.14f, d => Hiss(d, 700, 0.6f));
            for (int p = 1; p <= 3; p++)
            {
                int q = p;
                Add("hit" + p, 0.14f + p * 0.05f, d => { Tone(d, 190 - q * 25, 45, 0.5f, 0); Hiss(d, 1400 - q * 250, 0.5f); });
            }
            Add("block", 0.07f, d => { Tone(d, 420, 260, 0.14f, 1); Hiss(d, 2600, 0.25f); });
            Add("parry", 0.3f, d => { Tone(d, 1320, 1240, 0.3f, 0); Tone(d, 1980, 1900, 0.18f, 0); Hiss(d, 3000, 0.2f); });
            Add("vanish", 0.16f, d => { Tone(d, 2400, 500, 0.24f, 0); Hiss(d, 4200, 0.4f); });
            Add("appear", 0.14f, d => { Tone(d, 600, 2200, 0.2f, 0); Hiss(d, 3200, 0.3f); });
            Add("armor", 0.16f, d => Tone(d, 240, 110, 0.22f, 1));
            Add("shoot", 0.16f, d => Tone(d, 300, 820, 0.22f, 0));
            Add("thud", 0.2f, d => Tone(d, 110, 38, 0.6f, 0));
            Add("clash", 0.12f, d => Tone(d, 900, 500, 0.22f, 0));
            Add("grab", 0.1f, d => Hiss(d, 500, 0.4f));
            Add("go", 0.22f, d => Tone(d, 520, 780, 0.25f, 0));
            Add("ko", 0.7f, d => Tone(d, 320, 40, 0.35f, 1));
        }

        void Add(string name, float seconds, Action<float[]> fill)
        {
            var data = new float[(int)(seconds * Rate)];
            fill(data);
            for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(data[i], -1, 1);
            var c = AudioClip.Create(name, data.Length, 1, Rate, false);
            c.SetData(data, 0); clips[name] = c;
        }
        static float Decay(int i, int n) => Mathf.Pow(0.002f, (float)i / n);
        static void Tone(float[] d, float from, float to, float vol, int square)
        {
            double ph = 0;
            for (int i = 0; i < d.Length; i++)
            {
                ph += from * Math.Pow(to / from, (double)i / d.Length) / Rate;
                double v = Math.Sin(ph * 2 * Math.PI); if (square == 1) v = Math.Sign(v);
                d[i] += (float)v * vol * Decay(i, d.Length);
            }
        }
        void Hiss(float[] d, float freq, float vol) // band-passed noise
        {
            float f = 2 * Mathf.Sin(Mathf.PI * freq / Rate), low = 0, band = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float high = (float)(rnd.NextDouble() * 2 - 1) - low - band; band += f * high; low += f * band;
                d[i] += band * vol * 1.6f * Decay(i, d.Length);
            }
        }

        public void Play(Event e)
        {
            string n = null;
            switch (e.Type)
            {
                case Ev.Swing: n = "swing" + e.Pow; break;
                case Ev.Hit: n = "hit" + e.Pow; break;
                case Ev.Dash: case Ev.AirJump: case Ev.Recover: n = "swing1"; break;
                case Ev.Block: n = "block"; break;
                case Ev.Parry: n = "parry"; break;
                case Ev.Vanish: n = "vanish"; break;
                case Ev.Appear: n = "appear"; break;
                case Ev.Armor: n = "armor"; break;
                case Ev.Shoot: n = "shoot"; break;
                case Ev.Stomp: case Ev.Thud: n = "thud"; break;
                case Ev.Clash: case Ev.Tech: n = "clash"; break;
                case Ev.Grab: n = "grab"; break;
                case Ev.Go: n = "go"; break;
                case Ev.Ko: n = "ko"; break;
            }
            if (n != null && !Mute) source.PlayOneShot(clips[n]);
        }
    }
}
