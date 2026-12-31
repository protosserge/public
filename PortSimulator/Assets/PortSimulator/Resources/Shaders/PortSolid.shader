Shader "PortSimulator/Solid"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        Cull Off
        CGPROGRAM
        #pragma surface surf Standard vertex:vert finalcolor:finish addshadow fullforwardshadows nofog
        #pragma multi_compile_instancing
        #pragma target 3.5
        #include "PortCommon.cginc"

        UNITY_INSTANCING_BUFFER_START(Props)
            UNITY_DEFINE_INSTANCED_PROP(float4, _Tint)
        UNITY_INSTANCING_BUFFER_END(Props)

        struct Input
        {
            float3 worldPos;
            float4 color : COLOR;
            float4 tint;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            UNITY_SETUP_INSTANCE_ID(v);
            o.tint = UNITY_ACCESS_INSTANCED_PROP(Props, _Tint);
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float kind = floor(IN.color.a * 255 + 0.5);
            float3 c = PortLinear(IN.color.rgb);
            if (kind == 1 || kind == 4) c = PortLinear(IN.tint.rgb);
            if (kind == 4 && IN.worldPos.y + 2.2 < 1.25) c = float3(0.15, 0.035, 0.028);
            o.Albedo = c;
            o.Emission = kind == 3 ? c * 1.2 : float3(0, 0, 0);
            o.Smoothness = kind == 2 ? 0.85 : kind == 5 ? 0.05 : 0.25;
            o.Metallic = kind == 2 ? 0.4 : 0;
        }

        void finish(Input IN, SurfaceOutputStandard o, inout fixed4 color)
        {
            color.rgb = PortFinish(color.rgb, IN.worldPos, IN.tint.a);
        }
        ENDCG
    }
    Fallback "Diffuse"
}
