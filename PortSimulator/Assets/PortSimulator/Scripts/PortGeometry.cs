// Shapes of the quay, cranes, vehicles and ships (source coordinates, metres).
using System;
using UnityEngine;

namespace PortSimulator
{
    public static class PortGeometry
    {
        static P3 V(double x, double y, double z) => new P3(x, y, z);
        static double Clamp(double v, double a = 0, double b = 1) => v < a ? a : v > b ? b : v;
        static double Mix(double a, double b, double t) => a + (b - a) * t;
        static double Smooth(double a, double b, double v) { double n = Clamp((v - a) / (b - a)); return n * n * (3 - 2 * n); }
        const string White = "#ece8de";

        public static Mesh QuayCrane(bool boxGirder)
        {
            var m = new MeshBuilder();
            foreach (double a in new double[] { 3, 33 })
            {
                foreach (double b in new double[] { -8, 8 })
                {
                    m.Box(b, a, 21, 1.7, 1.5, 35, 0, White);
                    m.Box(b, a, 4.2, 2.1, 1.9, 1.6, 0, White);
                    m.Box(b, a, 2.2, 6.2, 0.8, 0.7, 0, White);
                    foreach (double r in new[] { -1.9, 1.9 })
                    {
                        m.Box(b + r, a, 1.45, 3, 0.9, 0.7, 0, "#e6ad1c");
                        m.Box(b + r, a, 0.55, 2.4, 0.5, 1, 5, "#2a2e31");
                    }
                }
                m.Box(0, a, 5.2, 14.6, 1.3, 1.8, 0, White);
                m.Box(0, a, 38.4, 17.6, 1.4, 2.1, 0, White);
                m.Beam(V(-7.4, a, 25), V(-0.2, a, 37.4), 0.6, 0.6, 0, White);
                m.Beam(V(7.4, a, 25), V(0.2, a, 37.4), 0.6, 0.6, 0, White);
            }
            foreach (double a in new double[] { -8, 8 })
            {
                m.Box(a, 18, 17, 1.2, 28.6, 1.8, 0, White);
                m.Box(a, 18, 38.4, 1.2, 30, 1.7, 0, White);
                m.Beam(V(a, 4, 18), V(a, 32, 37.4), 0.7, 0.7, 0, White);
                double side = a + Math.Sign(a) * 0.7;
                m.Rail(new[] { V(side, 4, 17.9), V(side, 32, 17.9) }, 1.1, "#d4d6d2");
            }
            Action<double, double> boom = (a, b) =>
            {
                foreach (double x in new[] { -3.2, 3.2 })
                {
                    if (boxGirder) m.Box(x, (a + b) / 2, 43.4, 1.1, b - a, 2.3, 0, White);
                    else
                    {
                        int cells = (int)Math.Round((b - a) / 3.8);
                        double step = (b - a) / cells;
                        m.Box(x, (a + b) / 2, 44.6, 0.6, b - a, 0.5, 0, White);
                        m.Box(x, (a + b) / 2, 42.35, 0.65, b - a, 0.55, 0, White);
                        for (int i = 0; i < cells; i++)
                        {
                            double f = a + i * step;
                            m.Beam(V(x, f, 42.5), V(x, f + step / 2, 44.5), 0.32, 0.32, 0, White);
                            m.Beam(V(x, f + step / 2, 44.5), V(x, f + step, 42.5), 0.32, 0.32, 0, White);
                        }
                    }
                    double u = Math.Sign(x);
                    m.Box(x + u * 1.2, (a + b) / 2, 42.7, 0.95, b - a, 0.1, 0, "#8b9296");
                    m.Rail(new[] { V(x + u * 1.65, a + 0.3, 42.75), V(x + u * 1.65, b - 0.3, 42.75) }, 1.1, "#d4d6d2", 0.09, 5);
                }
                for (double y = a + 0.6; y <= b; y += 7) m.Box(0, y, 44.5, 6.2, 0.5, 0.6, 0, White);
            };
            boom(-52, -3);
            boom(-2.4, 52);
            m.Box(0, -52.2, 43.3, 8, 0.5, 1.2, 0, White);
            foreach (double a in new double[] { -1, 1 })
            {
                m.Beam(V(a * 5.2, 3, 39.4), V(a * 2.3, 9, 65), 1.05, 1.05, 0, White);
                m.Beam(V(a * 5.2, 32.5, 39.4), V(a * 2.3, 10, 65), 0.8, 0.8, 0, White);
                foreach (double b in new double[] { -47, -22 }) m.Beam(V(a * 2.3, 9, 64.8), V(a * 3.2, b, 44.9), 0.38, 0.38, 0, White);
                m.Beam(V(a * 2.3, 10, 64.8), V(a * 3.2, 47, 44.9), 0.38, 0.38, 0, White);
            }
            foreach (var pair in new[] { new[] { 65, 5.8 }, new[] { 57, 7.2 }, new[] { 48.5, 9 } })
                m.Box(0, Mix(3, 9, (pair[0] - 39.4) / 25.6), pair[0], pair[1], 0.75, 0.85, 0, White);
            m.Box(0, 9.5, 66, 5.4, 2.6, 0.4, 0, "#8b9296");
            m.Box(0, 41, 48.2, 8.4, 13, 4.8, 0, boxGirder ? "#e4e5e1" : White);
            m.Box(0, 41, 50.8, 8.9, 13.5, 0.3, 0, "#9a9d9c");
            foreach (double a in new[] { 36.5, 39.5, 42.5, 45.5 })
                foreach (double b in new double[] { -1, 1 }) m.Box(b * 4.22, a, 48.4, 0.06, 1.5, 1, 2, "#10181d");
            m.Box(1.8, 41, 51.3, 2, 3, 1, 0, "#8b9296");
            int n = 0;
            for (double z = 3; z < 37; z += 3.4, n++)
                m.Beam(V(-10, n % 2 != 0 ? 29 : 25, z), V(-10, n % 2 != 0 ? 25 : 29, z + 3.4), 0.9, 0.14, 0, "#8b9296");
            foreach (double a in new[] { 23.6, 30.4 }) m.Box(-10, a, 20, 0.2, 0.2, 36, 0, White);
            for (double a = 6; a < 38; a += 8) m.Box(-9, 30.4, a, 1.6, 0.2, 0.2, 0, White);
            m.Cylinder(V(9.2, 33, 8.5), V(9.9, 33, 8.5), 1.9, 1.9, 14, 5, "#2a2e31");
            foreach (double a in new double[] { -44, -30, -14, 8, 28 })
                foreach (double b in new double[] { -1, 1 }) m.Box(b * 4.6, a, 42.1, 0.7, 0.5, 0.35, 3, "#ffedcc");
            return m.Build("QuayCrane");
        }

        public static Mesh Trolley()
        {
            var m = new MeshBuilder();
            m.Box(0, 0, 42.2, 7.2, 5, 0.5, 0, "#e6ad1c");
            m.Box(0, 0, 42.9, 4.6, 3.4, 0.9, 5, "#2a2e31");
            m.Box(2.7, -3.8, 41, 0.2, 0.2, 2, 0, "#e4e5e1");
            m.Box(2.7, -3.6, 39.2, 2.1, 2.5, 2.5, 0, "#e4e5e1");
            m.Box(2.7, -4.87, 39.1, 1.9, 0.08, 1.7, 2, "#10181d");
            m.Box(1.63, -3.8, 39.2, 0.06, 1.7, 1.3, 2, "#10181d");
            m.Box(3.77, -3.8, 39.2, 0.06, 1.7, 1.3, 2, "#10181d");
            return m.Build("Trolley");
        }

        public static Mesh Spreader()
        {
            var m = new MeshBuilder();
            foreach (double r in new[] { -0.4, 0.4 }) m.Box(0, r, 0.32, 11.89, 0.18, 0.3, 0, "#e6ad1c");
            foreach (double r in new double[] { -1, 1 }) m.Box(r * 5.975, 0, 0.28, 0.26, 2.44, 0.36, 0, "#e6ad1c");
            m.Box(0, 0, 0.65, 3.2, 1.7, 0.35, 5, "#2a2e31");
            m.Box(0, 0, 1.1, 3.4, 1.4, 0.55, 0, "#e6ad1c");
            return m.Build("Spreader");
        }

        public static Mesh Rope()
        {
            var m = new MeshBuilder();
            m.Box(0, 0, 0.5, 1, 1, 1, 5, "#2a2e31", 3);
            return m.Build("Rope");
        }

        public static Mesh YardCrane(bool first)
        {
            var m = new MeshBuilder();
            string c = first ? "#d2d5d2" : "#d9d6ca";
            foreach (double i in new double[] { -15, 15 })
            {
                foreach (double x in new[] { -4.4, 4.4 })
                {
                    m.Box(i, x, 10.4, 0.85, 0.95, 17.2, 0, c);
                    m.Box(i, x, 0.95, 0.9, 3.4, 0.9, 0, "#e6ad1c");
                    foreach (double a in new double[] { -1, 1 }) m.Box(i, x + a, 0.42, 0.6, 0.85, 0.85, 5, "#17191b");
                }
                m.Box(i, 0, 2, 0.95, 11.4, 1.1, 0, "#3a4147");
                m.Box(i, 0, 18.9, 1, 10.2, 1.1, 0, c);
                m.Beam(V(i, -4, 12), V(i, 0, 18.5), 0.36, 0.36, 0, c);
                m.Beam(V(i, 4, 12), V(i, 0, 18.5), 0.36, 0.36, 0, c);
            }
            foreach (double i in new double[] { -3, 3 })
            {
                m.Box(0, i, 20, 30.8, 0.85, 1.7, 0, c);
                m.Box(0, i * 1.42, 19.5, 30.6, 0.8, 0.1, 0, "#8b9296");
                m.Rail(new[] { V(-15.2, i * 1.55, 19.55), V(15.2, i * 1.55, 19.55) }, 1.1, "#d4d6d2", 0.08, 5);
            }
            foreach (double i in new[] { -15.2, 15.2 }) m.Box(i, 0, 20, 0.8, 6.8, 1.5, 0, c);
            m.Box(16.2, 0, 9, 1.6, 4.2, 2.8, 0, "#e4e5e1");
            foreach (double i in new double[] { -12, 12 })
                foreach (double x in new double[] { -5, 5 }) m.Box(i, x, 19.3, 0.5, 0.4, 0.3, 3, "#ffedcc");
            return m.Build("YardCrane");
        }

        public static Mesh YardTrolley()
        {
            var m = new MeshBuilder();
            m.Box(0, 0, 21.2, 4, 6.8, 0.45, 0, "#e6ad1c");
            m.Box(0, 0, 22, 3.2, 4.2, 1.2, 0, "#e4e5e1");
            return m.Build("YardTrolley");
        }

        public static Mesh Agv(bool first)
        {
            var m = new MeshBuilder();
            string body = first ? "#565e64" : "#4b5359", end = first ? "#dcddd8" : "#cfd1cd";
            m.Box(0, 0, 1.05, 14, 2.2, 0.55, 5, "#2a2e31");
            m.Box(0, 0, 1.52, 13.4, 2.9, 0.42, 0, body);
            foreach (double e in new double[] { -1, 1 })
            {
                m.Box(e * 6.75, 0, 1.12, 1.1, 2.9, 1.25, 0, end);
                m.Box(e * 7.32, 0, 1.05, 0.06, 2, 0.22, 3, "#fff2d9");
                foreach (double i in new[] { 3.2, 5 })
                    foreach (double x in new[] { -1.15, 1.15 }) m.Box(e * i, x, 0.52, 1, 0.45, 1, 5, "#17191b");
                m.Box(e * 6.1, 0, 1.74, 0.18, 2.3, 0.06, 5, "#2a2e31");
                foreach (double i in new[] { -1.4, 1.4 }) m.Box(e * 5.6, i, 1.86, 0.5, 0.14, 0.34, 0, "#e6ad1c");
                m.Box(e * 2, 0, 1.735, 3, 0.9, 0.03, 5, "#9fa3a2");
            }
            return m.Build("Agv");
        }

        public static Mesh Truck()
        {
            var m = new MeshBuilder();
            m.Box(-1, 0, 1.25, 12.6, 1.2, 0.4, 5, "#2a2e31");
            m.Box(6.35, 0, 2.35, 2.1, 2.44, 2.5, 1, "#e4e5e1");
            m.Box(5.9, 0, 3.8, 1.3, 2.3, 0.5, 1, "#e4e5e1");
            m.Box(7.42, 0, 2.85, 0.05, 2.2, 0.95, 2, "#10181d");
            foreach (double o in new[] { 6.4, 3.7, 2.5, -4.4, -5.7 })
                foreach (double r in new double[] { -1, 1 }) m.Box(o, r, 0.5, 0.95, 0.42, 0.95, 5, "#17191b");
            return m.Build("Truck");
        }

        public static Mesh Roof()
        {
            var m = new MeshBuilder();
            m.Box(0, 0, 0.5, 1, 1, 1, 1, "#e4e5e1", 1);
            return m.Build("Roof");
        }

        public static Mesh HatchCover()
        {
            var m = new MeshBuilder();
            m.Box(0, 0, -0.05, 12.35, 1, 0.8, 0, "#66726c");
            foreach (double r in new double[] { -4, 0, 4 }) m.Box(r, 0, 0.4, 0.25, 0.985, 0.14, 0, "#59645f");
            return m.Build("HatchCover");
        }

        public static Mesh Quay()
        {
            var m = new MeshBuilder();
            m.Quad(V(-14, 0, -9), V(852, 0, -9), V(852, 0, 0), V(-14, 0, 0), 5, "#8d877a");
            m.Box(419, 0.4, 0.12, 866, 0.8, 0.24, 5, "#b9b3a6");
            for (double n = -6; n < 852; n += 12) m.Box(n, -0.55, -1.6, 1.7, 1.1, 3.4, 5, "#17191b");
            for (double n = 0; n < 852; n += 24) m.Box(n, 1.4, 0.4, 0.7, 0.6, 0.8, 0, "#e6ad1c");
            foreach (double n in new double[] { 3, 33 }) m.Box(425, n, 0.05, 850, 0.16, 0.12, 5, "#5b5d5e");
            for (double n = 20; n < 850; n += 83)
                foreach (double e in new double[] { 128, 456 })
                {
                    m.Cylinder(V(n, e, 0), V(n, e, 31), 0.42, 0.2, 6, 0, "#9aa1a4", false);
                    m.Box(n, e, 31.4, 3.6, 3.6, 0.5, 0, "#b4babc");
                    foreach (double i in new double[] { -1, 1 })
                        foreach (double x in new double[] { -1, 1 }) m.Box(n + i * 1.4, e + x * 1.4, 31, 0.8, 0.8, 0.3, 3, "#fff0d0");
                }
            return m.Build("Quay");
        }

        // Half-width of the hull at distance x from the bow and depth z.
        static double HalfWidth(double length, double beam, double x, double z)
        {
            double e = Clamp(-z / 17), i = Smooth(0, 0.55, e);
            double keel = Mix(0, 7.5, Math.Pow(Clamp(-z / 9), 0.85)) * (z < -10 ? Mix(1, 0.75, Smooth(-10, -14, z)) : 1);
            double entry = Mix(0.115, 0.27, i) * length;
            double b = Clamp((x - keel) / entry);
            double r = Math.Pow(Math.Sin(b * Math.PI / 2), Mix(0.62, 0.95, i));
            double aft = (length - x) / length, u = Mix(0.02, 0.24, Smooth(0.25, 0.95, e)), s = Mix(0.84, 0.12, Smooth(0.3, 0.9, e));
            if (aft < u + 0.075) r *= Mix(s, 1, Math.Sqrt(Smooth(0, u + 0.075, aft)));
            return r * beam / 2 * (e > 0.8 ? Mix(1, 0.55, Smooth(0.8, 1, e)) : 1);
        }

        /// <summary>Half-width of the open hold under a hatch centred at x.</summary>
        public static double HoldHalfWidth(Ship ship, double x, double floor)
        {
            double a = Math.Min(ship.Beam / 2 - 1.2, ship.Rows * 2.55 / 2 + 0.2);
            foreach (double f in new[] { 0.25, 0.5, 0.75, 1 })
                a = Math.Min(a, Math.Min(HalfWidth(ship.Length, ship.Beam, x - 6.15, floor * f) - 0.7,
                    HalfWidth(ship.Length, ship.Beam, x + 6.15, floor * f) - 0.7));
            return Math.Max(0.5, a);
        }

        static double Sheer(double x) => 5.6 * Math.Pow(1 - Clamp(x / 24), 1.35);

        public static Mesh Hull(Ship ship)
        {
            double length = ship.Length, beam = ship.Beam;
            int bays = ship.Bays, rows = ship.Rows, tiers = ship.Tiers;
            const string hull = "#e4e5e1", deck = "#74483f", hold = "#5b4a42", steel = "#858c90";
            var m = new MeshBuilder();
            double[] depth = { 0, -1.6, -3.6, -6, -8.6, -11.5, -14 };
            var xs = new System.Collections.Generic.List<double>();
            for (int l = 0; l <= 13; l++) xs.Add(Math.Pow(l / 13.0, 1.6) * length * 0.3);
            for (int l = 1; l <= 5; l++) xs.Add(length * (0.3 + 0.46 * l / 5));
            for (int l = 1; l <= 8; l++) xs.Add(length * (0.76 + 0.24 * l / 8));
            int nx = xs.Count, nz = depth.Length;
            var grid = new P3[nx, nz];
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    double l = xs[i], z = depth[j], w = Sheer(l);
                    double a = Mix(0, 7.5, Math.Pow(Clamp(-z / 9), 0.85));
                    double s = Math.Max(l, 0) + a * (1 - Clamp(l / 30));
                    grid[i, j] = V(s, HalfWidth(length, beam, s, z), z == 0 ? w : z < -4 ? z : z + w * (1 + z / 4));
                }
            var normal = new P3[nx, nz];
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    P3 du = grid[Math.Min(i + 1, nx - 1), j] - grid[Math.Max(i - 1, 0), j];
                    P3 dv = grid[i, Math.Max(j - 1, 0)] - grid[i, Math.Min(j + 1, nz - 1)];
                    P3 h = P3.Cross(du, dv).Normalized;
                    normal[i, j] = h.Y < 0 ? h * -1 : h;
                }
            Func<P3, P3> E = p => V(p.X, -p.Y, p.Z);
            for (int i = 0; i + 1 < nx; i++)
                for (int j = 0; j + 1 < nz; j++)
                {
                    P3 w = grid[i, j], a = grid[i + 1, j], s = grid[i + 1, j + 1], d = grid[i, j + 1];
                    P3 q = normal[i, j], z = normal[i + 1, j], h = normal[i + 1, j + 1], k = normal[i, j + 1];
                    m.Tri(w, s, a, 4, hull, q, h, z);
                    m.Tri(w, d, s, 4, hull, q, k, h);
                    m.Tri(E(w), E(a), E(s), 4, hull, E(q), E(z), E(h));
                    m.Tri(E(w), E(s), E(d), 4, hull, E(q), E(h), E(k));
                }
            for (int j = 0; j + 1 < nz; j++) m.Quad(E(grid[nx - 1, j]), E(grid[nx - 1, j + 1]), grid[nx - 1, j + 1], grid[nx - 1, j], 4, hull);

            Func<double, double> y = l => HalfWidth(length, beam, l, 0);
            double inner = Math.Min(beam / 2 - 1.2, rows * 2.55 / 2 + 0.2);
            Action<double, double, double?> deckStrip = (l, end, gap) =>
            {
                int pieces = Math.Max(1, (int)Math.Ceiling((end - l) / 6));
                for (int s = 0; s < pieces; s++)
                {
                    double d = Mix(l, end, (double)s / pieces), q = Mix(l, end, (double)(s + 1) / pieces);
                    double z0 = Sheer(d) * 0.9, z1 = Sheer(q) * 0.9;
                    if (gap == null) m.Quad(V(d, -y(d), z0), V(q, -y(q), z1), V(q, y(q), z1), V(d, y(d), z0), 5, deck);
                    else
                        foreach (double side in new double[] { -1, 1 })
                        {
                            P3 a = V(d, side * gap.Value, 0), b = V(q, side * gap.Value, 0);
                            P3 c = V(q, side * Math.Max(gap.Value, y(q)), 0), e = V(d, side * Math.Max(gap.Value, y(d)), 0);
                            if (side > 0) m.Quad(a, b, c, e, 5, deck); else m.Quad(e, c, b, a, 5, deck);
                        }
                }
            };
            deckStrip(0.05, 20.35, null);
            deckStrip(20 + bays * 13 - 0.35, length, null);

            double floor = HoldOperations.HoldFloor;
            for (int bay = 0; bay < bays; bay++)
            {
                double x0 = 20 + bay * 13 + 0.35, x1 = x0 + 12.3;
                deckStrip(x0, x1, inner);
                if (bay + 1 < bays) m.Quad(V(x1, -y(x1), 0), V(x1 + 0.7, -y(x1), 0), V(x1 + 0.7, y(x1), 0), V(x1, y(x1), 0), 5, deck);
                double a = inner;
                foreach (double f in new[] { 0.25, 0.5, 0.75, 1 })
                    a = Math.Min(a, Math.Min(HalfWidth(length, beam, x0, floor * f) - 0.7, HalfWidth(length, beam, x1, floor * f) - 0.7));
                a = Math.Max(0.5, a);
                m.Quad(V(x0, a, 0), V(x1, a, 0), V(x1, a, floor), V(x0, a, floor), 5, hold);
                m.Quad(V(x0, -a, 0), V(x0, -a, floor), V(x1, -a, floor), V(x1, -a, 0), 5, hold);
                m.Quad(V(x0, -a, 0), V(x0, a, 0), V(x0, a, floor), V(x0, -a, floor), 5, hold);
                m.Quad(V(x1, -a, 0), V(x1, -a, floor), V(x1, a, floor), V(x1, a, 0), 5, hold);
                m.Quad(V(x0, -a, floor), V(x1, -a, floor), V(x1, a, floor), V(x0, a, floor), 5, hold);
            }
            foreach (double side in new double[] { -1, 1 }) m.Box(20 + bays * 6.5, side * (inner + 0.12), 0.45, bays * 13, 0.22, 0.9, 0, "#8b9296");
            for (int bay = 0; bay <= bays; bay++)
            {
                double x = 20 + bay * 13;
                foreach (double z in new[] { 3.3, 6.1 }) m.Box(x, 0, z, 0.62, 2 * inner + 1.2, 0.2, 0, steel);
                for (int r = 0; r <= rows; r += 3) m.Box(x, (Math.Min(r, rows) - rows / 2.0) * 2.55, 3.05, 0.28, 0.2, 6.1, 0, steel);
                foreach (double side in new double[] { -1, 1 }) m.Box(x, side * (inner + 0.75), 3.6, 0.62, 0.5, 7.2, 0, steel);
            }
            foreach (double side in new double[] { -1, 1 })
                for (int n = 0; n < 7; n++)
                {
                    double w = n * 2.5 + 0.05, a = w + 2.5;
                    P3 p0 = V(w, side * y(w), Sheer(w) * 0.9), p1 = V(a, side * y(a), Sheer(a) * 0.9);
                    P3 p2 = V(a, side * (y(a) + 0.05), Sheer(a) + 1.2), p3 = V(w, side * (y(w) + 0.05), Sheer(w) + 1.2);
                    m.Quad(p0, p1, p2, p3, 4, hull);
                }
            foreach (double side in new double[] { -1, 1 })
                for (int n = 0; n < 26; n++)
                {
                    double w = 17 + (length - 17.2) * n / 26, a = 17 + (length - 17.2) * (n + 1) / 26, s = Sheer(w), d = Sheer(a);
                    m.Quad(V(w, side * y(w), s), V(a, side * y(a), d), V(a, side * (y(a) + 0.02), d + 1.5), V(w, side * (y(w) + 0.02), s + 1.5), 4, hull);
                }
            m.Quad(V(length, -y(length), 0), V(length, y(length), 0), V(length, y(length), 1.5), V(length, -y(length), 1.5), 4, hull);
            m.Beam(V(16, -y(16) + 1, 1.2), V(18, 0, 1.2), 0.2, 3.2, 0, hull);
            m.Beam(V(16, y(16) - 1, 1.2), V(18, 0, 1.2), 0.2, 3.2, 0, hull);
            m.Box(8, 0, 7.5, 0.5, 0.5, 11, 0, hull);
            m.Box(8, 0, 10, 0.25, 3, 0.25, 0, hull);
            foreach (double l in new[] { -2.6, 2.6 }) m.Box(10, l, 2, 1.6, 2.6, 1.2, 0, "#3c6b52");

            // Accommodation block, bridge and funnel.
            double after = 20 + bays * 13 + 5, house = Math.Min(length - 11, Math.Max(after + 5, length - 16));
            double wide = beam * 0.8, g = 5.2, level = 2.75;
            const int floors = 8;
            for (int f = 0; f < floors; f++)
            {
                double dw = wide * (f < 2 ? 1 : 0.93), base_ = f * level;
                m.Box(house, 0, base_ + level / 2, 2 * g, dw, level, 0, hull, 3);
                m.Box(house, 0, base_ + level, 2 * g + 0.5, dw + 0.5, 0.16, 0, "#c9cbc8");
                if (f == 0) continue;
                for (double a = -dw / 2 + 2; a < dw / 2 - 1.4; a += 3.1)
                    foreach (double s in new double[] { -1, 1 }) m.Box(house + s * (g + 0.01), a, base_ + 1.5, 0.06, 1.5, 0.8, 2, "#10181d");
                for (double a = -g + 1.6; a < g - 1; a += 2.6)
                    foreach (double s in new double[] { -1, 1 }) m.Box(house + a, s * (dw / 2 + 0.01), base_ + 1.5, 1.3, 0.06, 0.8, 2, "#10181d");
            }
            double top = floors * level;
            m.Box(house - 1, 0, top + 0.06, 9.5, beam + 1.2, 0.16, 0, "#9a9d9c");
            m.Box(house - 0.6, 0, top + 1.7, 7.4, beam * 0.62, 3.3, 0, hull);
            m.Box(house - 0.6, 0, top + 1.95, 7.48, beam * 0.6, 1.6, 2, "#10181d", 3);
            m.Box(house - 0.6, 0, top + 1.95, 6.6, beam * 0.624, 1.6, 2, "#10181d", 3);
            foreach (double side in new double[] { -1, 1 }) m.Box(house - 2.4, side * (beam / 2 - 0.6), top + 0.75, 3.4, 1.9, 1.3, 0, hull);
            m.Box(house - 0.6, 0, top + 3.42, 8.2, beam * 0.66, 0.2, 0, hull);
            m.Box(house, 0, top + 7, 0.6, 0.6, 8, 0, hull);
            m.Box(house, 0, top + 6, 0.3, 5, 0.3, 0, hull);
            m.Box(house, 0, top + 8.4, 0.3, 3.4, 0.3, 0, hull);
            double funnel = Math.Min(length - 6.5, house + g + 3.4);
            m.Box(funnel, 0, (top + 2) / 2 - 3, 5, 9, top - 6, 0, hull);
            m.Hex(new[]
            {
                V(funnel - 2.6, -3.2, top - 7), V(funnel + 2.6, -3.2, top - 7), V(funnel + 2.6, 3.2, top - 7), V(funnel - 2.6, 3.2, top - 7),
                V(funnel - 1.9, -2.6, top + 3), V(funnel + 2.3, -2.6, top + 3), V(funnel + 2.3, 2.6, top + 3), V(funnel - 1.9, 2.6, top + 3)
            }, 1, hull);
            m.Box(funnel + 0.2, 0, top + 3.3, 4, 5.1, 0.9, 5, "#17191b");
            foreach (double side in new double[] { -1, 1 })
            {
                double c = side * (wide / 2 + 1);
                m.Hex(new[]
                {
                    V(house - 3.2, c - 1.1, 5.6), V(house + 3.2, c - 1.1, 5.6), V(house + 3.2, c + 1.1, 5.6), V(house - 3.2, c + 1.1, 5.6),
                    V(house - 2.6, c - 0.8, 8), V(house + 2.6, c - 0.8, 8), V(house + 2.6, c + 0.8, 8), V(house - 2.6, c + 0.8, 8)
                }, 0, "#ee5f1c");
            }
            return m.Build("Hull");
        }
    }
}
