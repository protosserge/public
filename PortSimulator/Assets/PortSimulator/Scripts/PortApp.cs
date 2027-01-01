// Entry point: press Play in any (empty) scene. Playback, views, input and interface.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace PortSimulator
{
    public sealed class PortApp : MonoBehaviour
    {
        enum Mode { Port, One, Ship }
        enum CameraMode { Auto, Free, Ride }
        enum Target { Crane, Yard, Car, Ship }

        sealed class Ride
        {
            public Target Kind;
            public int Index;
            public double Az, El, D, U;
            public double? Heading;
            public View From;
            public Vector3? Smoothed;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (FindFirstObjectByType<PortApp>() != null) return;
            new GameObject("PortSimulator").AddComponent<PortApp>();
        }

        static readonly Color[] PlanColors =
        {
            new Color32(64, 120, 255, 255), new Color32(40, 178, 238, 255), new Color32(38, 208, 160, 255), new Color32(150, 216, 72, 255),
            new Color32(248, 208, 60, 255), new Color32(255, 140, 50, 255), new Color32(255, 84, 110, 255), new Color32(222, 92, 224, 255)
        };

        // settings from cfg.json
        double low, high, startTime, pace;
        int firstShip;
        double recordedHigh;
        CraneStats craneStats;
        bool showCraneStats = true;

        PortData data;
        Story story;
        PortRenderer port;
        Overlay overlay;
        Camera cam;
        Light sun;
        Transform land, water;

        double time, real, speed, jumpTimer, jobTimer, hold, noteTimer;
        float fade = 1, xray;
        bool paused, scrubbing, touched;
        // Playback speed chosen with the slider, as a power of ten: -2 is x0.01, 0 is x1.
        const float MaxSpeedFactor = 30;
        float speedPower;
        float SpeedFactor => Mathf.Pow(10, speedPower);
        string note = "";

        Mode mode = Mode.Port;
        List<Trip> tour;
        int tourIndex = -1;
        Job job;
        bool inTour;
        View? follow;
        List<PlanSlot> plan;
        List<Color> planColors;
        int planShip = -1, currentShip;

        CameraMode cameraMode = CameraMode.Auto;
        View intro, goal, view;
        double autoPhase, autoTime, blendTime = 7;
        Ride ride;
        float fov = 33;
        readonly HashSet<KeyCode> keys = new HashSet<KeyCode>();
        Vector2 pressAt;
        float pressTime;
        bool clickCandidate, dragging;

        void Awake()
        {
            var cfgAsset = Resources.Load<TextAsset>("cfg");
            var traceAsset = Resources.Load<TextAsset>("trace");
            var cfg = JObject.Parse(cfgAsset.text);
            low = (double)cfg["lo"];
            high = (double)cfg["hi"];
            startTime = (double)cfg["start"];
            pace = (double)cfg["pace"];
            firstShip = (int)cfg["ship"];
            var roofs = ((JArray)cfg["roofs"]).Select(r => r.Select(v => (double)v).ToArray()).ToArray();

            data = PortData.Load(traceAsset.bytes);
            story = new Story(data);
            currentShip = firstShip;
            time = startTime;
            speed = pace;

            var cube = Instantiate(Resources.GetBuiltinResource<Mesh>("Cube.fbx"));
            var solid = NewMaterial("PortSolid");
            var container = NewMaterial("PortContainer");
            port = new PortRenderer(data, roofs, solid, container, cube);
            // Unloading the holds makes ships stay longer than in the recording.
            craneStats = new CraneStats(data, port.Holds);
            recordedHigh = high;
            high = Math.Max(high, port.Holds.End + 100);
            overlay = new Overlay(cube, NewMaterial("PortOverlay"));

            SetUpScene(cfg["tex"]);

            intro = PortShot(0);
            intro.El += 1.6 * CameraMath.Deg;
            intro.D *= 1.16;
            goal = view = intro;
        }

        static Material NewMaterial(string shader)
        {
            var s = Resources.Load<Shader>("Shaders/" + shader);
            return new Material(s) { enableInstancing = true };
        }

        void SetUpScene(JToken textureRects)
        {
            foreach (var other in FindObjectsByType<Camera>(FindObjectsSortMode.None)) other.enabled = false;
            foreach (var other in FindObjectsByType<Light>(FindObjectsSortMode.None)) other.enabled = false;

            cam = new GameObject("Port camera").AddComponent<Camera>();
            cam.transform.SetParent(transform);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.66f, 0.73f, 0.79f);
            cam.allowMSAA = true;

            sun = new GameObject("Sun").AddComponent<Light>();
            sun.transform.SetParent(transform);
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.shadowBias = 0.05f;
            sun.shadowNormalBias = 0.3f;

            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowResolution = ShadowResolution.VeryHigh;
            QualitySettings.shadowCascades = 4;
            QualitySettings.antiAliasing = 4;

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.66f, 0.85f);
            RenderSettings.ambientEquatorColor = new Color(0.50f, 0.52f, 0.55f);
            RenderSettings.ambientGroundColor = new Color(0.30f, 0.26f, 0.21f);
            Shader.SetGlobalVector("_HazeColor", (Vector4)cam.backgroundColor);

            var ground = NewMaterial("PortGround");
            foreach (var name in new[] { "mid", "far", "plate", "midm", "farm" })
            {
                var t = Resources.Load<Texture2D>(name);
                t.wrapMode = TextureWrapMode.Clamp;
                t.anisoLevel = 8;
                ground.SetTexture("_" + name, t);
            }
            Func<string, Vector4> rect = key =>
            {
                var r = textureRects[key];
                return new Vector4((float)r[0], (float)r[1], (float)r[2], (float)r[3]);
            };
            ground.SetVector("_MidRect", rect("mid"));
            ground.SetVector("_FarRect", rect("far"));
            ground.SetVector("_PlateRect", rect("plate"));

            // Just above zero, so that wheels and bottom containers (0 to 6 cm) touch the ground.
            land = Plane("Land", ground, 0.02f);
            water = Plane("Water", NewMaterial("PortWater"), -2.2f);
        }

        Transform Plane(string name, Material material, float height)
        {
            var mesh = new Mesh { name = name };
            const float s = 16000;
            mesh.vertices = new[] { new Vector3(-s, 0, -s), new Vector3(-s, 0, s), new Vector3(s, 0, s), new Vector3(s, 0, -s) };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            var t = new Vector4(1, 0, 0, -1);
            mesh.tangents = new[] { t, t, t, t };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            var go = new GameObject(name);
            go.transform.SetParent(transform);
            go.transform.position = new Vector3(0, height, 0);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        // ---------------------------------------------------------------- playback

        void Update()
        {
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            Tick(dt);
            real += dt;
            Fly(dt);
            UpdateCamera(dt);

            double wanted = Pace();
            speed += (wanted - speed) * (1 - Math.Exp(-dt * (job != null ? 5 : 2.2)));
            if (!paused && !scrubbing) Advance(dt);

            port.Highlight.On = mode != Mode.Port;
            if (job != null || plan != null) { data.Seek(time); UpdateLights(); }
            port.Update(time, (float)view.D);
            UpdateOverlay();

            UpdateSun();
            CameraMath.Apply(cam, view, fov);
            QualitySettings.shadowDistance = Mathf.Clamp((float)view.D * 3, 200, 1800);
            var centre = new Vector3((float)view.X, 0, (float)view.Y);
            land.position = centre + Vector3.up * 0.02f;
            water.position = centre + Vector3.up * -2.2f;
            Shader.SetGlobalFloat("_Xray", xray);
            Shader.SetGlobalFloat("_PortTime", (float)real);

            port.Draw();
            overlay.Draw();
            CountContainers();
        }

        void Advance(float dt)
        {
            if (jumpTimer > 0)
            {
                jumpTimer += dt;
                if (jumpTimer < 0.7) fade = (float)(1 - jumpTimer / 0.7);
                else
                {
                    if (time > high - 2) time = low;
                    fade = (float)Math.Min(1, (jumpTimer - 0.7) / 0.9);
                    if (jumpTimer > 1.6) { jumpTimer = 0; fade = 1; }
                }
            }
            double before = time;
            time = Math.Min(high, time + dt * speed * SpeedFactor);
            // At high speed one frame must not carry playback past the container being followed.
            if (job != null && before <= job.End + 30) time = Math.Min(time, job.End + 30);
            if (time >= high && jumpTimer == 0) jumpTimer = 0.000001;
        }

        void Tick(float dt)
        {
            float want = mode == Mode.Port ? 0 : 1;
            xray = Mathf.MoveTowards(xray, want, dt * 1.6f);
            if (noteTimer > 0) noteTimer -= dt;
            if (mode == Mode.Port && !touched && real > 2.6 && real < 3) SetMode(Mode.One);
            if (job != null)
            {
                if (!paused || jobTimer < 2.9) jobTimer += dt * Mathf.Max(1, SpeedFactor);
                if (time < job.Start - 30 || time > job.End + 60)
                {
                    // The timeline was moved: pick the next container from there.
                    int k = tour == null ? -1 : tour.FindIndex(t => t.T0 > time + 30);
                    tourIndex = k < 0 ? -1 : k - 1;
                    inTour = true;
                    if (!scrubbing) Next(true);
                }
                else if (time >= job.T1)
                {
                    if (!paused) hold += dt * Mathf.Max(1, SpeedFactor);
                    if (hold > 3.2) Next(true);
                }
            }
            if (plan != null && planShip != currentShip) SetPlan();
        }

        /// <summary>Simulated seconds per real second.</summary>
        double Pace()
        {
            if (job != null)
            {
                if (jobTimer < 2.9) return 0.01;
                return job.Busy.Any(b => time >= b[0] && time < b[1]) ? 14 : 80;
            }
            if (plan != null) return 90;
            double floor = 6;
            if (ride != null) floor = ride.Kind == Target.Ship ? 60 : ride.Kind == Target.Yard ? 9 : 7;
            return PortData.Clamp(pace * Math.Pow(view.D / (Tall ? 295 : 175), 1.35), floor, pace);
        }

        void UpdateSun()
        {
            double t = Math.Min(1, time / data.Duration);
            double el = PortData.Mix(46, 30, t) * CameraMath.Deg, az = PortData.Mix(-112, -62, t) * CameraMath.Deg;
            var toSun = new Vector3((float)(Math.Cos(el) * Math.Cos(az)), (float)Math.Sin(el), (float)(Math.Cos(el) * Math.Sin(az)));
            sun.transform.rotation = Quaternion.LookRotation(-toSun);
            float golden = Mathf.SmoothStep(0, 1, Mathf.Clamp01((float)((30 - el / CameraMath.Deg) / 17)));
            sun.color = Color.Lerp(new Color(1f, 0.95f, 0.86f), new Color(1f, 0.82f, 0.62f), golden);
            sun.intensity = 1.15f;
        }

        // ---------------------------------------------------------------- views

        void SetMode(Mode next, bool quiet = false)
        {
            if (next == mode) return;
            port.Marks.Clear();
            job = null;
            plan = null;
            mode = next;
            ride = null;
            cameraMode = CameraMode.Auto;
            intro = view;
            autoTime = 0;
            blendTime = 2.4;
            if (next == Mode.One && !quiet) Next(false);
            if (next == Mode.Ship) SetPlan();
        }

        void Next(bool keepCamera)
        {
            if (tour == null || tour.Count == 0) tour = story.Tour(low, recordedHigh, firstShip);
            if (tour.Count == 0) return;
            int k = tourIndex + 1;
            if (job != null && !inTour) k = tour.FindIndex(t => t.T0 > time + 30);
            tourIndex = k < 0 || k >= tour.Count ? 0 : k;
            StartJob(tour[tourIndex], true, keepCamera);
        }

        void StartJob(Trip trip, bool fromTour, bool keepCamera)
        {
            port.Marks.Clear();
            job = story.MakeJob(trip);
            job.End = job.T1;
            inTour = fromTour;
            jobTimer = 0;
            hold = 0;
            follow = null;
            port.Marks[job.Box] = Overlay.Hot;
            foreach (var q in job.Above) port.Marks[q.Box] = Overlay.Ice;
            if (Math.Abs(job.Start - time) >= 1)
            {
                time = job.Start;
                jumpTimer = 0.75;
                fade = 0;
            }
            // A camera the viewer placed stays put when the next container comes up by itself.
            if (keepCamera && cameraMode == CameraMode.Free) return;
            ride = null;
            cameraMode = CameraMode.Auto;
            intro = view;
            autoTime = 0;
            blendTime = 2.4;
        }

        void FollowBox(int box)
        {
            var trips = story.Trips(box).Where(t => t.T0 > low && t.T1 < recordedHigh + 600).ToList();
            var trip = trips.FirstOrDefault(t => t.T1 > time) ?? trips.LastOrDefault();
            if (trip == null)
            {
                note = "Этот контейнер не двигается в течение всей записи. Выберите другой.";
                noteTimer = 4;
                return;
            }
            SetMode(Mode.One, true);
            StartJob(trip, false, false);
        }

        void SetPlan()
        {
            port.Marks.Clear();
            planShip = currentShip;
            plan = story.Plan(planShip);
            planColors = new List<Color>();
            var columns = plan.Select(q => (int)Math.Round(q.Target.X / 35.2)).Distinct().OrderBy(v => v).ToList();
            foreach (var q in plan)
            {
                int column = (int)Math.Round(q.Target.X / 35.2) - columns[0];
                int index = (int)Math.Round((double)column / Math.Max(1, columns[columns.Count - 1] - columns[0]) * (PlanColors.Length - 1));
                planColors.Add(PlanColors[index]);
                port.Marks[q.Box] = PlanColors[index];
            }
        }

        void UpdateLights()
        {
            var h = port.Highlight;
            h.Clear();
            Action<int> on = k =>
            {
                if (k >= 1000) h.Trucks.Add(k - 1000);
                else if (k >= 300) h.Yard.Add(k - 300);
                else if (k >= 200) h.Cranes.Add(k - 200);
                else if (k >= 100) h.Agvs.Add(k - 100);
            };
            if (job != null)
            {
                for (int n = 0; n < job.Legs.Count; n++)
                {
                    var leg = job.Legs[n];
                    int k = story.Kind(leg.Loc);
                    double lead = k >= 1000 ? 60 : k >= 300 ? 110 : k >= 200 ? 1e9 : 70;
                    double end = n + 1 < job.Legs.Count ? job.Legs[n + 1].T : job.T1;
                    if (time > (job.Above.Count > 0 && n == 0 ? job.Start - 1 : leg.T - lead) && time < end + 14) on(k);
                }
                foreach (var q in job.Above)
                    if (time > q.T0 - 60 && time < (q.Legs.Count > 1 ? q.Legs[1].T : q.T1) + 4) on(story.Kind(q.Legs[0].Loc));
            }
            if (plan != null) foreach (var q in plan) on(story.Kind(data.Loc[q.Box]));
        }

        void UpdateOverlay()
        {
            overlay.Clear();
            if (job != null)
            {
                float thickness = Mathf.Max(0.35f, (float)view.D * 0.004f);
                double grow = PortData.Clamp((jobTimer - 0.5) / 1.7) * (job.Total + 10);
                overlay.Route(job.Path, Overlay.Hot, time, grow, thickness);
                foreach (var route in job.AsideRoutes) overlay.Route(route, Overlay.Ice, time, double.MaxValue, thickness * 0.6f);
                foreach (var q in job.Above)
                {
                    var p = story.Position(data.Loc[q.Box], time);
                    int k = story.Kind(data.Loc[q.Box]);
                    // Once set down or moved to another truck it no longer matters.
                    if (p != null && (time < q.T0 || (k >= 200 && k < 400))) overlay.Box(p.Value, story.Length(q.Box), Overlay.Ice, 0.9f, true);
                    else if (time > q.T0) port.Marks.Remove(q.Box);
                }
                if (time > job.T0 + 3 && job.Type != JobType.FromRoad) overlay.Box(job.Source, story.Length(job.Box), Overlay.Hot, 0.45f, false);
                if (story.Kind(job.To) <= 15 && time < job.T1)
                {
                    var target = story.Position(job.To, time);
                    if (target != null) overlay.Box(target.Value, story.Length(job.Box), Overlay.Hot, 1, false, 0.5f);
                }
                var me = story.Position(data.Loc[job.Box], time);
                if (me != null) overlay.Box(me.Value, story.Length(job.Box), Overlay.Hot, 1, true, 0.06f);
            }
            if (plan != null)
                for (int i = 0; i < plan.Count; i++)
                    if (time < plan[i].Trip.T1) overlay.Box(plan[i].Target, story.Length(plan[i].Box), planColors[i], 0.7f, false);
        }

        static readonly string[] ShipNames = { "Капитан Иванов", "Капитан Петров", "Капитан Сидоров" };
        int[] shipCounts;

        static string ShipName(int index) => index < ShipNames.Length ? ShipNames[index] : "Судно " + (index + 1);

        /// <summary>Containers still on board of each ship; also picks the ship nearest to the camera target.</summary>
        void CountContainers()
        {
            Func<int, double> distance = k => Math.Abs(data.Ships[k].X + data.Ships[k].Length / 2 - view.X);
            for (int k = 0; k < data.Ships.Length; k++)
                if (distance(k) < distance(currentShip) - 40) currentShip = k;
            if (shipCounts == null) shipCounts = new int[data.Ships.Length];
            Array.Clear(shipCounts, 0, shipCounts.Length);
            for (int b = 0; b < data.BoxCount; b++)
            {
                int ship = data.SlotKind[data.Loc[b]] - 1;
                if (ship >= 0 && ship < shipCounts.Length) shipCounts[ship]++;
            }
        }

        string ShipStatus(int index)
        {
            var s = data.ShipStates[index];
            if (s == null) return time < data.Ships[index].Start ? "ещё не прибыло" : "ушло";
            if (s.Value.Phase == 3 && time >= port.Holds.Begin[index] && time < port.Holds.Finish[index]) return "разгрузка трюмов";
            return s.Value.Phase == 1 ? "подходит" : s.Value.Phase == 3 ? "у причала" : "отходит";
        }

        /// <summary>Working time of every crane as a percentage of the time since the recording began.</summary>
        void DrawCraneLoad()
        {
            for (int i = 0; i < data.QuayCraneCount; i++)
                CraneLabel(data.QuayCranes[i].X, 9, 72,
                    Math.Round(craneStats.Quay(i, time)) + "%  Tср. = " + Math.Round(craneStats.MovesPerHour(i, time)), 136);
            for (int i = 0; i < data.YardCraneCount; i++)
                CraneLabel(data.YardCraneX[i], data.YardCranes[i].Y, 27, Math.Round(craneStats.Yard(i, time)) + "%", 54);
            var storage = port.Holds.Storage;
            for (int i = 0; i < storage.CraneCount; i++)
                CraneLabel(storage.CraneX(i), storage.Crane(i, time).Y, 27, Math.Round(storage.Busy(i, time)) + "%", 54);
        }

        void CraneLabel(double x, double y, double z, string label, float width)
        {
            var p = cam.WorldToScreenPoint(new Vector3((float)x, (float)z, (float)y));
            if (p.z < 0 || p.x < 0 || p.x > Screen.width || p.y < 0 || p.y > Screen.height) return;
            GUI.Box(new Rect(p.x - width / 2, Screen.height - p.y - 11, width, 22), label, tag);
        }

        void DrawShipNames()
        {
            for (int i = 0; i < data.Ships.Length; i++)
            {
                var s = data.ShipStates[i];
                if (s == null) continue;
                double x, y;
                s.Value.ToWorld(data.Ships[i].Length / 2, 0, out x, out y);
                var p = cam.WorldToScreenPoint(new Vector3((float)x, (float)s.Value.Z + 35, (float)y));
                if (p.z < 0 || p.x < 0 || p.x > Screen.width || p.y < 0 || p.y > Screen.height) continue;
                GUI.Box(new Rect(p.x - 120, Screen.height - p.y - 18, 240, 36), ShipName(i), shipTag);
            }
        }

        // ---------------------------------------------------------------- camera

        bool Tall => Screen.height > Screen.width * 1.05f;

        View PortShot(double phase)
        {
            var s = data.Ships[firstShip];
            double centre = s.X + s.Length / 2, swing = Math.Sin(phase / 16 - 0.4);
            return Tall
                ? new View(centre - 6, -8, 8, -38 + 13 * swing, 31 + 3 * Math.Sin(phase / 23), 300 + 18 * Math.Sin(phase / 27))
                : new View(centre + 2, -6, 8, -45 + 17 * swing, 23.5 + 3.5 * Math.Sin(phase / 23), 180 + 16 * Math.Sin(phase / 27));
        }

        View XrayShot(float dt)
        {
            double tall = Tall ? 1.5 : 1;
            if (plan != null)
            {
                var s = data.Ships[planShip];
                return new View(s.X + s.Length / 2, 118, 0, -66 + 9 * Math.Sin(real / 19), 43, 520 * tall);
            }
            double x0 = job.Path.Min(p => p.X), x1 = job.Path.Max(p => p.X), y0 = job.Path.Min(p => p.Y), y1 = job.Path.Max(p => p.Y);
            var wide = new View((x0 + x1) / 2, (y0 + y1) / 2, 0, -62, 47, PortData.Clamp(Math.Max((x1 - x0) * 1.35, (y1 - y0) * 1.7) + 80, 170, 900) * tall);
            var me = story.Position(data.Loc[job.Box], time) ?? job.Source;
            var top = job.Above.FirstOrDefault(q => time < (q.Legs.Count > 1 ? q.Legs[1].T : q.T1));
            var u = top == null ? null : story.Position(data.Loc[top.Box], time);
            bool loaded = time > job.T0;
            bool yard = story.Kind(job.From) == 0 || (loaded && story.Kind(data.Loc[job.Box]) >= 300);
            var f = new View(me.X, me.Y, me.Z, yard ? -58 : -52, yard ? 40 : 33, (yard ? 84 : loaded ? 150 : 112) * tall);
            if (u != null)
            {
                f.X = PortData.Mix(f.X, u.Value.X, 0.4);
                f.Y = PortData.Mix(f.Y, u.Value.Y, 0.4);
                f.Z = PortData.Mix(f.Z, u.Value.Z, 0.4);
            }
            f.Az += 6 * CameraMath.Deg * Math.Sin(real / 11);
            var k = follow ?? f;
            double e = 1 - Math.Exp(-dt * 2.6);
            k.X += (f.X - k.X) * e;
            k.Y += (f.Y - k.Y) * e;
            k.Z += (f.Z - k.Z) * e;
            k.D += (f.D - k.D) * e * 0.45;
            k.El += (f.El - k.El) * e * 0.45;
            k.Az = PortData.Mix(k.Az, f.Az, e * 0.45);
            follow = k;
            Func<View, double, View> aim = (c, n) => { c.X += Math.Cos(c.Az) * c.D * n; c.Y += Math.Sin(c.Az) * c.D * n; return c; };
            return CameraMath.Blend(aim(wide, 0.13), aim(k, 0.07), CameraMath.Ease((jobTimer - 2.7) / 1.8));
        }

        bool RideTarget(Ride r, out Pose p, out bool hasHeading)
        {
            hasHeading = false;
            p = default(Pose);
            switch (r.Kind)
            {
                case Target.Crane: p = data.QuayCranes[r.Index]; p.Z += 3; return true;
                case Target.Yard: p = data.YardCranes[r.Index]; p.Z += 2; return true;
                case Target.Car: p = data.Agvs[r.Index]; p.Z = 2.5; hasHeading = true; return true;
                default:
                    var s = data.ShipStates[r.Index];
                    if (s == null) return false;
                    double x, y;
                    s.Value.ToWorld(data.Ships[r.Index].Length * 0.5, 0, out x, out y);
                    p = new Pose(x, y, s.Value.Z + 4);
                    return true;
            }
        }

        void UpdateCamera(float dt)
        {
            float wantedFov = ride != null && ride.Kind == Target.Crane ? 60 : Tall ? 46 : 33;
            fov += (wantedFov - fov) * (1 - Mathf.Exp(-dt * 2.5f));

            if (cameraMode == CameraMode.Auto)
            {
                autoPhase += dt;
                autoTime += dt;
                var shot = mode == Mode.Port || (job == null && plan == null) ? PortShot(autoPhase) : XrayShot(dt);
                goal = autoTime < blendTime ? CameraMath.Blend(intro, shot, CameraMath.Ease(autoTime / blendTime)) : shot;
                view = goal;
                return;
            }
            if (cameraMode == CameraMode.Ride)
            {
                Pose p;
                bool hasHeading;
                if (!RideTarget(ride, out p, out hasHeading)) { Release(CameraMode.Auto); return; }
                ride.U = Math.Min(1, ride.U + dt / 2.2);
                if (hasHeading)
                {
                    double h = ride.Heading ?? p.H;
                    ride.Heading = h + (CameraMath.Near(h, p.H) - h) * (1 - Math.Exp(-dt * 3));
                }
                var at = new Vector3((float)p.X, (float)p.Y, (float)p.Z);
                ride.Smoothed = ride.Smoothed == null ? at : Vector3.Lerp(ride.Smoothed.Value, at, 1 - Mathf.Exp(-dt * (ride.Kind == Target.Car ? 14 : 9)));
                var s = ride.Smoothed.Value;
                var v = new View { X = s.x, Y = s.y, Z = s.z, Az = ride.Az + (ride.Heading ?? 0), El = ride.El, D = ride.D };
                view = ride.U < 1 ? CameraMath.Blend(ride.From, v, CameraMath.Ease(ride.U)) : v;
                return;
            }
            goal = CameraMath.Limit(goal);
            view = CameraMath.Blend(view, goal, 1 - Math.Exp(-dt * 11));
        }

        void Release(CameraMode next)
        {
            ride = null;
            cameraMode = next;
            goal = view;
            if (next == CameraMode.Auto) { intro = view; autoTime = 0; blendTime = 5; }
        }

        void TakeControl()
        {
            if (cameraMode == CameraMode.Auto) { cameraMode = CameraMode.Free; goal = view; }
        }

        void StartRide(Target kind, int index)
        {
            double az = kind == Target.Crane ? -90 : kind == Target.Yard ? -128 : kind == Target.Car ? 180 : -132;
            double el = kind == Target.Crane ? 57 : kind == Target.Yard ? 36 : kind == Target.Car ? 19 : 17;
            double d = kind == Target.Crane ? 26 : kind == Target.Yard ? 62 : kind == Target.Car ? 36 : 330;
            ride = new Ride
            {
                Kind = kind, Index = index, From = view, D = d * (Tall ? 1.35 : 1), El = el * CameraMath.Deg,
                Az = kind == Target.Car ? az * CameraMath.Deg : CameraMath.Near(view.Az, az * CameraMath.Deg)
            };
            cameraMode = CameraMode.Ride;
        }

        void Rotate(float dx, float dy)
        {
            TakeControl();
            double k = 3.1 / Math.Min(900, Math.Max(Screen.height, 500));
            if (cameraMode == CameraMode.Ride)
            {
                ride.Az -= dx * k;
                ride.El = PortData.Clamp(ride.El + dy * k, 3 * CameraMath.Deg, 84 * CameraMath.Deg);
                return;
            }
            goal.Az -= dx * k;
            goal.El += dy * k;
            goal = CameraMath.Limit(goal);
        }

        void Pan(float dx, float dy)
        {
            TakeControl();
            if (cameraMode == CameraMode.Ride) Release(CameraMode.Free);
            double k = 2 * view.D * Math.Tan(fov * CameraMath.Deg / 2) / Screen.height;
            double c = Math.Cos(view.Az), s = Math.Sin(view.Az), up = 1 / Math.Max(0.35, Math.Sin(view.El));
            goal.X += (s * dx - c * dy * up) * k;
            goal.Y += (-c * dx - s * dy * up) * k;
            goal = CameraMath.Limit(goal);
        }

        void Zoom(double factor)
        {
            TakeControl();
            if (cameraMode == CameraMode.Ride) { ride.D = PortData.Clamp(ride.D * factor, 22, 500); return; }
            goal.D *= factor;
            goal = CameraMath.Limit(goal);
        }

        void Fly(float dt)
        {
            float forward = Axis(KeyCode.W, KeyCode.S), side = Axis(KeyCode.D, KeyCode.A), up = Axis(KeyCode.E, KeyCode.Q);
            if (forward == 0 && side == 0 && up == 0) return;
            if (cameraMode == CameraMode.Ride) Release(CameraMode.Free);
            TakeControl();
            bool fast = keys.Contains(KeyCode.LeftShift) || keys.Contains(KeyCode.RightShift);
            double v = dt * PortData.Clamp(view.D * 0.75, 22, 420) * (fast ? 2.5 : 1);
            double c = Math.Cos(view.Az), s = Math.Sin(view.Az);
            goal.X += (-c * forward - s * side) * v;
            goal.Y += (-s * forward + c * side) * v;
            goal.Z += up * v * 0.6;
            goal = CameraMath.Limit(goal);
        }

        float Axis(KeyCode plus, KeyCode minus) => (keys.Contains(plus) ? 1 : 0) - (keys.Contains(minus) ? 1 : 0);

        // ---------------------------------------------------------------- picking

        /// <summary>The container under a screen point (GUI coordinates), or -1.</summary>
        int PickBox(Vector2 point)
        {
            var ray = cam.ScreenPointToRay(new Vector3(point.x, Screen.height - point.y, 0));
            float best = float.MaxValue;
            int hit = -1;
            for (int b = 0; b < data.BoxCount; b++)
            {
                var q = story.Position(data.Loc[b], time);
                if (q == null) continue;
                var p = q.Value;
                var centre = new Vector3((float)p.X, (float)p.Z, (float)p.Y);
                if (Vector3.Cross(ray.direction, centre - ray.origin).sqrMagnitude > 42) continue;
                var inverse = Quaternion.AngleAxis((float)(p.H * 180 / Math.PI), Vector3.up);
                var local = new Ray(inverse * (ray.origin - centre), inverse * ray.direction);
                var bounds = new Bounds(Vector3.zero, new Vector3((float)story.Length(b), 2.585f, 2.438f));
                float distance;
                if (bounds.IntersectRay(local, out distance) && distance > 0 && distance < best)
                {
                    best = distance;
                    hit = b;
                }
            }
            return hit;
        }

        /// <summary>A crane, driverless truck or ship near a screen point.</summary>
        bool PickMachine(Vector2 point, float radius, out Target kind, out int index)
        {
            float best = radius;
            Target bestKind = Target.Crane;
            int bestIndex = -1;
            Action<Target, int, double, double, double, float> test = (k, i, x, y, z, weight) =>
            {
                var s = cam.WorldToScreenPoint(new Vector3((float)x, (float)z, (float)y));
                if (s.z < 0) return;
                float d = Vector2.Distance(new Vector2(s.x, Screen.height - s.y), point) * weight;
                if (d < best) { best = d; bestKind = k; bestIndex = i; }
            };
            for (int i = 0; i < data.QuayCraneCount; i++)
            {
                var p = data.QuayCranes[i];
                test(Target.Crane, i, p.X, p.Y, p.Z, 1);
                test(Target.Crane, i, p.X, p.Y, 44, 1);
                test(Target.Crane, i, p.X, 3, 22, 1);
                test(Target.Crane, i, p.X, 33, 22, 1);
            }
            for (int i = 0; i < data.YardCraneCount; i++)
            {
                var p = data.YardCranes[i];
                test(Target.Yard, i, p.X, p.Y, p.Z, 1.1f);
                test(Target.Yard, i, p.X, p.Y, 20, 1.1f);
            }
            for (int i = 0; i < data.AgvCount; i++)
            {
                var p = data.Agvs[i];
                test(Target.Car, i, p.X, p.Y, 2, 1.15f);
            }
            for (int i = 0; i < data.Ships.Length; i++)
            {
                var s = data.ShipStates[i];
                if (s == null) continue;
                foreach (double f in new[] { 0.15, 0.5, 0.9 })
                {
                    double x, y;
                    s.Value.ToWorld(data.Ships[i].Length * f, -8, out x, out y);
                    test(Target.Ship, i, x, y, s.Value.Z, 1.25f);
                }
            }
            kind = bestKind;
            index = bestIndex;
            return bestIndex >= 0;
        }

        void Click(Vector2 point)
        {
            if (mode != Mode.Port)
            {
                int box = PickBox(point);
                if (box >= 0) FollowBox(box);
                return;
            }
            Target kind;
            int index;
            if (PickMachine(point, 34, out kind, out index) && !(ride != null && ride.Kind == kind && ride.Index == index)) StartRide(kind, index);
            else if (ride != null) Release(CameraMode.Auto);
        }

        // ---------------------------------------------------------------- interface and input

        GUIStyle text, big, button, tag, shipTag;

        void OnGUI()
        {
            if (text == null)
            {
                text = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true, richText = true };
                big = new GUIStyle(text) { fontSize = 19, fontStyle = FontStyle.Bold };
                button = new GUIStyle(GUI.skin.button) { fontSize = 15 };
                tag = new GUIStyle(GUI.skin.box) { fontSize = 14, alignment = TextAnchor.MiddleCenter };
                tag.normal.textColor = Color.white;
                shipTag = new GUIStyle(tag) { fontSize = 21 };
            }
            var e = Event.current;
            if (fade < 1)
            {
                GUI.color = new Color(0.03f, 0.07f, 0.10f, 1 - fade);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
            if (shipCounts == null) return;
            if (showCraneStats) DrawCraneLoad();
            DrawShipNames();
            if (job != null) DrawTags();

            float scale = Mathf.Max(1, Screen.height / 900f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float width = Screen.width / scale, height = Screen.height / scale;

            var panel = new Rect(12, 12, 480, (job != null ? 230 : 130) + 22 * data.Ships.Length);
            GUI.Box(panel, GUIContent.none);
            GUILayout.BeginArea(new Rect(panel.x + 10, panel.y + 8, panel.width - 20, panel.height - 16));
            if (job != null) DrawJob();
            GUILayout.Label("Осталось контейнеров на судах:", text);
            for (int i = 0; i < data.Ships.Length; i++)
                GUILayout.Label(ShipName(i) + ": палуба <b>" + (shipCounts[i] + port.Holds.CountShortInShip(i, time)) + "</b>, трюм <b>" + port.Holds.CountInShip(i, time) + "</b> (" + ShipStatus(i) + ")", text);
            if (plan != null) GUILayout.Label("Цвет — участок склада. Контуры — пустые места, ждущие судно «" + ShipName(planShip) + "».", text);
            GUILayout.Label("Порт смоделирован: это воспроизведение симуляции.", text);
            GUILayout.EndArea();

            var views = new Rect(width - 432, 12, 420, 34);
            string[] names = { "Порт", "Один контейнер", "Всё судно" };
            for (int i = 0; i < 3; i++)
            {
                GUI.color = (int)mode == i ? new Color(1f, 0.8f, 0.5f) : Color.white;
                if (GUI.Button(new Rect(views.x + i * 141, views.y, 138, views.height), names[i], button))
                {
                    touched = true;
                    SetMode((Mode)i);
                }
            }
            GUI.color = Color.white;
            var auto = new Rect(width - 168, 52, 156, 30);
            if (cameraMode != CameraMode.Auto && GUI.Button(auto, "Автокамера", button)) { Release(CameraMode.Auto); blendTime = 2; }

            var statsButton = new Rect(width - 252, 88, 240, 30);
            if (GUI.Button(statsButton, showCraneStats ? "Показатели кранов: вкл." : "Показатели кранов: выкл.", button))
                showCraneStats = !showCraneStats;

            if (noteTimer > 0) GUI.Box(new Rect(width / 2 - 270, height - 196, 540, 30), note, tag);
            GUI.Label(new Rect(14, height - 76, width - 28, 24),
                "ЛКМ — вращать или выбрать, ПКМ — двигать, колесо — масштаб, W A S D Q E — полёт, пробел — пауза", text);

            var speedPanel = new Rect(width - 272, height - 158, 260, 76);
            GUI.Box(speedPanel, GUIContent.none);
            GUI.Label(new Rect(speedPanel.x + 10, speedPanel.y + 4, 180, 24),
                "Скорость: ×" + SpeedFactor.ToString(SpeedFactor < 1 ? "0.00" : "0.0"), text);
            if (GUI.Button(new Rect(speedPanel.xMax - 58, speedPanel.y + 5, 50, 22), "×1", button)) speedPower = 0;
            speedPower = GUI.HorizontalSlider(new Rect(speedPanel.x + 10, speedPanel.y + 31, speedPanel.width - 20, 16), speedPower, -2, Mathf.Log10(MaxSpeedFactor));
            var passed = TimeSpan.FromSeconds(time);
            GUI.Label(new Rect(speedPanel.x + 10, speedPanel.y + 48, speedPanel.width - 20, 24),
                "Время виртуальное: " + passed.Days + " д " + passed.Hours + " ч " + passed.Minutes + " мин", text);

            var line = new Rect(14, height - 40, width - 28, 20);
            float value = GUI.HorizontalSlider(line, (float)time, (float)low, (float)(high - 1));
            if (Mathf.Abs(value - (float)time) > 0.01f)
            {
                time = value;
                scrubbing = true;
                touched = true;
                jumpTimer = 0;
                fade = 1;
            }
            if (e.rawType == EventType.MouseUp) scrubbing = false;

            var mouse = e.mousePosition;
            bool overUi = panel.Contains(mouse) || views.Contains(mouse) || auto.Contains(mouse) || statsButton.Contains(mouse) || speedPanel.Contains(mouse) || mouse.y > height - 46;
            GUI.matrix = Matrix4x4.identity;
            HandleInput(e, overUi);
        }

        void HandleInput(Event e, bool overUi)
        {
            switch (e.type)
            {
                case EventType.MouseDown:
                    if (overUi) break;
                    touched = true;
                    dragging = true;
                    pressAt = e.mousePosition;
                    pressTime = Time.unscaledTime;
                    clickCandidate = e.button == 0;
                    break;
                case EventType.MouseDrag:
                    if (!dragging) break;
                    if (Vector2.Distance(e.mousePosition, pressAt) > 7) clickCandidate = false;
                    if (clickCandidate) break;
                    if (e.button != 0 || e.shift || e.control) Pan(e.delta.x, e.delta.y);
                    else Rotate(e.delta.x, e.delta.y);
                    break;
                case EventType.ScrollWheel:
                    touched = true;
                    Zoom(Math.Exp(PortData.Clamp(e.delta.y * 18, -160, 160) * 0.0016));
                    break;
                case EventType.KeyDown:
                    if (e.keyCode == KeyCode.None) break;
                    touched = true;
                    if (e.keyCode == KeyCode.Space && !keys.Contains(KeyCode.Space)) paused = !paused;
                    if (e.keyCode == KeyCode.N && job != null) Next(false);
                    if (e.keyCode == KeyCode.Escape && ride != null) Release(CameraMode.Auto);
                    keys.Add(e.keyCode);
                    break;
                case EventType.KeyUp:
                    keys.Remove(e.keyCode);
                    break;
            }
            if (e.rawType == EventType.MouseUp && dragging)
            {
                dragging = false;
                if (clickCandidate && Time.unscaledTime - pressTime < 0.45f) Click(e.mousePosition);
                clickCandidate = false;
            }
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused) keys.Clear();
        }

        void DrawJob()
        {
            var steps = new List<string>();
            if (job.Above.Count > 0 && job.Type != JobType.FromRoad) steps.Add("Снять верхние");
            if (job.Type == JobType.FromShip) steps.AddRange(new[] { "Кран", "Беспилотный тягач", "Складской кран", "На месте" });
            else if (job.Type == JobType.ToRoad) steps.AddRange(new[] { "Складской кран", "Грузовик", "Уехал" });
            else if (job.Type == JobType.FromRoad) steps.AddRange(new[] { "Грузовик", "Складской кран", "На месте" });
            else steps.AddRange(new[] { "Складской кран", "Новое место" });

            int left = job.Above.Count(q => time < (q.Legs.Count > 1 ? q.Legs[1].T : q.T1));
            int kind = -1;
            foreach (var leg in job.Legs) if (time >= leg.T) kind = story.Kind(leg.Loc);
            int o = job.Above.Count > 0 && job.Type != JobType.FromRoad ? 1 : 0, step = 0;
            string now;
            if (time >= job.T1 - 0.5)
            {
                step = steps.Count - 1;
                now = job.Type == JobType.ToRoad ? "Погружен на грузовик и покидает порт." : "На своём месте.";
            }
            else if (kind < 0)
                now = left > 0 ? "Оранжевый завален. Сначала нужно убрать контейнеры сверху: " + left + "."
                    : job.Type == JobType.FromShip ? "За ним едет кран."
                    : job.T0 - time > 60 ? "Свободен. Ждёт свой грузовик." : "За ним едет складской кран.";
            else if (kind >= 1000)
            {
                step = job.Type == JobType.FromRoad ? 0 : o + 1;
                now = job.Type == JobType.FromRoad ? "Прибывает по дороге." : "Погружен на грузовик и покидает порт.";
            }
            else if (kind >= 300)
            {
                step = job.Type == JobType.FromShip ? o + 2 : job.Type == JobType.FromRoad ? 1 : o;
                now = job.Type == JobType.ToRoad ? "Складской кран грузит его на грузовик." : "Складской кран ставит его на место.";
            }
            else if (kind >= 200) { step = o; now = "Кран снимает его с судна."; }
            else { step = o + 1; now = "Беспилотный тягач везёт его на место хранения."; }

            GUILayout.Label(now, big);
            GUILayout.Label(string.Join("  ›  ", steps.Select((s, n) => n == step ? "<color=#ff9a4a><b>" + s + "</b></color>" : n < step ? "<color=#8a8a8a>" + s + "</color>" : s)), text);
            if (GUILayout.Button("Следующий контейнер (N)", button)) Next(false);
        }

        void DrawTags()
        {
            var me = story.Position(data.Loc[job.Box], time);
            var top = job.Above.FirstOrDefault(q => time < q.T0 + 25 && time < (q.Legs.Count > 1 ? q.Legs[1].T : q.T1));
            bool there = job.Type != JobType.ToRoad && time < job.T1;
            if (time < job.T1 - 1 || !there) Tag(me, "Этот", 0);
            if (there) Tag(story.Position(job.To, time), "Сюда", 0);
            if (top != null) Tag(story.Position(data.Loc[top.Box], time), "Сначала этот", 30);
        }

        void Tag(Pose? p, string label, float up)
        {
            if (p == null) return;
            var s = cam.WorldToScreenPoint(new Vector3((float)p.Value.X, (float)p.Value.Z + 3, (float)p.Value.Y));
            if (s.z < 0) return;
            float x = Mathf.Clamp(s.x, 70, Screen.width - 70), y = Mathf.Clamp(Screen.height - s.y - up, 110, Screen.height - 90);
            GUI.Box(new Rect(x - 62, y - 28, 124, 24), label, tag);
        }
    }
}
