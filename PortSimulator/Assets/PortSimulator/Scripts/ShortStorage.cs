// Yard side of the second container of each pair of short ones. The recording has no moves for it,
// so it is calculated here: its own truck takes it from the quay into a yard block that the recording
// does not use, and that block's crane sets it down. No UnityEngine dependency.
using System;
using System.Collections.Generic;

namespace PortSimulator
{
    public sealed class ShortStorage
    {
        // Start X, start Y and end Y of the yard blocks that the recording leaves free.
        static readonly double[][] FreeBlocks =
        {
            new double[] { -17.6, 161, 400 }, new double[] { 404.8, 161, 240 }, new double[] { 440, 161, 240 },
            new double[] { 475.2, 161, 240 }, new double[] { -52.8, 161, 375 }, new double[] { -88, 161, 330 }
        };
        const int Rows = 9, Tiers = 3;       // row 0 is left free as the truck lane
        const int Capacity = Rows * 2 * Tiers;
        const double CraneSeconds = 30, TruckSpeed = 9, QuaySeconds = 16;
        const double TruckY = 24, Travel = 14, CarryZ = 3.055;

        sealed class Job
        {
            public int Block;
            public double QuayX, Release;    // set down on the truck by the quay crane
            public double Arrive, Start;     // at the block; start of the yard crane cycle
            public Pose Slot;
            public double Grab => Start + 0.35 * CraneSeconds;
            public double Down => Start + 0.84 * CraneSeconds;
        }

        readonly List<Job> jobs = new List<Job>();
        readonly List<Job>[] byBlock = new List<Job>[FreeBlocks.Length];

        public int CraneCount => FreeBlocks.Length;
        public double End { get; private set; }

        /// <summary>The first bay of each of these blocks is used, so nothing else may stand there.</summary>
        public static bool Reserved(double blockX, double y) =>
            Array.Exists(FreeBlocks, b => b[0] == blockX) && y < 161 + 13;

        public double CraneX(int crane) => FreeBlocks[crane][0] + 17.6;
        static double LaneX(int block) => FreeBlocks[block][0] + 6.35;
        static double BayY(int block) => FreeBlocks[block][1] + 6.5;

        /// <summary>Containers must be added in the order in which they reach their trucks.</summary>
        public ShortStorage()
        {
            for (int i = 0; i < byBlock.Length; i++) byBlock[i] = new List<Job>();
        }

        /// <summary>Plans the trip of one container and returns its number.</summary>
        public int Add(double quayX, double release)
        {
            int best = -1;
            double bestStart = 0, bestArrive = 0;
            for (int b = 0; b < byBlock.Length; b++)
            {
                if (byBlock[b].Count >= Capacity) continue;
                double arrive = release + 3 + (Math.Abs(LaneX(b) - quayX) + BayY(b) - TruckY) / TruckSpeed;
                double free = byBlock[b].Count == 0 ? 0 : byBlock[b][byBlock[b].Count - 1].Start + CraneSeconds;
                double start = Math.Max(arrive, free);
                if (best < 0 || start < bestStart) { best = b; bestStart = start; bestArrive = arrive; }
            }
            if (best < 0) throw new InvalidOperationException("No room left for short containers");

            // Fill tier by tier, row by row, two containers end to end in each place.
            int n = byBlock[best].Count, tier = n / (Rows * 2), row = 1 + n % (Rows * 2) / 2, half = n % 2;
            var job = new Job
            {
                Block = best, QuayX = quayX, Release = release, Arrive = bestArrive, Start = bestStart,
                Slot = new Pose(LaneX(best) + row * 2.5, BayY(best) + (half * 2 - 1) * PortData.PairOffset, 1.345 + tier * 2.59, Math.PI / 2)
            };
            byBlock[best].Add(job);
            jobs.Add(job);
            End = Math.Max(End, job.Start + CraneSeconds + 30);
            return jobs.Count - 1;
        }

        // Position after travelling the given part of a route made of straight legs.
        static Pose Route(double part, params double[] points)
        {
            double total = 0;
            for (int i = 2; i < points.Length; i += 2) total += Length(points, i);
            double left = PortData.Clamp(part) * total;
            int leg = 2;
            while (leg < points.Length - 2 && left > Length(points, leg)) { left -= Length(points, leg); leg += 2; }
            double length = Length(points, leg), t = length > 0 ? PortData.Clamp(left / length) : 0;
            double dx = points[leg] - points[leg - 2], dy = points[leg + 1] - points[leg - 1];
            return new Pose(points[leg - 2] + dx * t, points[leg - 1] + dy * t, 0, Math.Atan2(dy, dx));
        }

        static double Length(double[] p, int i) => Math.Abs(p[i] - p[i - 2]) + Math.Abs(p[i + 1] - p[i - 1]);

        /// <summary>The truck of this container, while it is on the road.</summary>
        public Pose? Truck(int id, double time)
        {
            var j = jobs[id];
            double x = LaneX(j.Block), y = BayY(j.Block);
            double come = j.Release - QuaySeconds, leave = j.Grab + 3, away = leave + (y - 140 + 60) / TruckSpeed;
            if (time < come || time > away) return null;
            if (time < j.Release) return Route((time - come) / QuaySeconds, j.QuayX - 60, TruckY, j.QuayX, TruckY);
            if (time < j.Release + 3) return new Pose(j.QuayX, TruckY, 0);
            if (time < leave) return Route((time - j.Release - 3) / (j.Arrive - j.Release - 3), j.QuayX, TruckY, x, TruckY, x, y);
            return Route((time - leave) / (away - leave), x, y, x, 140, x + 60, 140);
        }

        /// <summary>The container once the quay crane has let go of it.</summary>
        public Pose? Box(int id, double time)
        {
            var j = jobs[id];
            if (time < j.Release) return null;
            if (time >= j.Down) return j.Slot;
            if (time >= j.Grab)
            {
                var c = Crane(j.Block, time);
                return new Pose(c.X, c.Y, c.Z - 1.295, Math.PI / 2);
            }
            var truck = Truck(id, time).Value;
            return new Pose(truck.X, truck.Y, CarryZ, truck.H);
        }

        /// <summary>Yard crane of a free block: gantry at Y, trolley at X, spreader at Z.</summary>
        public Pose Crane(int block, double time)
        {
            var park = new Pose(CraneX(block), FreeBlocks[block][1] - 14, Travel);
            var list = byBlock[block];
            int i = -1;
            while (i + 1 < list.Count && list[i + 1].Start <= time) i++;
            if (i < 0) return park;

            var j = list[i];
            double u = (time - j.Start) / CraneSeconds;
            var source = new Pose(LaneX(block), BayY(block), CarryZ + 1.295);
            var target = new Pose(j.Slot.X, j.Slot.Y, j.Slot.Z + 1.295);
            var previous = i == 0 ? park : new Pose(list[i - 1].Slot.X, list[i - 1].Slot.Y, Travel);
            var aboveSource = new Pose(source.X, source.Y, Travel);
            var aboveTarget = new Pose(target.X, target.Y, Travel);

            if (u < 0.20) return Between(previous, aboveSource, u / 0.20);
            if (u < 0.35) return Between(aboveSource, source, (u - 0.20) / 0.15);
            if (u < 0.50) return Between(source, aboveSource, (u - 0.35) / 0.15);
            if (u < 0.68) return Between(aboveSource, aboveTarget, (u - 0.50) / 0.18);
            if (u < 0.84) return Between(aboveTarget, target, (u - 0.68) / 0.16);
            if (u < 1) return Between(target, aboveTarget, (u - 0.84) / 0.16);
            // Back to the parking place after the last container.
            return i == list.Count - 1 ? Between(aboveTarget, park, (time - j.Start - CraneSeconds) / 30) : aboveTarget;
        }

        static Pose Between(Pose a, Pose b, double t)
        {
            t = PortData.Clamp(t);
            t = t * t * (3 - 2 * t);
            return new Pose(PortData.Mix(a.X, b.X, t), PortData.Mix(a.Y, b.Y, t), PortData.Mix(a.Z, b.Z, t));
        }

        /// <summary>Share of the time since the start of the recording that the crane has worked, percent.</summary>
        public double Busy(int block, double time)
        {
            if (time <= 0) return 0;
            double worked = 0;
            foreach (var j in byBlock[block]) worked += PortData.Clamp(time - j.Start, 0, CraneSeconds);
            return Math.Min(100, 100 * worked / time);
        }
    }
}
