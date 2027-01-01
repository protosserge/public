// Places every object of the port for the current simulation time.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace PortSimulator
{
    /// <summary>Which machines stay bright in the x-ray views.</summary>
    public sealed class Highlight
    {
        public bool On;
        public readonly HashSet<int> Cranes = new HashSet<int>(), Agvs = new HashSet<int>(),
            Yard = new HashSet<int>(), Trucks = new HashSet<int>();
        public void Clear() { Cranes.Clear(); Agvs.Clear(); Yard.Clear(); Trucks.Clear(); }
    }

    public sealed class PortRenderer
    {
        static readonly string[] Palette = { "#9c2129", "#c03a2c", "#d8632c", "#1d4a97", "#2c6bc0", "#1b3362", "#4d92c8", "#2c8a53", "#4ea36a", "#99a0a5", "#d9dad6", "#e39c3c", "#dab63c" };
        static readonly int[] Weights = { 15, 9, 6, 12, 9, 6, 4, 9, 4, 7, 10, 4, 2 };
        static readonly string[] HullColors = { "#1d2f45", "#27303c", "#1f4450", "#2b2f3a" };
        static readonly string[] CabColors = { "#d8d9d5", "#8d8a84", "#5b6166", "#b9b4a8", "#e6e6e2", "#3d4347" };

        readonly PortData data;
        public readonly Highlight Highlight = new Highlight();
        /// <summary>Colours that replace a container's paint while it is highlighted.</summary>
        public readonly Dictionary<int, Color32> Marks = new Dictionary<int, Color32>();

        readonly Color[] paint;
        public readonly HoldOperations Holds;
        Color[] holdPaint;
        readonly float[] seed;
        readonly List<Vector3> extraBoxes = new List<Vector3>();
        readonly List<Color> extraPaint = new List<Color>();
        readonly List<Vector2> extraCranes = new List<Vector2>();

        readonly InstanceBatch containers, quay, craneA, craneB, trolley, spreader, rope, yardS, yardO, yardTrolley, agvK, agvV, truck, cover, roofs;
        readonly InstanceBatch[] hulls;
        readonly InstanceBatch[] all;

        // mulberry32, so that colours match from run to run
        static Func<double> Random(uint state)
        {
            return () =>
            {
                unchecked
                {
                    state += 1831565813u;
                    uint o = state;
                    o = (o ^ (o >> 15)) * (o | 1u);
                    o ^= o + (o ^ (o >> 7)) * (o | 61u);
                    return (o ^ (o >> 14)) / 4294967296.0;
                }
            };
        }

        static Color Hex(string s) { Color c; ColorUtility.TryParseHtmlString(s, out c); return c; }

        public PortRenderer(PortData data, double[][] roofList, Material solid, Material container, Mesh cube)
        {
            this.data = data;
            Holds = new HoldOperations(data);
            containers = new InstanceBatch(cube, container);
            Func<Mesh, InstanceBatch> make = mesh => new InstanceBatch(mesh, solid);
            quay = make(PortGeometry.Quay());
            craneA = make(PortGeometry.QuayCrane(true));
            craneB = make(PortGeometry.QuayCrane(false));
            trolley = make(PortGeometry.Trolley());
            spreader = make(PortGeometry.Spreader());
            rope = make(PortGeometry.Rope());
            yardS = make(PortGeometry.YardCrane(true));
            yardO = make(PortGeometry.YardCrane(false));
            yardTrolley = make(PortGeometry.YardTrolley());
            agvK = make(PortGeometry.Agv(true));
            agvV = make(PortGeometry.Agv(false));
            truck = make(PortGeometry.Truck());
            cover = make(PortGeometry.HatchCover());
            roofs = new InstanceBatch(PortGeometry.Roof(), solid, false);

            hulls = new InstanceBatch[data.Ships.Length];
            var shapes = new Dictionary<string, Mesh>();
            for (int i = 0; i < data.Ships.Length; i++)
            {
                var s = data.Ships[i];
                string key = string.Join(",", s.Length, s.Beam, s.Bays, s.Rows, s.Tiers);
                Mesh mesh;
                if (!shapes.TryGetValue(key, out mesh)) shapes[key] = mesh = PortGeometry.Hull(s);
                hulls[i] = make(mesh);
            }

            var list = new List<InstanceBatch> { containers, quay, craneA, craneB, trolley, spreader, rope, yardS, yardO, yardTrolley, agvK, agvV, truck, cover };
            list.AddRange(hulls);
            all = list.ToArray();

            var colors = new List<Color>();
            for (int i = 0; i < Palette.Length; i++)
                for (int n = 0; n < Weights[i]; n++) colors.Add(Hex(Palette[i]));
            var random = Random(3);
            Func<Color> pick = () =>
            {
                var f = colors[(int)(random() * colors.Count)];
                float grey = f.r * 0.3f + f.g * 0.55f + f.b * 0.15f;
                float gain = (float)(0.8 + 0.16 * random());
                return new Color(Mathf.Lerp(grey, f.r, 0.8f) * gain, Mathf.Lerp(grey, f.g, 0.8f) * gain, Mathf.Lerp(grey, f.b, 0.8f) * gain);
            };
            paint = new Color[data.BoxCount];
            seed = new float[data.BoxCount];
            for (int i = 0; i < data.BoxCount; i++)
            {
                paint[i] = pick();
                seed[i] = (float)random();
            }

            holdPaint = new Color[Holds.Boxes.Count];
            for (int i = 0; i < holdPaint.Length; i++) holdPaint[i] = pick();

            // Static stacks in yard blocks that the recording does not use.
            var fill = Random(11);
            foreach (var block in new[] { new double[] { -88, 161, 330 }, new[] { -52.8, 161, 375 }, new double[] { -17.6, 161, 400 },
                         new[] { 404.8, 161, 240 }, new double[] { 440, 161, 240 }, new[] { 475.2, 161, 240 } })
            {
                double s = block[0], h = block[1], f = block[2];
                if (Array.Exists(data.Blocks, b => Math.Abs(b[0] - s) < 8 && b[1] < f)) continue;
                for (double v = h + 6.5; v < f; v += 13)
                    for (int row = 0; row < 10; row++)
                    {
                        if (ShortStorage.Reserved(s, v)) continue;
                        int height = fill() < 0.2 ? 0 : (int)Math.Floor(fill() * 4.4);
                        for (int u = 0; u < height; u++)
                        {
                            extraBoxes.Add(new Vector3((float)(s + 5.1 + (row + 0.5) * 2.5), (float)((u + 0.5) * 2.59 + 0.05), (float)v));
                            extraPaint.Add(pick());
                        }
                    }
                extraCranes.Add(new Vector2((float)(s + 17.6), (float)(h + (f - h) * (0.5 + 0.5 * fill()))));
            }

            foreach (var r in roofList)
            {
                double distance = Math.Sqrt((r[0] - 400) * (r[0] - 400) + (r[1] - 200) * (r[1] - 200));
                if (distance < 1500) continue;
                float shade = (float)((r[6] + r[7] + r[8]) / 3 * 0.4);
                var tint = new Vector4((float)(r[6] * 0.35 + shade) / 255f, (float)(r[7] * 0.35 + shade) / 255f, (float)(r[8] * 0.35 + shade * 1.04) / 255f, 0);
                roofs.Add(Place(r[0], r[1], 0, r[4], r[2], r[3], r[5]), tint);
            }
        }

        /// <summary>Transform from source coordinates: heading h about the vertical, scale along x, y and up.</summary>
        static Matrix4x4 Place(double x, double y, double z, double h = 0, double sx = 1, double sy = 1, double sz = 1)
        {
            return Matrix4x4.TRS(new Vector3((float)x, (float)z, (float)y), Quaternion.AngleAxis((float)(-h * 180 / Math.PI), Vector3.up),
                new Vector3((float)sx, (float)sz, (float)sy));
        }

        static Vector4 Lit(float level) => new Vector4(1, 1, 1, level);

        float Level(HashSet<int> set, int index, float dim) => !Highlight.On || set.Contains(index) ? 1 : dim;

        void AddContainer(int box, double x, double y, double z, double heading)
        {
            double length = (data.BoxKind[box] & 1) != 0 ? PortData.ShortLength : PortData.LongLength;
            Color c = paint[box];
            Color32 mark;
            bool marked = Marks.TryGetValue(box, out mark);
            if (marked) c = mark;
            var tint = new Vector4(c.r, c.g, c.b, marked || !Highlight.On ? 1 : 0);
            containers.Add(Place(x, y, z, heading, length, 2.438, 2.585), tint, new Vector4((float)length, seed[box], 0, 0));
        }

        public void Update(double time, float cameraDistance)
        {
            data.SetTime(time);
            Holds.Apply(time);
            foreach (var batch in all) batch.Clear();
            data.Dirty.Clear();

            quay.Add(Place(0, 0, 0), Lit(Highlight.On ? 0 : 1));

            var carried = new Dictionary<int, int>(); // carrier kind -> container
            for (int b = 0; b < data.BoxCount; b++)
            {
                int loc = data.Loc[b], k = data.SlotKind[loc];
                if (k <= 15)
                {
                    double x = data.SlotX[loc], y = data.SlotY[loc], z = data.SlotZ[loc];
                    double heading = (k == 0 ? Math.PI / 2 : 0) + (seed[b] > 0.5f ? Math.PI : 0);
                    if (k > 0)
                    {
                        var ship = data.ShipStates[k - 1];
                        if (ship == null) continue;
                        ship.Value.ToWorld(x, y, out x, out y);
                        z += ship.Value.Z;
                        heading += ship.Value.H;
                    }
                    AddContainer(b, x, y, z, heading);
                }
                else if (k != 255)
                {
                    carried[k] = b;
                    if (k < 200) { var p = data.Agvs[k - 100]; AddContainer(b, p.X, p.Y, 3.055, p.H); }
                    else if (k < 300) { var p = data.QuayCranes[k - 200]; AddContainer(b, p.X, p.Y, p.Z - 1.295, 0); }
                    else if (k < 400) { var p = data.YardCranes[k - 300]; AddContainer(b, p.X, p.Y, p.Z - 1.295, Math.PI / 2); }
                    else
                    {
                        Pose p;
                        if (data.ActiveTrucks.TryGetValue(k - 1000, out p)) AddContainer(b, p.X - Math.Cos(p.H), p.Y - Math.Sin(p.H), 2.815, p.H);
                    }
                }
            }
            for (int i = 0; i < extraBoxes.Count; i++)
            {
                var p = extraBoxes[i];
                var c = extraPaint[i];
                containers.Add(Place(p.x, p.z, p.y, Math.PI / 2, 12.19, 2.438, 2.585), new Vector4(c.r, c.g, c.b, Highlight.On ? 0 : 1),
                    new Vector4(12.19f, (i % 97) / 97f, 0, 0));
            }

            // Spreader length: half when the box under it is a 20 ft one.
            Func<int, double> width = carrier =>
            {
                int box;
                return carried.TryGetValue(carrier, out box) && (data.BoxKind[box] & 1) != 0 ? 0.5 : 1;
            };

            double thickness = Math.Max(0.08, cameraDistance * 0.00045);
            for (int i = 0; i < data.Ships.Length; i++)
            {
                var s = data.ShipStates[i];
                if (s == null) continue;
                var tint = (Vector4)Hex(HullColors[(data.Ships[i].ColorIndex + (i % 4 == 3 ? 3 : 0)) % 4]);
                tint.w = Highlight.On ? 0 : 1;
                hulls[i].Add(Place(s.Value.X, s.Value.Y, s.Value.Z, s.Value.H), tint);
            }
            for (int i = 0; i < data.QuayCraneCount; i++)
            {
                var p = data.QuayCranes[i];
                float level = Level(Highlight.Cranes, i, 0.27f);
                (data.QuayCraneType[i] != 0 ? craneB : craneA).Add(Place(p.X, 0, 0), Lit(level));
                trolley.Add(Place(p.X, p.Y, 0), Lit(level));
                spreader.Add(Place(p.X, p.Y, p.Z, 0, width(200 + i)), Lit(level));
                double z = p.Z + 1.3;
                foreach (var o in new[] { new[] { -1.3, -0.6 }, new[] { 1.3, -0.6 }, new[] { -1.3, 0.6 }, new[] { 1.3, 0.6 } })
                    rope.Add(Place(p.X + o[0], p.Y + o[1], z, 0, thickness, thickness, Math.Max(0.1, 42 - z)), Lit(level));
            }
            for (int i = 0; i < data.YardCraneCount; i++)
            {
                var p = data.YardCranes[i];
                double cx = data.YardCraneX[i];
                float level = Level(Highlight.Yard, i, 0.27f);
                (data.YardCraneType[i] != 0 ? yardO : yardS).Add(Place(cx, p.Y, 0), Lit(level));
                yardTrolley.Add(Place(p.X, p.Y, 0), Lit(level));
                spreader.Add(Place(p.X, p.Y, p.Z, Math.PI / 2, width(300 + i)), Lit(level));
                double z = p.Z + 1.3;
                foreach (var o in new[] { new[] { -0.6, -1.3 }, new[] { 0.6, -1.3 }, new[] { -0.6, 1.3 }, new[] { 0.6, 1.3 } })
                    rope.Add(Place(p.X + o[0], p.Y + o[1], z, 0, thickness * 1.15, thickness * 1.15, Math.Max(0.1, 21 - z)), Lit(level));
            }
            foreach (var c in extraCranes) yardS.Add(Place(c.x, c.y, 0), Lit(Highlight.On ? 0 : 1));
            for (int i = 0; i < data.AgvCount; i++)
            {
                var p = data.Agvs[i];
                (data.AgvType[i] != 0 ? agvV : agvK).Add(Place(p.X, p.Y, 0, p.H), Lit(Level(Highlight.Agvs, i, 0)));
            }
            foreach (var pair in data.ActiveTrucks)
            {
                var p = pair.Value;
                var tint = (Vector4)Hex(CabColors[pair.Key % 6]);
                tint.w = Level(Highlight.Trucks, pair.Key, 0);
                truck.Add(Place(p.X, p.Y, 0, p.H), tint);
            }
            AddStorageCranes(time, thickness);
            AddCovers(time);
            AddHoldCargo(time);
        }

        // Cranes of the free yard blocks, which store the second containers of the short pairs.
        void AddStorageCranes(double time, double thickness)
        {
            var tint = Lit(Highlight.On ? 0 : 1);
            var storage = Holds.Storage;
            for (int i = 0; i < storage.CraneCount; i++)
            {
                var p = storage.Crane(i, time);
                yardS.Add(Place(storage.CraneX(i), p.Y, 0), tint);
                yardTrolley.Add(Place(p.X, p.Y, 0), tint);
                spreader.Add(Place(p.X, p.Y, p.Z, Math.PI / 2, 0.5), tint);
                double z = p.Z + 1.3;
                foreach (var o in new[] { new[] { -0.6, -1.3 }, new[] { 0.6, -1.3 }, new[] { -0.6, 1.3 }, new[] { 0.6, 1.3 } })
                    rope.Add(Place(p.X + o[0], p.Y + o[1], z, 0, thickness * 1.15, thickness * 1.15, Math.Max(0.1, 21 - z)), tint);
            }
        }

        void AddHoldCargo(double time)
        {
            var truckTint = Lit(Highlight.On ? 0 : 1);
            for (int i = 0; i < Holds.Boxes.Count; i++)
            {
                var b = Holds.Boxes[i];
                Pose? carrier = null, position = null;
                if (Holds.InShip(b, time))
                {
                    var s = data.ShipStates[b.Ship];
                    if (s != null) position = new Pose(s.Value.X + b.X, s.Value.Y + b.Y, s.Value.Z + b.Z);
                    // A truck may already be on its way for this container.
                    Holds.Unloaded(b, time, out carrier);
                }
                else if (Holds.Carried(b, time))
                {
                    Holds.Unloaded(b, time, out carrier);
                    var q = data.QuayCranes[Holds.Crane(b)];
                    position = new Pose(q.X, q.Y, q.Z - 1.295);
                }
                else position = Holds.Unloaded(b, time, out carrier);

                if (carrier != null) agvK.Add(Place(carrier.Value.X, carrier.Value.Y, 0, carrier.Value.H), truckTint);
                if (position == null) continue;
                var p = position.Value;
                var c = b.Short ? paint[(b.Partner * 7 + 13) % paint.Length] : holdPaint[i];
                double length = b.Short ? PortData.ShortLength : PortData.LongLength;
                containers.Add(Place(p.X, p.Y, p.Z, p.H, length, 2.438, 2.585), new Vector4(c.r, c.g, c.b, Highlight.On ? 0 : 1),
                    new Vector4((float)length, (i % 89) / 89f, 0, 0));
            }
        }

        void AddCovers(double time)
        {
            var tint = Lit(Highlight.On ? 0 : 1);
            foreach (var c in data.Covers)
            {
                var moved = Holds.CoverPose(c, time);
                if (moved != null)
                {
                    cover.Add(Place(moved.Value.X, moved.Value.Y, moved.Value.Z, 0, 1, c.Width), tint);
                    continue;
                }
                CoverEvent last = null;
                foreach (var e in c.Events)
                {
                    if (e.Time <= time) last = e; else break;
                }
                string where = last == null ? "H" : last.Where;
                if (where == "H" || where == "O")
                {
                    bool home = where == "H";
                    var s = data.ShipStates[home ? c.Ship : (int)last.Args[0]];
                    if (s == null) continue;
                    double x = home ? c.X : last.Args[1], y = home ? c.Y : last.Args[2];
                    double wx, wy;
                    s.Value.ToWorld(x, y, out wx, out wy);
                    cover.Add(Place(wx, wy, s.Value.Z + (home ? 0.5 : 1.5), s.Value.H, 1, c.Width), tint);
                }
                else if (where == "G") cover.Add(Place(last.Args[0], last.Args[1], 0.5, 0, 1, c.Width), tint);
                else
                {
                    int crane = (int)last.Args[0];
                    if (crane < 0 || crane >= data.QuayCraneCount) continue;
                    var q = data.QuayCranes[crane];
                    cover.Add(Place(q.X, q.Y, q.Z - 0.5, 0, 1, c.Width), tint);
                }
            }
        }

        public void Draw()
        {
            foreach (var batch in all) batch.Draw();
            roofs.Draw();
        }
    }
}
