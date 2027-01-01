// What the recording knows about each container: where it starts, what carries it, where it ends.
using System;
using System.Collections.Generic;
using System.Linq;

namespace PortSimulator
{
    public struct Leg { public double T; public int Loc; }

    public class Trip
    {
        public int Box, From, To;
        public List<Leg> Legs;
        public double T0, T1;
    }

    public struct PathPoint { public double X, Y, Z, T; }

    public enum JobType { FromShip, ToRoad, FromRoad, Shift }

    public sealed class Job : Trip
    {
        public List<Trip> Above;
        public JobType Type;
        public double Start, Total, End;
        public List<PathPoint> Path;
        public readonly List<List<PathPoint>> AsideRoutes = new List<List<PathPoint>>();
        public readonly List<double[]> Busy = new List<double[]>();
        public Pose Source;
    }

    public struct PlanSlot { public int Box; public Trip Trip; public Pose Target; }

    public sealed class Story
    {
        readonly PortData d;
        readonly int[] first, index;

        public Story(PortData data)
        {
            d = data;
            first = new int[d.BoxCount + 1];
            foreach (var m in d.Moves) first[m.Box + 1]++;
            for (int i = 0; i < d.BoxCount; i++) first[i + 1] += first[i];
            index = new int[d.MoveCount];
            var next = (int[])first.Clone();
            for (int i = 0; i < d.MoveCount; i++) index[next[d.Moves[i].Box]++] = i;
        }

        public int Kind(int loc) => d.SlotKind[loc];
        static bool Rest(int kind) => kind <= 15 || kind == 255;
        public double Length(int box) =>
            (d.BoxKind[box] & 1) != 0 && !d.Paired(box) ? PortData.ShortLength : PortData.LongLength;

        /// <summary>World position of a place (a slot, or whatever is carrying the container) at time t.</summary>
        public Pose? Position(int loc, double t)
        {
            int k = Kind(loc);
            if (k <= 15)
            {
                ShipState? s = k > 0 ? d.ShipAt(k - 1, t) : null;
                if (k > 0 && s == null) return null;
                var ship = s ?? default(ShipState);
                double x = d.SlotX[loc], y = d.SlotY[loc];
                if (k > 0) ship.ToWorld(x, y, out x, out y);
                return new Pose(x, y, d.SlotZ[loc] + ship.Z, k > 0 ? ship.H : Math.PI / 2);
            }
            if (k < 200)
            {
                int m = k - 100;
                return new Pose(d.Channel3(m, 0, t), d.Channel3(m, 1, t), 3.055, d.Channel3(m, 2, t) * Math.PI / 180);
            }
            if (k < 255)
            {
                int m = d.AgvCount + k - 200;
                return new Pose(d.Channel3(m, 0, t), d.Channel3(m, 1, t), d.Channel3(m, 2, t) - 1.295);
            }
            if (k >= 300 && k < 400)
            {
                int m = d.AgvCount + d.QuayCraneCount + k - 300;
                return new Pose(d.Channel3(m, 1, t), d.Channel3(m, 0, t), d.Channel3(m, 2, t) - 1.295, Math.PI / 2);
            }
            if (k >= 1000)
            {
                var q = d.TruckAt(k - 1000, t);
                if (q == null) return null;
                var p = q.Value;
                return new Pose(p.X - Math.Cos(p.H), p.Y - Math.Sin(p.H), 2.815, p.H);
            }
            return null;
        }

        /// <summary>Every trip a container makes from one resting place to the next.</summary>
        public List<Trip> Trips(int box)
        {
            var legs = new List<Leg> { new Leg { T = 0, Loc = d.StartLoc[box] } };
            for (int i = first[box]; i < first[box + 1]; i++)
                legs.Add(new Leg { T = d.Moves[index[i]].Time / 10.0, Loc = d.Moves[index[i]].To });
            var result = new List<Trip>();
            for (int i = 0; i < legs.Count;)
            {
                int j = i + 1;
                while (j < legs.Count && !Rest(Kind(legs[j].Loc))) j++;
                if (j >= legs.Count) break;
                if (j > i + 1)
                    result.Add(new Trip { Box = box, From = legs[i].Loc, To = legs[j].Loc, Legs = legs.GetRange(i + 1, j - i - 1), T0 = legs[i + 1].T, T1 = legs[j].T });
                i = j;
            }
            return result;
        }

        /// <summary>Containers that sat on top of this one and were lifted off before it could move.</summary>
        List<Trip> Above(Trip trip)
        {
            var result = new List<Trip>();
            int k = Kind(trip.From);
            if (k > 15) return result;
            double x = d.SlotX[trip.From], y = d.SlotY[trip.From], z = d.SlotZ[trip.From], length = Length(trip.Box);
            foreach (var m in d.Moves)
            {
                double t = m.Time / 10.0;
                if (t >= trip.T0) break;
                if (t < trip.T0 - 1500) continue;
                int l = m.From, b = m.Box;
                if (b == trip.Box || Kind(l) != k || d.SlotZ[l] < z + 1) continue;
                double along = k > 0 ? d.SlotX[l] - x : d.SlotY[l] - y, side = k > 0 ? d.SlotY[l] - y : d.SlotX[l] - x;
                if (Math.Abs(side) > 1 || Math.Abs(along) > (length + Length(b)) / 2 - 0.5) continue;
                var a = Trips(b).FirstOrDefault(q => Math.Abs(q.T0 - t) < 0.06);
                if (a != null) result.Add(a);
            }
            return result;
        }

        List<PathPoint> Path(Trip trip, double upto)
        {
            var points = new List<PathPoint>();
            Action<Pose?, double> add = (q, t) =>
            {
                if (q == null) return;
                var p = q.Value;
                if (points.Count > 0)
                {
                    var e = points[points.Count - 1];
                    double dx = p.X - e.X, dy = p.Y - e.Y, dz = p.Z - e.Z;
                    if (dx * dx + dy * dy + dz * dz <= 0.36) return;
                }
                points.Add(new PathPoint { X = p.X, Y = p.Y, Z = p.Z, T = t });
            };
            add(Position(trip.From, trip.T0), trip.T0);
            for (int i = 0; i < trip.Legs.Count; i++)
            {
                double end = i + 1 < trip.Legs.Count ? trip.Legs[i + 1].T : upto;
                for (double t = trip.Legs[i].T; t < end; t += 1) add(Position(trip.Legs[i].Loc, t), t);
            }
            add(Position(trip.To, upto), upto);
            return points;
        }

        public Job MakeJob(Trip trip)
        {
            int k0 = Kind(trip.From), k1 = Kind(trip.To);
            var above = Above(trip);
            bool leaves = k1 == 255;
            double last = trip.Legs[trip.Legs.Count - 1].T;
            var job = new Job
            {
                Box = trip.Box, From = trip.From, To = trip.To, Legs = trip.Legs, T0 = trip.T0,
                T1 = leaves ? Math.Min(trip.T1, last + 32) : trip.T1,
                Above = above,
                Type = k0 == 255 ? JobType.FromRoad : leaves ? JobType.ToRoad : k0 > 0 ? JobType.FromShip : JobType.Shift
            };
            job.Start = Math.Max(0, Math.Min(trip.T0, above.Count > 0 ? above.Min(q => q.T0) : trip.T0) - 14);
            job.Path = Path(trip, job.T1);
            job.Source = (Position(trip.From, trip.T0) ?? Position(trip.Legs[0].Loc, trip.T0)) ?? default(Pose);
            // Only show a moved-aside route if it stays in the yard.
            if (k0 == 0) foreach (var q in above) job.AsideRoutes.Add(Path(q, q.T1));
            foreach (var q in above)
                job.Busy.Add(new[] { q.T0 - 14, (k0 > 0 ? (q.Legs.Count > 1 ? q.Legs[1].T : q.T1) : q.T1) + 2 });
            job.Busy.Add(new[] { trip.T0 - 14, job.T1 + 4 });
            for (int i = 1; i < job.Path.Count; i++)
            {
                PathPoint a = job.Path[i - 1], b = job.Path[i];
                job.Total += Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y) + (b.Z - a.Z) * (b.Z - a.Z));
            }
            return job;
        }

        /// <summary>A sequence of interesting containers to follow, always moving forward in time.</summary>
        public List<Trip> Tour(double lo, double hi, int ship)
        {
            var fromShip = new List<Tuple<Trip, List<Trip>>>();
            var buried = new List<Tuple<Trip, List<Trip>>>();
            for (int b = 0; b < d.BoxCount; b++)
            {
                if (first[b] == first[b + 1]) continue;
                foreach (var trip in Trips(b))
                {
                    if (trip.T0 < lo + 20 || trip.T1 > hi - 60) continue;
                    int a = Kind(trip.From), c = Kind(trip.To);
                    if (a == ship + 1 && trip.T1 - trip.T0 < 300) fromShip.Add(Tuple.Create(trip, Above(trip)));
                    else if (a == 0 && c == 255) buried.Add(Tuple.Create(trip, Above(trip)));
                }
            }
            Func<Tuple<Trip, List<Trip>>, double> begin = q => q.Item2.Count > 0 ? Math.Min(q.Item1.T0, q.Item2.Min(u => u.T0)) : q.Item1.T0;
            fromShip = fromShip.Where(q => q.Item2.Count > 1 && q.Item1.T0 - begin(q) < 260).OrderBy(begin).ToList();
            buried = buried.Where(q => q.Item2.Count > 0 && q.Item1.T0 - begin(q) < 560).OrderBy(begin).ToList();

            var result = new List<Trip>();
            var digs = new List<Tuple<Trip, List<Trip>>>();
            foreach (var q in buried)
                if (begin(q) > lo + 400 && (digs.Count == 0 || begin(q) > digs[digs.Count - 1].Item1.T1 + 400)) digs.Add(q);
            double time = lo;
            foreach (var q in digs)
            {
                var between = fromShip.Where(p => begin(p) > time + 5 && p.Item1.T1 < begin(q) - 5).ToList();
                double u = time;
                for (int n = 0; n < 2; n++)
                {
                    var p = between.FirstOrDefault(c => begin(c) > u + 5);
                    if (p == null) break;
                    result.Add(p.Item1);
                    u = p.Item1.T1;
                }
                result.Add(q.Item1);
                time = q.Item1.T1;
            }
            foreach (var p in fromShip)
                if (begin(p) > time + 5) { result.Add(p.Item1); time = p.Item1.T1; }
            return result;
        }

        /// <summary>The first yard slot each of this ship's containers is put in.</summary>
        public List<PlanSlot> Plan(int ship)
        {
            var result = new List<PlanSlot>();
            for (int b = 0; b < d.BoxCount; b++)
            {
                if (Kind(d.StartLoc[b]) != ship + 1) continue;
                var trip = Trips(b).FirstOrDefault();
                if (trip == null || Kind(trip.To) != 0) continue;
                var p = Position(trip.To, 0);
                if (p != null) result.Add(new PlanSlot { Box = b, Trip = trip, Target = p.Value });
            }
            return result;
        }
    }
}
