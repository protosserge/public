Shader "PortSimulator/Container"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        CGPROGRAM
        #pragma surface surf Standard vertex:vert finalcolor:finish addshadow fullforwardshadows nofog
        #pragma multi_compile_instancing
        #pragma target 3.5
        #include "PortCommon.cginc"

        UNITY_INSTANCING_BUFFER_START(Props)
            UNITY_DEFINE_INSTANCED_PROP(float4, _Tint)
            UNITY_DEFINE_INSTANCED_PROP(float4, _Info)
        UNITY_INSTANCING_BUFFER_END(Props)

        struct Input
        {
            float3 worldPos;
            float3 localPos;
            float3 face;
            float4 tint;
            float4 info;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            UNITY_SETUP_INSTANCE_ID(v);
            o.tint = UNITY_ACCESS_INSTANCED_PROP(Props, _Tint);
            o.info = UNITY_ACCESS_INSTANCED_PROP(Props, _Info);
            o.localPos = v.vertex.xyz * float3(o.info.x, 2.585, 2.438);
            o.face = v.normal;
        }

        // Corrugated steel: ribs, darkened edges and door bars, fading out with distance.
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 l = IN.localPos;
            float3 e = float3(IN.info.x * 0.5, 1.2925, 1.219) - abs(l);
            bool top = abs(IN.face.y) > 0.5;
            bool end = !top && abs(IN.face.x) > 0.5;
            float fw = length(fwidth(l));
            float detail = 1 - smoothstep(0.05, 0.16, fw);
            float3 a = PortLinear(IN.tint.rgb);
            float u = end ? l.z : l.x;
            float rib = sin(u * (top ? 15.0 : 22.6));
            a *= 1 - (top ? 0.06 : 0.16) * detail * step(0, rib);
            float edge = top ? min(e.x, e.z) : min(end ? e.z : e.x, e.y);
            a *= lerp(0.58, 1, smoothstep(0, 0.09 + fw * 1.1, edge));
            if (end && l.x > 0) a *= 1 - 0.35 * detail * smoothstep(0.05, 0.02, abs(abs(l.z) - 0.62));
            a *= 0.9 + 0.2 * frac(IN.info.y * 7.13);
            o.Albedo = a;
            o.Smoothness = 0.2;
        }

        void finish(Input IN, SurfaceOutputStandard o, inout fixed4 color)
        {
            color.rgb = PortFinish(color.rgb, IN.worldPos, IN.tint.a);
        }
        ENDCG
    }
    Fallback "Diffuse"
}
