// Reader and playback of the recorded port simulation. No UnityEngine dependency.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Newtonsoft.Json.Linq;

namespace PortSimulator
{
    /// <summary>Position in source coordinates: X along the quay, Y inland, Z up. H is the heading in radians.</summary>
    public struct Pose
    {
        public double X, Y, Z, H;
        public Pose(double x, double y, double z, double h = 0) { X = x; Y = y; Z = z; H = h; }
    }

    public sealed class Ship
    {
        public double Length, Beam, X, Z, Start, Moored, Depart, Gone, Offset;
        public int Bays, Rows, Tiers, ColorIndex;
    }

    public struct ShipState
    {
        public int Phase; // 1 arriving, 3 moored, 4 leaving
        public double X, Y, Z;   // position of the ship's own origin, at the bow
        public double H;         // heading in radians: 0 as berthed, bow towards smaller X

        /// <summary>World position of a point given in the ship's own coordinates.</summary>
        public void ToWorld(double x, double y, out double worldX, out double worldY)
        {
            double c = Math.Cos(H), s = Math.Sin(H);
            worldX = X + x * c - y * s;
            worldY = Y + x * s + y * c;
        }
    }

    public struct Move
    {
        public uint Time; // tenths of a second
        public int Box, To, From;
    }

    public sealed class CoverEvent
    {
        public double Time;
        public string Where;
        public double[] Args;
    }

    public sealed class Cover
    {
        public int Ship;
        public double X, Y, Width;
        public List<CoverEvent> Events = new List<CoverEvent>();
    }

    public sealed class PortData
    {
        sealed class Channel { public int[] T; public int[] V; public int K; }

        public double Duration, Step;
        public Ship[] Ships;
        public double[][] Blocks;
        public int[] QuayCraneType;
        public double[] YardCraneX;
        public int[] YardCraneType;
        public int[] AgvType;
        public double[] Gate;
        public double[][] Trucks;
        public Cover[] Covers;
        double[] tide;

        public int AgvCount, QuayCraneCount, YardCraneCount, BoxCount, MoveCount;
        public short[] SlotKind;
        public float[] SlotX, SlotY, SlotZ;
        public int[] StartLoc, Loc;
        public byte[] BoxKind;
        public Move[] Moves;
        public int Cursor;
        // Short containers stand on deck in pairs, end to end. The recording holds only one of each
        // pair and unloads it as usual; the second one is added and handled by HoldOperations.
        public const double ShortLength = 6.06, LongLength = 12.19, PairOffset = 3.065;
        public readonly List<int> Pairs = new List<int>();   // recorded containers that have a second one
        public readonly HashSet<int> Dirty = new HashSet<int>();

        public Pose[] Agvs, QuayCranes, YardCranes;
        public ShipState?[] ShipStates;
        public readonly Dictionary<int, Pose> ActiveTrucks = new Dictionary<int, Pose>();
        Channel[] channels;

        byte[] buf;
        int pos;

        uint ReadUInt()
        {
            uint value = 0;
            int shift = 0;
            byte b;
            do { b = buf[pos++]; value |= (uint)(b & 127) << shift; shift += 7; } while (b > 127);
            return value;
        }

        int ReadInt()
        {
            uint v = ReadUInt();
            return (int)(v >> 1) ^ -(int)(v & 1);
        }

        public static PortData Load(byte[] gzipped)
        {
            using (var input = new MemoryStream(gzipped))
            using (var gzip = new GZipStream(input, CompressionMode.Decompress))
            using (var output = new MemoryStream())
            {
                gzip.CopyTo(output);
                var data = new PortData();
                data.Parse(output.ToArray());
                return data;
            }
        }

        static double[] Numbers(JToken token)
        {
            var list = new List<double>();
            foreach (var v in (JArray)token) list.Add(v.Type == JTokenType.Null ? double.NaN : (double)v);
            return list.ToArray();
        }

        static int[] Ints(JToken token) => Array.ConvertAll(Numbers(token), v => (int)v);

        static double[][] Table(JToken token)
        {
            var list = new List<double[]>();
            foreach (var row in (JArray)token) list.Add(Numbers(row));
            return list.ToArray();
        }

        void Parse(byte[] bytes)
        {
            buf = bytes;
            int headerLength = (int)BitConverter.ToUInt32(buf, 0);
            var m = JObject.Parse(Encoding.UTF8.GetString(buf, 4, headerLength));
            pos = 4 + headerLength;

            Duration = (double)m["T"];
            Step = (double)m["dt"];
            Blocks = Table(m["blocks"]);
            QuayCraneType = Ints(m["qc"]);
            AgvType = Ints(m["ag"]);
            Gate = Numbers(m["gate"]);
            Trucks = Table(m["trucks"]);
            tide = Numbers(m["tide"]);
            var yard = Table(m["yc"]);
            YardCraneX = Array.ConvertAll(yard, r => r[0]);
            YardCraneType = Array.ConvertAll(yard, r => (int)r[1]);

            var ships = (JArray)m["ships"];
            Ships = new Ship[ships.Count];
            for (int i = 0; i < ships.Count; i++)
            {
                var s = ships[i];
                var t = Numbers(s["t"]);
                Func<int, double, double> at = (k, fallback) => k < t.Length && !double.IsNaN(t[k]) ? t[k] : fallback;
                double start = t[0] < 400 ? 125 : t[0];
                double depart = at(2, 1e9);
                Ships[i] = new Ship
                {
                    Length = (double)s["l"], Beam = (double)s["b"], X = (double)s["x"], Z = (double)s["z"],
                    Bays = (int)s["n"], Rows = (int)s["r"], Tiers = (int)s["h"], ColorIndex = (int)s["c"],
                    Start = start, Moored = at(1, t[0] + 1800), Depart = depart, Gone = at(3, depart + 1200)
                };
            }

            var covers = (JArray)m["covers"];
            Covers = new Cover[covers.Count];
            for (int i = 0; i < covers.Count; i++)
            {
                var c = covers[i];
                var cover = new Cover { Ship = (int)c[0], X = (double)c[1], Y = (double)c[2], Width = (double)c[3] };
                foreach (var e in (JArray)c[4])
                {
                    var ev = new CoverEvent { Time = (double)e[0], Where = (string)e[1] };
                    var items = (JArray)e;
                    if (items.Count > 2 && items[2].Type != JTokenType.Null)
                        ev.Args = items[2].Type == JTokenType.Array ? Numbers(items[2]) : new[] { (double)items[2] };
                    cover.Events.Add(ev);
                }
                Covers[i] = cover;
            }

            AgvCount = AgvType.Length;
            QuayCraneCount = QuayCraneType.Length;
            YardCraneCount = YardCraneX.Length;

            channels = new Channel[(AgvCount + QuayCraneCount + YardCraneCount) * 3];
            for (int f = 0; f < channels.Length; f++)
            {
                int n = (int)ReadUInt();
                var c = new Channel { T = new int[n], V = new int[n] };
                int acc = 0;
                for (int d = 0; d < n; d++) c.T[d] = (ushort)(acc += (int)ReadUInt());
                acc = 0;
                for (int d = 0; d < n; d++) c.V[d] = acc += ReadInt();
                channels[f] = c;
            }

            int slots = (int)ReadUInt();
            SlotKind = new short[slots];
            SlotX = new float[slots];
            SlotY = new float[slots];
            SlotZ = new float[slots];
            var columns = new[] { SlotX, SlotY, SlotZ };
            for (int column = 0; column < 4; column++)
            {
                int acc = 0;
                for (int i = 0; i < slots; i++)
                {
                    acc += ReadInt();
                    if (column == 0) SlotKind[i] = (short)acc;
                    else columns[column - 1][i] = acc / 20f;
                }
            }

            BoxCount = (int)ReadUInt();
            StartLoc = new int[BoxCount];
            for (int i = 0, acc = 0; i < BoxCount; i++) StartLoc[i] = (ushort)(acc += ReadInt());
            BoxKind = new byte[BoxCount];
            Array.Copy(buf, pos, BoxKind, 0, BoxCount);
            pos += BoxCount;

            MoveCount = (int)ReadUInt();
            Moves = new Move[MoveCount];
            uint time = 0;
            for (int i = 0; i < MoveCount; i++) Moves[i].Time = time += ReadUInt();
            for (int i = 0; i < MoveCount; i++) Moves[i].Box = (ushort)ReadUInt();
            for (int i = 0, acc = 0; i < MoveCount; i++) Moves[i].To = (ushort)(acc += ReadInt());

            Loc = (int[])StartLoc.Clone();
            for (int i = 0; i < MoveCount; i++)
            {
                Moves[i].From = Loc[Moves[i].Box];
                Loc[Moves[i].Box] = Moves[i].To;
            }
            Array.Copy(StartLoc, Loc, BoxCount);
            buf = null;
            PairShortBoxes();
            FindYardPlacings();

            Agvs = new Pose[AgvCount];
            QuayCranes = new Pose[QuayCraneCount];
            YardCranes = new Pose[YardCraneCount];
            ShipStates = new ShipState?[Ships.Length];
            StaggerShips();
        }

        // Moments when each yard crane sets a container on a stack or takes it off, and the exact place.
        List<Pose>[] placings;

        void FindYardPlacings()
        {
            placings = new List<Pose>[YardCraneCount];
            for (int c = 0; c < YardCraneCount; c++) placings[c] = new List<Pose>();
            foreach (var m in Moves)
            {
                int from = SlotKind[m.From], to = SlotKind[m.To];
                int slot = from >= 300 && from < 300 + YardCraneCount && to == 0 ? m.To
                    : to >= 300 && to < 300 + YardCraneCount && from == 0 ? m.From : -1;
                if (slot < 0) continue;
                // H holds the moment: the list stays in time order, as the moves are.
                placings[(slot == m.To ? from : to) - 300].Add(new Pose(SlotX[slot], SlotY[slot], SlotZ[slot], m.Time / 10.0));
            }
        }

        // The recorded positions are a little inaccurate, enough for a container being lowered to
        // stick out past the one below. Line the crane up exactly while the box is still above the stack.
        void AlignYardCrane(int crane, double time)
        {
            var list = placings[crane];
            int lo = 0, hi = list.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (list[mid].H < time - 12) lo = mid + 1; else hi = mid;
            }
            for (int i = lo; i < list.Count && list[i].H <= time + 12; i++)
            {
                // Full correction from 8 s before to 8 s after, fading over 4 s.
                double w = Clamp((12 - Math.Abs(time - list[i].H)) / 4);
                if (w <= 0) continue;
                YardCranes[crane].X = Mix(YardCranes[crane].X, list[i].X, w);
                YardCranes[crane].Y = Mix(YardCranes[crane].Y, list[i].Y, w);
            }
        }

        // The recorded container moves to one half of its 40 ft place, leaving the other for the second.
        void PairShortBoxes()
        {
            for (int b = 0; b < BoxCount; b++)
            {
                int kind = SlotKind[StartLoc[b]];
                if ((BoxKind[b] & 1) == 0 || kind < 1 || kind > Ships.Length) continue;
                Pairs.Add(b);
                SlotX[StartLoc[b]] -= (float)PairOffset;
            }
        }

        // Delay the sideways approach of ships that would otherwise pass through each other.
        void StaggerShips()
        {
            var order = new List<int>();
            for (int i = 0; i < Ships.Length; i++) order.Add(i);
            order.Sort((a, b) =>
            {
                int c = Ships[b].Start.CompareTo(Ships[a].Start);
                if (c != 0) return c;
                c = Ships[a].X.CompareTo(Ships[b].X);
                return c != 0 ? c : a.CompareTo(b);
            });
            foreach (var f in order)
            {
                while (Ships[f].Offset < 300 && Collides(f)) Ships[f].Offset += 15;
                if (Ships[f].Offset >= 300) Ships[f].Offset = 0;
            }
        }

        bool Collides(int f)
        {
            for (double s = Ships[f].Start; s < Math.Min(Ships[f].Moored, Duration); s += 6)
            {
                var h = ShipAt(f, s);
                if (h == null) continue;
                for (int other = 0; other < Ships.Length; other++)
                {
                    if (other == f) continue;
                    var v = ShipAt(other, s);
                    if (v == null) continue;
                    if (Math.Min(h.Value.X + Ships[f].Length, v.Value.X + Ships[other].Length) - Math.Max(h.Value.X, v.Value.X) > -12 &&
                        (Ships[f].Beam + Ships[other].Beam) / 2 - Math.Abs(h.Value.Y - v.Value.Y) > -12)
                        return true;
                }
            }
            return false;
        }

        public static double Clamp(double v, double lo = 0, double hi = 1) => v < lo ? lo : v > hi ? hi : v;
        public static double Mix(double a, double b, double t) => a + (b - a) * t;
        static double Smooth(double t) { t = Clamp(t); return t * t * (3 - 2 * t); }

        /// <summary>Value of one recorded channel at sample position o.</summary>
        double Sample(int index, double o)
        {
            var c = channels[index];
            var t = c.T;
            int n = t.Length, k = c.K;
            if (t[k] > o || (k + 64 < n && t[k + 64] < o))
            {
                int lo = 0, hi = n - 1;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) >> 1;
                    if (t[mid] <= o) lo = mid; else hi = mid - 1;
                }
                k = lo;
            }
            else while (k + 1 < n && t[k + 1] <= o) k++;
            c.K = k;
            if (k + 1 >= n) return c.V[n - 1];
            return c.V[k] + (c.V[k + 1] - c.V[k]) * (o - t[k]) / (t[k + 1] - t[k]);
        }

        public ShipState? ShipAt(int index, double time)
        {
            var s = Ships[index];
            double berthY = -(s.Beam / 2 + 3);
            if (time < s.Start) return null;
            double i = Clamp(time / 600, 0, 35.99);
            int x = (int)i;
            double z = s.Z + (tide[x] + (tide[x + 1] - tide[x]) * (i - x)) / 100;
            if (time < s.Moored)
            {
                double span = s.Moored - s.Start, u = time - s.Start, lane = -78 - s.Beam / 2 - s.Offset;
                return new ShipState
                {
                    Phase = 1, Z = z,
                    X = s.X + 3000 * Math.Pow(1 - Clamp(u / (0.62 * span)), 2),
                    Y = Mix(lane - 380 * Math.Pow(1 - Clamp(u / (0.48 * span)), 1.3), berthY, Smooth((u / span - 0.58) / 0.42))
                };
            }
            if (time < s.Depart) return new ShipState { Phase = 3, Z = z, X = s.X, Y = berthY };
            return Departing(s, (time - s.Depart) / (s.Gone - s.Depart), berthY, z);
        }

        const double TurnLane = 175;   // metres off the quay at which a ship turns round
        const double ShipMargin = 15;  // smallest gap allowed between ships

        // Push off sideways, turn round over the midship point, then sail out bow first.
        ShipState? Departing(Ship s, double b, double berthY, double z)
        {
            if (b > 1.5) return null;
            double r = Math.Max(0, b - 0.7), t = Clamp((r - 0.15) / 0.5);
            double x = s.X + s.Length / 2 + 3500 * r * r;
            double y = Mix(berthY, -TurnLane, Smooth(b / 0.35)) - 300 * Smooth(t);
            // While sailing out the bow follows the course.
            double course = r > 0 ? Math.Atan2(-300 * 6 * t * (1 - t) / 0.5, 7000 * r) : 0;
            double h = Math.PI * Smooth((b - 0.35) / 0.35) + course;
            return new ShipState
            {
                Phase = 4, Z = z, H = h,
                X = x - s.Length / 2 * Math.Cos(h),
                Y = y - s.Length / 2 * Math.Sin(h)
            };
        }

        /// <summary>
        /// Holds each ship at the berth until its way out is clear of all the others.
        /// Call after the departure times are known.
        /// </summary>
        public void SeparateDepartures()
        {
            var order = new List<int>();
            for (int i = 0; i < Ships.Length; i++) order.Add(i);
            order.Sort((a, b) => Ships[a].Depart.CompareTo(Ships[b].Depart));
            var fixedShips = new HashSet<int>();
            foreach (int i in order)
            {
                var ship = Ships[i];
                double sailing = ship.Gone - ship.Depart;
                while (ship.Depart < Duration && !WayIsClear(i, fixedShips))
                {
                    ship.Depart += 15;
                    ship.Gone = ship.Depart + sailing;
                }
                fixedShips.Add(i);
            }
        }

        bool WayIsClear(int index, HashSet<int> fixedShips)
        {
            var ship = Ships[index];
            for (double time = ship.Depart; time <= ship.Depart + 1.5 * (ship.Gone - ship.Depart); time += 5)
            {
                var a = ShipAt(index, time);
                if (a == null) continue;
                for (int other = 0; other < Ships.Length; other++)
                {
                    if (other == index) continue;
                    var o = Ships[other];
                    // A ship not yet scheduled is taken to be still at its berth.
                    ShipState? b = fixedShips.Contains(other) || time < o.Depart ? ShipAt(other, time)
                        : new ShipState { X = o.X, Y = -(o.Beam / 2 + 3) };
                    if (b != null && Overlap(ship, a.Value, o, b.Value, ShipMargin)) return false;
                }
            }
            return true;
        }

        /// <summary>Whether two turned rectangles come closer than the margin (separating axis test).</summary>
        public static bool Overlap(Ship a, ShipState sa, Ship b, ShipState sb, double margin)
        {
            double ax, ay, bx, by;
            sa.ToWorld(a.Length / 2, 0, out ax, out ay);
            sb.ToWorld(b.Length / 2, 0, out bx, out by);
            foreach (double angle in new[] { sa.H, sa.H + Math.PI / 2, sb.H, sb.H + Math.PI / 2 })
            {
                double ux = Math.Cos(angle), uy = Math.Sin(angle);
                double reach = Math.Abs(Math.Cos(angle - sa.H)) * a.Length / 2 + Math.Abs(Math.Sin(angle - sa.H)) * a.Beam / 2
                             + Math.Abs(Math.Cos(angle - sb.H)) * b.Length / 2 + Math.Abs(Math.Sin(angle - sb.H)) * b.Beam / 2;
                if (Math.Abs((bx - ax) * ux + (by - ay) * uy) > reach + margin) return false;
            }
            return true;
        }

        static Pose Along(double[][] path, double fraction)
        {
            var lengths = new double[path.Length - 1];
            double total = 0;
            for (int v = 1; v < path.Length; v++)
            {
                double dx = path[v][0] - path[v - 1][0], dy = path[v][1] - path[v - 1][1];
                total += lengths[v - 1] = Math.Sqrt(dx * dx + dy * dy);
            }
            double left = fraction * total;
            for (int v = 0; ; v++)
            {
                if (left <= lengths[v] || v == lengths.Length - 1)
                {
                    double d = lengths[v] > 0 ? Math.Min(1, left / lengths[v]) : 0;
                    double[] a = path[v], b = path[v + 1];
                    return new Pose(a[0] + (b[0] - a[0]) * d, a[1] + (b[1] - a[1]) * d, 0, Math.Atan2(b[1] - a[1], b[0] - a[0]));
                }
                left -= lengths[v];
            }
        }

        public Pose? TruckAt(int index, double time)
        {
            var k = Trucks[index];
            double start = k[0], arrive = k[1], leave = k[2], end = k[3], x = k[4], y = k[5];
            if (time < start || time > end + 30) return null;
            Func<double, double> lane = n => Gate[0] + (n - (Gate[2] + 1) / 2) * 7;
            double gateY = Gate[1], road = gateY - 22, lanes = Gate[2];
            if (time < arrive)
                return Along(new[] { new[] { lane(2), gateY + 8 }, new[] { lane(2), road }, new[] { x, road }, new[] { x, y } },
                    (time - start) / Math.Max(20, arrive - start));
            if (time < leave) return new Pose(x, y, 0, -Math.PI / 2);
            return Along(new[] { new[] { x, y }, new[] { x - 4, road + 8 }, new[] { lane(lanes), road + 8 },
                    new[] { lane(lanes) + 8, gateY + 30 }, new[] { lane(lanes) + 8, gateY + 120 } },
                Math.Min(1, (time - leave) / Math.Max(30, end + 30 - leave)));
        }

        /// <summary>Puts cranes and driverless trucks where they were at the given time.</summary>
        public void Machines(double time)
        {
            double o = Math.Max(0, time) / Step;
            int i = 0;
            for (int n = 0; n < AgvCount; n++)
            {
                Agvs[n].X = Sample(i++, o) / 10;
                Agvs[n].Y = Sample(i++, o) / 10;
                Agvs[n].H = Sample(i++, o) / 10 * Math.PI / 180;
            }
            for (int n = 0; n < QuayCraneCount; n++)
            {
                QuayCranes[n].X = Sample(i++, o) / 10;
                QuayCranes[n].Y = Sample(i++, o) / 10;
                QuayCranes[n].Z = Sample(i++, o) / 10;
            }
            for (int n = 0; n < YardCraneCount; n++)
            {
                YardCranes[n].Y = Sample(i++, o) / 10;
                YardCranes[n].X = Sample(i++, o) / 10;
                YardCranes[n].Z = Sample(i++, o) / 10;
                AlignYardCrane(n, time);
            }
        }

        /// <summary>One channel read directly, used to work out the route of a container.</summary>
        public double Channel3(int machine, int axis, double time) => Sample(machine * 3 + axis, Math.Max(0, time) / Step) / 10;

        public void Seek(double time)
        {
            double tenths = time * 10;
            while (Cursor < MoveCount && Moves[Cursor].Time <= tenths)
            {
                var m = Moves[Cursor++];
                Loc[m.Box] = m.To;
                Dirty.Add(m.Box);
            }
            while (Cursor > 0 && Moves[Cursor - 1].Time > tenths)
            {
                var m = Moves[--Cursor];
                Loc[m.Box] = m.From;
                Dirty.Add(m.Box);
            }
        }

        public void SetTime(double time)
        {
            Machines(time);
            for (int i = 0; i < Ships.Length; i++) ShipStates[i] = ShipAt(i, time);
            ActiveTrucks.Clear();
            for (int i = 0; i < Trucks.Length; i++)
            {
                var p = TruckAt(i, time);
                if (p != null) ActiveTrucks[i] = p.Value;
            }
            Seek(time);
        }
    }
}
