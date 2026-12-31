// Builds vertex-coloured meshes. Input is in source coordinates (Z up); output is Unity (Y up).
// The alpha byte of each vertex colour stores the material kind:
// 0 paint, 1 tinted by instance, 2 glass, 3 lamp, 4 hull (tinted), 5 matte.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace PortSimulator
{
    public struct P3
    {
        public float X, Y, Z;
        public P3(double x, double y, double z) { X = (float)x; Y = (float)y; Z = (float)z; }
        public static P3 operator +(P3 a, P3 b) => new P3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static P3 operator -(P3 a, P3 b) => new P3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static P3 operator *(P3 a, double s) => new P3(a.X * s, a.Y * s, a.Z * s);
        public static P3 Cross(P3 a, P3 b) => new P3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        public double Magnitude => Math.Sqrt(X * X + Y * Y + Z * Z);
        public P3 Normalized { get { double m = Magnitude; return this * (1 / (m > 0 ? m : 1)); } }
        public Vector3 ToUnity() => new Vector3(X, Z, Y);
    }

    public sealed class MeshBuilder
    {
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Color32> colors = new List<Color32>();
        readonly List<int> triangles = new List<int>();

        static Color32 Parse(string hex, int kind)
        {
            return new Color32(Convert.ToByte(hex.Substring(1, 2), 16), Convert.ToByte(hex.Substring(3, 2), 16),
                Convert.ToByte(hex.Substring(5, 2), 16), (byte)kind);
        }

        public void Tri(P3 a, P3 b, P3 c, int kind, string color, P3? na = null, P3? nb = null, P3? nc = null)
        {
            P3 flat = P3.Cross(b - a, c - a).Normalized;
            var col = Parse(color, kind);
            int start = vertices.Count;
            vertices.Add(a.ToUnity()); vertices.Add(b.ToUnity()); vertices.Add(c.ToUnity());
            normals.Add((na ?? flat).ToUnity()); normals.Add((nb ?? flat).ToUnity()); normals.Add((nc ?? flat).ToUnity());
            for (int i = 0; i < 3; i++) colors.Add(col);
            // Swapping Y and Z changes handedness, so the winding is reversed.
            triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 1);
        }

        public void Quad(P3 a, P3 b, P3 c, P3 d, int kind, string color)
        {
            Tri(a, b, c, kind, color);
            Tri(a, c, d, kind, color);
        }

        /// <summary>Six-sided solid. Bits of skip: 1 omits the bottom, 2 omits the top.</summary>
        public void Hex(P3[] v, int kind, string color, int skip = 0)
        {
            Action<int, int, int, int> face = (a, b, c, d) => Quad(v[a], v[b], v[c], v[d], kind, color);
            if ((skip & 1) == 0) face(3, 2, 1, 0);
            if ((skip & 2) == 0) face(4, 5, 6, 7);
            face(0, 1, 5, 4); face(1, 2, 6, 5); face(2, 3, 7, 6); face(3, 0, 4, 7);
        }

        public void Box(double x, double y, double z, double w, double d, double h, int kind, string color, int skip = 0)
        {
            double a = w / 2, b = d / 2, c = h / 2;
            Hex(new[]
            {
                new P3(x - a, y - b, z - c), new P3(x + a, y - b, z - c), new P3(x + a, y + b, z - c), new P3(x - a, y + b, z - c),
                new P3(x - a, y - b, z + c), new P3(x + a, y - b, z + c), new P3(x + a, y + b, z + c), new P3(x - a, y + b, z + c)
            }, kind, color, skip);
        }

        public void Beam(P3 from, P3 to, double width, double height, int kind, string color)
        {
            P3 x = (to - from).Normalized;
            P3 up = Math.Abs(x.Z) > 0.98f ? new P3(1, 0, 0) : new P3(0, 0, 1);
            P3 side = P3.Cross(x, up).Normalized, top = P3.Cross(side, x);
            P3 m = side * (height / 2), u = top * (width / 2);
            Func<P3, int, int, P3> at = (p, f, s) => p + m * f + u * s;
            Hex(new[]
            {
                at(from, -1, -1), at(from, 1, -1), at(to, 1, -1), at(to, -1, -1),
                at(from, -1, 1), at(from, 1, 1), at(to, 1, 1), at(to, -1, 1)
            }, kind, color);
        }

        public void Cylinder(P3 from, P3 to, double r0, double r1, int sides, int kind, string color, bool caps = true)
        {
            P3 axis = (to - from).Normalized;
            P3 up = Math.Abs(axis.Z) > 0.9f ? new P3(1, 0, 0) : new P3(0, 0, 1);
            P3 m = P3.Cross(axis, up).Normalized, u = P3.Cross(m, axis);
            Func<int, P3> ring = i =>
            {
                double a = (double)i / sides * Math.PI * 2;
                return m * Math.Cos(a) + u * Math.Sin(a);
            };
            for (int i = 0; i < sides; i++)
            {
                P3 a = ring(i), b = ring(i + 1);
                P3 s = from + a * r0, h = from + b * r0, f = to + a * r1, v = to + b * r1;
                Tri(s, v, f, kind, color, a, b, a);
                Tri(s, h, v, kind, color, a, b, b);
                if (!caps) continue;
                Tri(to, f, v, kind, color, axis, axis, axis);
                P3 back = axis * -1;
                Tri(from, h, s, kind, color, back, back, back);
            }
        }

        public void Rail(P3[] path, double height, string color, double thickness = 0.08, double spacing = 4)
        {
            var lift = new P3(0, 0, height);
            for (int i = 0; i + 1 < path.Length; i++)
            {
                P3 a = path[i], b = path[i + 1];
                int posts = Math.Max(1, (int)Math.Round((b - a).Magnitude / spacing));
                Beam(a + lift, b + lift, thickness, thickness, 0, color);
                for (int m = 0; m <= posts; m++)
                {
                    P3 p = a + (b - a) * ((double)m / posts);
                    Beam(p, p + lift, thickness, thickness, 0, color);
                }
            }
        }

        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
