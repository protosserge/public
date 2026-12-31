Shader "PortSimulator/Water"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        CGPROGRAM
        #pragma surface surf Standard finalcolor:finish fullforwardshadows nofog
        #pragma target 3.5
        #include "PortCommon.cginc"

        struct Input { float3 worldPos; };

        float2 Wave(float2 p, float2 direction, float length, float speed)
        {
            float2 d = normalize(direction);
            float phase = dot(p, d) * 6.2831853 / length + _PortTime * speed;
            return d * cos(phase);
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float2 p = IN.worldPos.xz;
            float fade = saturate(1 - distance(_WorldSpaceCameraPos, IN.worldPos) / 2200);
            float2 slope = Wave(p, float2(1, 0.4), 37, 1.1) * 0.05 + Wave(p, float2(-0.6, 1), 19, 1.5) * 0.045
                         + Wave(p, float2(0.2, -1), 8.3, 2.3) * 0.035 + Wave(p, float2(1, 1), 4.1, 3.1) * 0.025;
            slope *= fade;
            // The plane is horizontal, so tangent space follows world x and z.
            o.Normal = normalize(float3(slope.x, -slope.y, 1));
            o.Albedo = PortLinear(float3(0.06, 0.24, 0.28));
            o.Smoothness = 0.82;
            o.Metallic = 0.15;
        }

        void finish(Input IN, SurfaceOutputStandard o, inout fixed4 color)
        {
            color.rgb = PortFinish(color.rgb, IN.worldPos, 0);
        }
        ENDCG
    }
    Fallback "Diffuse"
}
