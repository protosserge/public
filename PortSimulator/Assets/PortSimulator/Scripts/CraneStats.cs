// Share of the time since the start of the recording that each crane has spent working.
// A crane works when its gantry, trolley or hoist is moving. No UnityEngine dependency.
using System;

namespace PortSimulator
{
    public sealed class CraneStats
    {
        const double Step = 2;        // seconds, the step of the recording
        const double Threshold = 0.1; // metres per step that count as movement

        // busy[crane][i] is the working time in seconds before the moment i * Step.
        readonly float[][] quay, yard;

        public CraneStats(PortData data, HoldOperations holds)
        {
            int samples = (int)Math.Ceiling(data.Duration / Step) + 1;
            quay = Table(data.QuayCraneCount, samples);
            yard = Table(data.YardCraneCount, samples);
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

        public double Quay(int crane, double time) => Percent(quay[crane], time);
        public double Yard(int crane, double time) => Percent(yard[crane], time);
    }
}
