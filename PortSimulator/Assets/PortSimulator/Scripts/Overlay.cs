// X-ray overlay: outlined boxes and routes, drawn over the scene.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace PortSimulator
{
    public sealed class Overlay
    {
        public static readonly Color Hot = new Color32(255, 122, 36, 255);
        public static readonly Color Ice = new Color32(120, 205, 255, 255);

        readonly InstanceBatch batch;

        public Overlay(Mesh cube, Material material) { batch = new InstanceBatch(cube, material, false); }

        public void Clear() => batch.Clear();
        public void Draw() => batch.Draw();

        static Vector3 U(double x, double y, double z) => new Vector3((float)x, (float)z, (float)y);

        /// <summary>Outline of a container; fill adds a translucent body.</summary>
        public void Box(Pose p, double length, Color color, float alpha, bool fill, float grow = 0)
        {
            var size = new Vector3((float)length + grow, 2.585f + grow, 2.438f + grow);
            var centre = U(p.X, p.Y, p.Z);
            var turn = Quaternion.AngleAxis((float)(-p.H * 180 / Math.PI), Vector3.up);
            var tint = new Vector4(color.r, color.g, color.b, alpha);
            const float t = 0.16f;
            for (int axis = 0; axis < 3; axis++)
                foreach (int a in new[] { -1, 1 })
                    foreach (int b in new[] { -1, 1 })
                    {
                        int i = (axis + 1) % 3, j = (axis + 2) % 3;
                        Vector3 offset = Vector3.zero, scale = new Vector3(t, t, t);
                        offset[i] = a * size[i] / 2;
                        offset[j] = b * size[j] / 2;
                        scale[axis] = size[axis];
                        batch.Add(Matrix4x4.TRS(centre + turn * offset, turn, scale), tint);
                    }
            if (fill) batch.Add(Matrix4x4.TRS(centre, turn, size), new Vector4(color.r, color.g, color.b, alpha * 0.25f));
        }

        /// <summary>A route up to the length grow; parts already travelled are faint.</summary>
        public void Route(List<PathPoint> path, Color color, double now, double grow, float thickness)
        {
            double travelled = 0;
            for (int i = 0; i + 1 < path.Count && travelled < grow; i++)
            {
                Vector3 a = U(path[i].X, path[i].Y, path[i].Z), b = U(path[i + 1].X, path[i + 1].Y, path[i + 1].Z);
                Vector3 d = b - a;
                float length = d.magnitude;
                travelled += length;
                if (length < 0.01f) continue;
                float alpha = path[i].T <= now ? 0.22f : 0.95f;
                batch.Add(Matrix4x4.TRS((a + b) / 2, Quaternion.LookRotation(d), new Vector3(thickness, thickness, length)),
                    new Vector4(color.r, color.g, color.b, alpha));
            }
        }
    }
}
