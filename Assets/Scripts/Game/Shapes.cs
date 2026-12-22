using System.Collections.Generic;
using UnityEngine;

namespace SquareUp
{
    /// <summary>
    /// A tiny 2D painter. Shapes go into one mesh in draw order, in screen-like units (y down),
    /// with a one pixel soft edge so it needs no anti-aliasing setup.
    /// </summary>
    public class Shapes
    {
        struct Xf { public float A, B, C, D, E, F; }

        readonly List<Vector3> verts = new List<Vector3>(16384);
        readonly List<Color32> cols = new List<Color32>(16384);
        readonly List<int> tris = new List<int>(49152);
        readonly Stack<Xf> stack = new Stack<Xf>();
        readonly Vector2[] pts = new Vector2[96];
        int n;
        Xf m;
        float cx, cy, soft;
        public float Alpha = 1;
        public readonly Mesh Mesh;

        public Shapes()
        {
            Mesh = new Mesh { name = "Square Up", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            Mesh.MarkDynamic();
        }

        public void Begin(float width, float height, float pixel)
        {
            verts.Clear(); cols.Clear(); tris.Clear(); stack.Clear();
            cx = width / 2; cy = height / 2; soft = pixel; Alpha = 1;
            m = new Xf { A = 1, D = 1 };
        }

        public void End()
        {
            Mesh.Clear();
            Mesh.SetVertices(verts); Mesh.SetColors(cols); Mesh.SetTriangles(tris, 0);
            Mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10000);
        }

        /* transforms, same order as an HTML canvas */
        public void Save() => stack.Push(m);
        public void Restore() => m = stack.Pop();
        public void Translate(float x, float y) { m.E += m.A * x + m.C * y; m.F += m.B * x + m.D * y; }
        public void Scale(float x, float y) { m.A *= x; m.B *= x; m.C *= y; m.D *= y; }
        public void Rotate(float r)
        {
            float c = Mathf.Cos(r), s = Mathf.Sin(r);
            m = new Xf { A = m.A * c + m.C * s, B = m.B * c + m.D * s, C = m.C * c - m.A * s, D = m.D * c - m.B * s, E = m.E, F = m.F };
        }

        /* paths */
        public void Path() => n = 0;
        public void To(float x, float y) { if (n < pts.Length) pts[n++] = new Vector2(m.A * x + m.C * y + m.E, m.B * x + m.D * y + m.F); }
        void Arc(float x, float y, float rx, float ry, float from, float sweep, int steps)
        {
            for (int i = 0; i <= steps; i++) { float a = from + sweep * i / steps; To(x + Mathf.Cos(a) * rx, y + Mathf.Sin(a) * ry); }
        }

        int Vert(Vector2 p, Color32 c) { verts.Add(new Vector3(p.x - cx, cy - p.y, 0)); cols.Add(c); return verts.Count - 1; }
        void Quad(int a, int b, int c, int d) { tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(a); tris.Add(c); tris.Add(d); }
        Color32 Tint(Color32 c) { c.a = (byte)(c.a * Mathf.Clamp01(Alpha)); return c; }

        /// <summary>Fills the path. It must be visible from its centre, which every shape here is.</summary>
        public void Fill(Color32 color)
        {
            if (n < 3) return;
            color = Tint(color);
            var clear = color; clear.a = 0;
            Vector2 mid = Vector2.zero; float area = 0;
            for (int i = 0; i < n; i++) { Vector2 a = pts[i], b = pts[(i + 1) % n]; mid += a; area += a.x * b.y - b.x * a.y; }
            float side = area > 0 ? 1 : -1;
            int c = Vert(mid / n, color), first = verts.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 e0 = (pts[i] - pts[(i + n - 1) % n]).normalized, e1 = (pts[(i + 1) % n] - pts[i]).normalized;
                Vector2 nrm = (new Vector2(e0.y, -e0.x) + new Vector2(e1.y, -e1.x)).normalized * side;
                Vert(pts[i], color); Vert(pts[i] + nrm * soft, clear);
            }
            for (int i = 0; i < n; i++)
            {
                int a = first + i * 2, b = first + (i + 1) % n * 2;
                tris.Add(c); tris.Add(a); tris.Add(b);
                Quad(a, b, b + 1, a + 1);
            }
        }

        public void Rect(float x, float y, float w, float h, Color32 c)
        {
            Path(); To(x, y); To(x + w, y); To(x + w, y + h); To(x, y + h);
            c = Tint(c);
            int a = Vert(pts[0], c); Vert(pts[1], c); Vert(pts[2], c); Vert(pts[3], c);
            Quad(a, a + 1, a + 2, a + 3);
        }
        public void Frame(float x, float y, float w, float h, float t, Color32 c)
        {
            Rect(x, y, w, t, c); Rect(x, y + h - t, w, t, c); Rect(x, y + t, t, h - 2 * t, c); Rect(x + w - t, y + t, t, h - 2 * t, c);
        }
        public void Circle(float x, float y, float r, Color32 c) => Ellipse(x, y, r, r, c);
        public void Ellipse(float x, float y, float rx, float ry, Color32 c)
        {
            int steps = Mathf.Clamp((int)(Mathf.Max(rx, ry) * 0.6f) + 14, 14, 90);
            Path();
            for (int i = 0; i < steps; i++) { float a = Mathf.PI * 2 * i / steps; To(x + Mathf.Cos(a) * rx, y + Mathf.Sin(a) * ry); }
            Fill(c);
        }
        public void RoundRect(float x, float y, float w, float h, float r, Color32 c)
        {
            r = Mathf.Min(r, Mathf.Min(w, h) / 2 - 0.01f); const float q = Mathf.PI / 2;
            Path();
            Arc(x + w - r, y + r, r, r, -q, q, 6); Arc(x + w - r, y + h - r, r, r, 0, q, 6);
            Arc(x + r, y + h - r, r, r, q, q, 6); Arc(x + r, y + r, r, r, 2 * q, q, 6);
            Fill(c);
        }
        /// <summary>A thick line with round ends.</summary>
        public void Line(float ax, float ay, float bx, float by, float width, Color32 c)
        {
            float a = Mathf.Atan2(by - ay, bx - ax), r = width / 2;
            Path();
            Arc(bx, by, r, r, a - Mathf.PI / 2, Mathf.PI, 9); Arc(ax, ay, r, r, a + Mathf.PI / 2, Mathf.PI, 9);
            Fill(c);
        }
        /// <summary>A tapering, fading band through the points: thin and clear at the first, full at the last.</summary>
        public void Ribbon(List<Vector2> p, float thin, float thick, Color32 c)
        {
            if (p.Count < 2) return;
            c = Tint(c); int first = verts.Count;
            for (int i = 0; i < p.Count; i++)
            {
                Vector2 d = (p[Mathf.Min(i + 1, p.Count - 1)] - p[Mathf.Max(i - 1, 0)]).normalized, side = new Vector2(-d.y, d.x);
                float f = (float)i / (p.Count - 1), h = (thin + (thick - thin) * f) / 2;
                Color32 k = c, clear = c; k.a = (byte)(c.a * Mathf.Sqrt(f)); clear.a = 0;
                Vector2 At(Vector2 v) => new Vector2(m.A * v.x + m.C * v.y + m.E, m.B * v.x + m.D * v.y + m.F);
                Vert(At(p[i] - side * (h + soft)), clear); Vert(At(p[i] - side * h), k); Vert(At(p[i] + side * h), k); Vert(At(p[i] + side * (h + soft)), clear);
            }
            for (int i = 0; i + 1 < p.Count; i++) for (int k = 0; k < 3; k++) { int a = first + i * 4 + k; Quad(a, a + 4, a + 5, a + 1); }
        }
        public void Curve(float ax, float ay, float qx, float qy, float bx, float by, float width, Color32 c)
        {
            float px = ax, py = ay;
            for (int i = 1; i <= 7; i++)
            {
                float t = i / 7f, u = 1 - t, x = u * u * ax + 2 * u * t * qx + t * t * bx, y = u * u * ay + 2 * u * t * qy + t * t * by;
                Line(px, py, x, y, width, c); px = x; py = y;
            }
        }
        public void Ring(float x, float y, float r, float width, Color32 c)
        {
            c = Tint(c); var clear = c; clear.a = 0;
            const int steps = 40; int first = verts.Count; float h = Mathf.Max(0.5f, width / 2);
            for (int i = 0; i < steps; i++)
            {
                float a = Mathf.PI * 2 * i / steps; var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); var p = new Vector2(x, y);
                Vert(p + d * (r - h - soft), clear); Vert(p + d * (r - h), c); Vert(p + d * (r + h), c); Vert(p + d * (r + h + soft), clear);
            }
            for (int i = 0; i < steps; i++) for (int k = 0; k < 3; k++) { int a = first + i * 4 + k, b = first + (i + 1) % steps * 4 + k; Quad(a, b, b + 1, a + 1); }
        }
        public void Burst(float x, float y, int points, float inner, float outer, float turn, Color32 c)
        {
            Path();
            for (int i = 0; i < points * 2; i++) { float a = turn + i * Mathf.PI / points, r = i % 2 == 1 ? inner : outer * (i % 4 == 0 ? 0.7f : 1); To(x + Mathf.Cos(a) * r, y + Mathf.Sin(a) * r); }
            Fill(c);
        }
        /// <summary>Everything between a height line and the floor.</summary>
        public void Hill(float width, float floor, float height, float amp, float length, float offset, Color32 c)
        {
            var clear = c; clear.a = 0; int prev = -1;
            Vector2 At(float px, float py) => new Vector2(m.A * px + m.C * py + m.E, m.B * px + m.D * py + m.F);
            for (float x = -204; x <= width + 204; x += 12)
            {
                float a = (x + offset) / length, y = height - amp * (Mathf.Sin(a) + 0.45f * Mathf.Sin(a * 2.3f + 1));
                int i = Vert(At(x, y - soft), clear); Vert(At(x, y), c); Vert(At(x, floor), c);
                if (prev >= 0) { Quad(prev, i, i + 1, prev + 1); Quad(prev + 1, i + 1, i + 2, prev + 2); }
                prev = i;
            }
        }
    }
}
