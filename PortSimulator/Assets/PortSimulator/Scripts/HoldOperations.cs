// Hatch covers and cargo in the holds. The recording only unloads the deck, so this part is
// calculated here: when a quay crane has finished on deck, it lifts a hatch cover to the quay,
// unloads the containers under it onto driverless trucks, and puts the cover back.
// The ship stays at the berth until its holds are empty. No UnityEngine dependency.
using System;
using System.Collections.Generic;

namespace PortSimulator
{
    public sealed class HoldOperations
    {
        public const double HoldFloor = -7.4;        // metres below the deck, above the water line
        public const int Tiers = 2;
        const int RowsPerCover = 4;
        const double CoverSeconds = 40, BoxSeconds = 40, DriveSeconds = 16;
        const double Travel = 34;                    // spreader height when moving across
        const double CoverQuayY = 8, TruckY = 24, TruckExitY = 110;

        public sealed class HoldBox
        {
            public int Ship;
            public double X, Y, Z;                   // relative to the ship
            public bool Short;                       // second container of a pair on deck
            public int Partner;                      // the recorded container of that pair
            internal int Trip = -1;                  // its number in the yard storage
            internal Step Step;
        }

        internal enum Kind { CoverOff, Box, CoverOn }

        internal sealed class Step
        {
            public Kind Kind;
            public double Start, Duration;
            public int Ship;
            public Cover Cover;
            public HoldBox Box;
            public double Grab => Start + 0.35 * Duration;
            public double Release => Start + 0.84 * Duration;
            public double End => Start + Duration;
        }

        readonly PortData data;
        readonly List<Step>[] cranes;
        public readonly List<HoldBox> Boxes = new List<HoldBox>();
        readonly Dictionary<Cover, List<Step>> covers = new Dictionary<Cover, List<Step>>();
        public readonly double[] Begin, Finish;      // per ship
        public double LastGone { get; private set; }
        public readonly ShortStorage Storage = new ShortStorage();
        public double End => Math.Max(LastGone, Storage.End);
        // Moments when each crane takes a recorded container that shares its place on deck.
        readonly List<double>[] pairLifts;

        public HoldOperations(PortData data)
        {
            this.data = data;
            cranes = new List<Step>[data.QuayCraneCount];
            Begin = new double[data.Ships.Length];
            Finish = new double[data.Ships.Length];

            // Which crane worked each hatch on deck, and when each crane became free.
            var free = new double[data.QuayCraneCount];
            var lifts = new Dictionary<Cover, int[]>();
            foreach (var m in data.Moves)
            {
                int from = data.SlotKind[m.From], to = data.SlotKind[m.To];
                if (from >= 200 && from < 200 + data.QuayCraneCount) free[from - 200] = Math.Max(free[from - 200], m.Time / 10.0);
                if (from < 1 || from > data.Ships.Length || to < 200 || to >= 200 + data.QuayCraneCount) continue;
                Cover nearest = null;
                foreach (var c in data.Covers)
                    if (c.Ship == from - 1 && Math.Abs(c.X - data.SlotX[m.From]) < 6.6 &&
                        (nearest == null || Math.Abs(c.Y - data.SlotY[m.From]) < Math.Abs(nearest.Y - data.SlotY[m.From])))
                        nearest = c;
                if (nearest == null) continue;
                int[] count;
                if (!lifts.TryGetValue(nearest, out count)) lifts[nearest] = count = new int[data.QuayCraneCount];
                count[to - 200]++;
            }

            // Where each recorded container of a pair is picked up, and by which crane.
            var paired = new HashSet<int>(data.Pairs);
            var second = new List<HoldBox>[data.QuayCraneCount];
            pairLifts = new List<double>[data.QuayCraneCount];
            for (int c = 0; c < data.QuayCraneCount; c++)
            {
                second[c] = new List<HoldBox>();
                pairLifts[c] = new List<double>();
            }
            foreach (var m in data.Moves)
            {
                int from = data.SlotKind[m.From], crane = data.SlotKind[m.To] - 200;
                if (from < 1 || from > data.Ships.Length || crane < 0 || crane >= data.QuayCraneCount || !paired.Remove(m.Box)) continue;
                pairLifts[crane].Add(m.Time / 10.0);
                second[crane].Add(new HoldBox
                {
                    Ship = from - 1, Short = true, Partner = m.Box,
                    X = data.SlotX[m.From] + 2 * PortData.PairOffset, Y = data.SlotY[m.From], Z = data.SlotZ[m.From]
                });
            }

            // First each crane takes off the second containers, top ones first, one at a time.
            var clock = new double[data.QuayCraneCount];
            var ready = new Dictionary<Cover, double>();
            for (int crane = 0; crane < data.QuayCraneCount; crane++)
            {
                cranes[crane] = new List<Step>();
                clock[crane] = free[crane] + 40;
                second[crane].Sort((a, b) => a.Ship != b.Ship ? a.Ship.CompareTo(b.Ship) : a.X != b.X ? a.X.CompareTo(b.X)
                    : a.Z != b.Z ? b.Z.CompareTo(a.Z) : a.Y.CompareTo(b.Y));
                foreach (var box in second[crane])
                {
                    double t = Math.Max(clock[crane], data.Ships[box.Ship].Moored + 60);
                    var step = new Step { Kind = Kind.Box, Start = t, Duration = BoxSeconds, Ship = box.Ship, Box = box };
                    cranes[crane].Add(step);
                    box.Step = step;
                    Boxes.Add(box);
                    clock[crane] = step.End;
                    Finish[box.Ship] = Math.Max(Finish[box.Ship], step.End);
                    // A hatch cover stays on until nothing stands on it.
                    foreach (var c in data.Covers)
                        if (c.Ship == box.Ship && Math.Abs(c.X - box.X) < 6.6 && Math.Abs(c.Y - box.Y) <= c.Width / 2 + 1.3)
                            ready[c] = Math.Max(ready.ContainsKey(c) ? ready[c] : 0, step.End);
                }
            }

            // Trucks and yard places, in the order the containers come down to the quay.
            var trips = new List<HoldBox>(Boxes);
            trips.Sort((a, b) => a.Step.Release.CompareTo(b.Step.Release));
            foreach (var box in trips)
            {
                // A moored ship. ShipAt cannot be asked yet: departure times are not final here.
                double x = data.Ships[box.Ship].X + box.X;
                box.Trip = Storage.Add(x, box.Step.Release);
            }

            var work = new List<Cover>[data.QuayCraneCount];
            foreach (var pair in lifts)
            {
                int best = 0;
                for (int i = 1; i < pair.Value.Length; i++) if (pair.Value[i] > pair.Value[best]) best = i;
                (work[best] ?? (work[best] = new List<Cover>())).Add(pair.Key);
            }

            for (int crane = 0; crane < data.QuayCraneCount; crane++)
            {
                if (work[crane] == null) continue;
                work[crane].Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
                double t = clock[crane];
                foreach (var cover in work[crane])
                {
                    var ship = data.Ships[cover.Ship];
                    t = Math.Max(t, ship.Moored + 60);
                    if (ready.ContainsKey(cover)) t = Math.Max(t, ready[cover]);
                    var boxes = new List<HoldBox>();
                    for (int tier = Tiers - 1; tier >= 0; tier--)
                        for (int row = 0; row < RowsPerCover; row++)
                        {
                            double y = cover.Y + (row - (RowsPerCover - 1) / 2.0) * 2.5;
                            // Near the bow the hull is too narrow for the outer rows.
                            if (Math.Abs(y) + 1.22 > PortGeometry.HoldHalfWidth(ship, cover.X, HoldFloor)) continue;
                            boxes.Add(new HoldBox { Ship = cover.Ship, X = cover.X, Y = y, Z = HoldFloor + 1.295 + tier * 2.59 });
                        }
                    if (boxes.Count == 0) continue;
                    covers[cover] = new List<Step>();
                    Action<Kind, double, HoldBox> add = (kind, seconds, box) =>
                    {
                        var step = new Step { Kind = kind, Start = t, Duration = seconds, Ship = cover.Ship, Cover = cover, Box = box };
                        cranes[crane].Add(step);
                        if (box != null) { box.Step = step; Boxes.Add(box); }
                        else covers[cover].Add(step);
                        t += seconds;
                    };
                    add(Kind.CoverOff, CoverSeconds, null);
                    foreach (var box in boxes) add(Kind.Box, BoxSeconds, box);
                    add(Kind.CoverOn, CoverSeconds, null);
                    Begin[cover.Ship] = Begin[cover.Ship] == 0 ? covers[cover][0].Start : Math.Min(Begin[cover.Ship], covers[cover][0].Start);
                    Finish[cover.Ship] = Math.Max(Finish[cover.Ship], t);
                }
            }

            // Ships leave only after their holds are done.
            for (int i = 0; i < data.Ships.Length; i++)
            {
                var s = data.Ships[i];
                double stay = Math.Max(s.Depart, Finish[i] + 60);
                s.Gone += stay - s.Depart;
                s.Depart = stay;
            }
            data.SeparateDepartures();
            foreach (var s in data.Ships) LastGone = Math.Max(LastGone, s.Gone);
        }

        // Where the load is picked up or put down, as the height of the spreader.
        Pose Hatch(Step s, double time)
        {
            var ship = data.ShipAt(s.Ship, time) ?? default(ShipState);
            return new Pose(ship.X + s.Cover.X, ship.Y + s.Cover.Y, ship.Z + 1.0);
        }

        Pose InHold(HoldBox b, double time)
        {
            var ship = data.ShipAt(b.Ship, time) ?? default(ShipState);
            return new Pose(ship.X + b.X, ship.Y + b.Y, ship.Z + b.Z);
        }

        void Ends(Step s, double time, out Pose source, out Pose target)
        {
            if (s.Kind == Kind.Box)
            {
                var p = InHold(s.Box, time);
                source = new Pose(p.X, p.Y, p.Z + 1.295);
                target = new Pose(p.X, TruckY, 3.055 + 1.295);
                return;
            }
            var hatch = Hatch(s, time);
            var quay = new Pose(hatch.X, CoverQuayY, 0.95);
            if (s.Kind == Kind.CoverOff) { source = hatch; target = quay; }
            else { source = quay; target = hatch; }
        }

        static double Smooth(double a, double b, double u)
        {
            double t = PortData.Clamp((u - a) / (b - a));
            return t * t * (3 - 2 * t);
        }

        static Pose Between(Pose a, Pose b, double t) =>
            new Pose(PortData.Mix(a.X, b.X, t), PortData.Mix(a.Y, b.Y, t), PortData.Mix(a.Z, b.Z, t));

        /// <summary>Moves the quay cranes that are working on holds. Call after PortData.SetTime.</summary>
        public void Apply(double time)
        {
            for (int crane = 0; crane < cranes.Length; crane++)
            {
                // The recorded container of a pair stands off the middle of its place, so the crane reaches over.
                double reach = 0;
                foreach (double lift in pairLifts[crane]) reach = Math.Max(reach, 1 - Math.Abs(time - lift) / 15);
                if (reach > 0) data.QuayCranes[crane].X -= PortData.PairOffset * reach * reach * (3 - 2 * reach);

                var steps = cranes[crane];
                if (steps.Count == 0) continue;
                var recorded = data.QuayCranes[crane];
                double first = steps[0].Start, last = steps[steps.Count - 1].End;
                if (time < first - 30 || time > last + 60) continue;

                int i = 0;
                while (i + 1 < steps.Count && steps[i + 1].Start <= time) i++;
                var step = steps[i];
                double u = PortData.Clamp((time - step.Start) / step.Duration);

                Pose source, target, previous;
                Ends(step, time, out source, out target);
                if (i == 0) previous = new Pose(source.X, source.Y, Travel);
                else
                {
                    Pose unused;
                    Ends(steps[i - 1], time, out unused, out previous);
                    previous.Z = Travel;
                }
                var aboveSource = new Pose(source.X, source.Y, Travel);
                var aboveTarget = new Pose(target.X, target.Y, Travel);

                Pose p;
                if (u < 0.20) p = Between(previous, aboveSource, Smooth(0, 0.20, u));
                else if (u < 0.37) p = Between(aboveSource, source, Smooth(0.20, 0.33, u));
                else if (u < 0.50) p = Between(source, aboveSource, Smooth(0.37, 0.50, u));
                else if (u < 0.68) p = Between(aboveSource, aboveTarget, Smooth(0.50, 0.68, u));
                else if (u < 0.86) p = Between(aboveTarget, target, Smooth(0.68, 0.82, u));
                else p = Between(target, aboveTarget, Smooth(0.86, 1, u));

                // Blend from and back to the recorded position of the crane.
                if (time < first) p = Between(recorded, new Pose(source.X, source.Y, Travel), Smooth(first - 30, first, time));
                else if (time > last) p = Between(aboveTarget, recorded, Smooth(last, last + 60, time));
                data.QuayCranes[crane] = p;
            }
        }

        public bool InShip(HoldBox b, double time) => time < b.Step.Grab;

        /// <summary>A hold container outside the ship: on the spreader or on a truck. Null once it has left.</summary>
        public Pose? Unloaded(HoldBox b, double time, out Pose? truck)
        {
            truck = null;
            var s = b.Step;
            if (b.Short)
            {
                truck = Storage.Truck(b.Trip, time);
                return Storage.Box(b.Trip, time);
            }
            double x = (data.ShipAt(b.Ship, s.Grab) ?? default(ShipState)).X + b.X;
            double heading = -Math.PI / 2;

            // The truck drives in, waits under the crane, and takes the container inland.
            double arrive = s.Release - DriveSeconds, leave = s.Release + 3, gone = leave + DriveSeconds;
            if (time < arrive || time > gone) { }
            else if (time < s.Release) truck = new Pose(x, PortData.Mix(TruckExitY, TruckY, Smooth(arrive, s.Release, time)), 0, heading);
            else truck = new Pose(x, PortData.Mix(TruckY, TruckExitY, Smooth(leave, gone, time)), 0, heading);

            if (time < s.Grab || time > gone) return null;
            if (time >= s.Release) return new Pose(x, truck.Value.Y, 3.055, heading);
            return null; // on the spreader: see Carried
        }

        /// <summary>The hold container hanging from a crane at this time, if any.</summary>
        public bool Carried(HoldBox b, double time) => time >= b.Step.Grab && time < b.Step.Release;

        public double PickupTime(HoldBox b) => b.Step.Grab;

        public int Crane(HoldBox b)
        {
            for (int i = 0; i < cranes.Length; i++) if (cranes[i].Contains(b.Step)) return i;
            return -1;
        }

        /// <summary>Where a hatch cover is, or null if it is on its hatch.</summary>
        public Pose? CoverPose(Cover cover, double time)
        {
            List<Step> steps;
            if (!covers.TryGetValue(cover, out steps)) return null;
            Step off = steps[0], on = steps[1];
            if (time < off.Grab || time >= on.Release) return null;
            if (time >= off.Release && time < on.Grab)
                return new Pose((data.ShipAt(cover.Ship, off.Grab) ?? default(ShipState)).X + cover.X, CoverQuayY, 0.45);
            var step = time < off.Release ? off : on;
            for (int i = 0; i < cranes.Length; i++)
                if (cranes[i].Contains(step))
                {
                    var q = data.QuayCranes[i];
                    return new Pose(q.X, q.Y, q.Z - 0.5);
                }
            return null;
        }

        public int CountInShip(int ship, double time)
        {
            int n = 0;
            foreach (var b in Boxes) if (!b.Short && b.Ship == ship && InShip(b, time)) n++;
            return n;
        }

        /// <summary>Second containers of short pairs still on deck.</summary>
        public int CountShortInShip(int ship, double time)
        {
            int n = 0;
            foreach (var b in Boxes) if (b.Short && b.Ship == ship && InShip(b, time)) n++;
            return n;
        }
    }
}
