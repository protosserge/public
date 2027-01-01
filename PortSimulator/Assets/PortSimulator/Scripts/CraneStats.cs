// Share of the time since the start of the recording that each crane has spent working.
// A crane works when its gantry, trolley or hoist is moving. No UnityEngine dependency.
using System;
using System.Collections.Generic;

namespace PortSimulator
{
    public sealed class CraneStats
    {
        const double Step = 2;        // seconds, the step of the recording
        const double Threshold = 0.1; // metres per step that count as movement

        // busy[crane][i] is the working time in seconds before the moment i * Step.
        readonly float[][] quay, yard;
        // Moments when each quay crane picked up a container, in order.
        readonly List<double>[] pickups;

        public CraneStats(PortData data, HoldOperations holds)
        {
            int samples = (int)Math.Ceiling(Math.Max(data.Duration, holds.End + 100) / Step) + 1;
            quay = Table(data.QuayCraneCount, samples);
            yard = Table(data.YardCraneCount, samples);

            pickups = new List<double>[data.QuayCraneCount];
            for (int c = 0; c < pickups.Length; c++) pickups[c] = new List<double>();
            foreach (var m in data.Moves)
            {
                int crane = data.SlotKind[m.To] - 200;
                if (crane >= 0 && crane < pickups.Length) pickups[crane].Add(m.Time / 10.0);
            }
            foreach (var box in holds.Boxes) pickups[holds.Crane(box)].Add(holds.PickupTime(box));
            foreach (var list in pickups) list.Sort();

            var lastQuay = new Pose[data.QuayCraneCount];
            var lastYard = new Pose[data.YardCraneCount];
            for (int i = 0; i < samples; i++)
            {
                data.Machines(i * Step);
                holds.Apply(i * Step);
                if (i > 0)
                {
                    Add(quay, data.QuayCranes, lastQuay, i);
                    Add(yard, data.YardCranes, lastYard, i);
                }
                Array.Copy(data.QuayCranes, lastQuay, lastQuay.Length);
                Array.Copy(data.YardCranes, lastYard, lastYard.Length);
            }
        }

        static float[][] Table(int cranes, int samples)
        {
            var table = new float[cranes][];
            for (int c = 0; c < cranes; c++) table[c] = new float[samples];
            return table;
        }

        static void Add(float[][] busy, Pose[] now, Pose[] before, int i)
        {
            for (int c = 0; c < busy.Length; c++)
            {
                double moved = Math.Abs(now[c].X - before[c].X) + Math.Abs(now[c].Y - before[c].Y) + Math.Abs(now[c].Z - before[c].Z);
                busy[c][i] = busy[c][i - 1] + (moved > Threshold ? (float)Step : 0);
            }
        }

        static double Percent(float[] busy, double time)
        {
            if (time <= 0) return 0;
            double position = Math.Min(time / Step, busy.Length - 1);
            int i = (int)position;
            double worked = busy[i] + (i + 1 < busy.Length ? (busy[i + 1] - busy[i]) * (position - i) : 0);
            return Math.Min(100, 100 * worked / time);
        }

        /// <summary>Average container moves per hour of a quay crane since the recording began.</summary>
        public double MovesPerHour(int crane, double time)
        {
            if (time <= 0) return 0;
            var list = pickups[crane];
            int lo = 0, hi = list.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (list[mid] <= time) lo = mid + 1; else hi = mid;
            }
            return lo * 3600 / time;
        }

        public double Quay(int crane, double time) => Percent(quay[crane], time);
        public double Yard(int crane, double time) => Percent(yard[crane], time);
    }
}
