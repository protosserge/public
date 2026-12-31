// Orbit camera state. Angles are radians, positions are source coordinates (Z up).
using System;
using UnityEngine;

namespace PortSimulator
{
    public struct View
    {
        public double X, Y, Z, Az, El, D;
        public View(double x, double y, double z, double azDegrees, double elDegrees, double d)
        {
            X = x; Y = y; Z = z; Az = azDegrees * CameraMath.Deg; El = elDegrees * CameraMath.Deg; D = d;
        }
    }

    public static class CameraMath
    {
        public const double Deg = Math.PI / 180;

        /// <summary>The angle equivalent to target that is nearest to from.</summary>
        public static double Near(double from, double target) => from + Math.Atan2(Math.Sin(target - from), Math.Cos(target - from));

        public static double Ease(double t)
        {
            t = PortData.Clamp(t);
            return t * t * t * (t * (6 * t - 15) + 10);
        }

        public static View Blend(View a, View b, double t)
        {
            return new View
            {
                X = PortData.Mix(a.X, b.X, t), Y = PortData.Mix(a.Y, b.Y, t), Z = PortData.Mix(a.Z, b.Z, t),
                Az = PortData.Mix(a.Az, Near(a.Az, b.Az), t), El = PortData.Mix(a.El, b.El, t),
                D = Math.Exp(PortData.Mix(Math.Log(a.D), Math.Log(b.D), t))
            };
        }

        public static View Limit(View v)
        {
            v.X = PortData.Clamp(v.X, -900, 1700);
            v.Y = PortData.Clamp(v.Y, -900, 1100);
            v.Z = PortData.Clamp(v.Z, 0, 90);
            v.D = PortData.Clamp(v.D, 10, 2200);
            double floor = Math.Max(-75 * Deg, Math.Asin(PortData.Clamp((1.6 - v.Z) / v.D, -1, 1)));
            v.El = PortData.Clamp(v.El, floor, 88 * Deg);
            return v;
        }

        public static void Apply(Camera camera, View v, float fieldOfView)
        {
            double c = Math.Cos(v.El);
            double x = v.X + v.D * c * Math.Cos(v.Az), y = v.Y + v.D * c * Math.Sin(v.Az), z = Math.Max(1.5, v.Z + v.D * Math.Sin(v.El));
            var eye = new Vector3((float)x, (float)z, (float)y);
            var target = new Vector3((float)v.X, (float)v.Z, (float)v.Y);
            camera.transform.position = eye;
            camera.transform.rotation = Quaternion.LookRotation(target - eye, Vector3.up);
            camera.fieldOfView = fieldOfView;
            camera.nearClipPlane = Mathf.Max(1, (float)v.D * 0.03f);
            camera.farClipPlane = 40000;
        }
    }
}
