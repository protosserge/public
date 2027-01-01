Shader "PortSimulator/Ground"
{
    Properties
    {
        _mid ("Middle distance", 2D) = "gray" {}
        _far ("Far distance", 2D) = "gray" {}
        _plate ("Terminal", 2D) = "gray" {}
        _midm ("Middle water mask", 2D) = "black" {}
        _farm ("Far water mask", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        CGPROGRAM
        #pragma surface surf Lambert finalcolor:finish addshadow fullforwardshadows nofog
        #pragma target 3.5
        #include "PortCommon.cginc"

        sampler2D _mid, _far, _plate, _midm, _farm;
        float4 _MidRect, _FarRect, _PlateRect;

        struct Input { float3 worldPos; };

        // Position in the aerial pictures for a ground point (x along the quay, y inland).
        float2 Photo(float2 p)
        {
            const float2 A = float2(5942, 2408.5), U = float2(-0.0123976, 0.9999231);
            return A + float2(U.x * p.x + U.y * p.y, U.y * p.x - U.x * p.y) * 0.8;
        }

        // Pictures are stored top row first, Unity samples from the bottom.
        float4 Picture(sampler2D s, float2 uv) { return tex2D(s, float2(uv.x, 1 - uv.y)); }

        float Mask(sampler2D s, float2 uv)
        {
            float v = Picture(s, uv).r;
        #ifndef UNITY_COLORSPACE_GAMMA
            v = LinearToGammaSpaceExact(v);
        #endif
            return v;
        }

        void surf(Input IN, inout SurfaceOutput o)
        {
            float2 p = IN.worldPos.xz, q = Photo(p);
            float2 m = (q - _MidRect.xy) / _MidRect.zw, f = (q - _FarRect.xy) / _FarRect.zw;
            float2 t = (p - _PlateRect.xy) / _PlateRect.zw;
            bool inMid = all(m > 0.004) && all(m < 0.996);
            bool inFar = all(f >= 0) && all(f <= 1);
            float midWet = Mask(_midm, m), farWet = Mask(_farm, f);
            float wet = inFar ? farWet : (q.y > 3900 ? 1 : 0);
            if (inMid) wet = midWet;
            if (p.x > 2 && p.x < 852 && p.y < 0 && p.y > -700) wet = 1;
            if (p.x > -14 && p.x < 1010 && p.y >= 0 && p.y < 470) wet = 0;
            clip(0.5 - wet);

            float3 a = PortLinear(float3(0.37, 0.36, 0.33));
            float3 cf = Picture(_far, f).rgb, cm = Picture(_mid, m).rgb, ct = Picture(_plate, t).rgb;
            float2 ef = min(f, 1 - f), em = min(m, 1 - m), et = min(t, 1 - t);
            a = lerp(a, cf, smoothstep(0, 0.03, min(ef.x, ef.y)));
            a = lerp(a, cm, smoothstep(0, 0.04, min(em.x, em.y)));
            float terminal = step(0, t.y) * smoothstep(0, 0.012, min(et.x, t.y > 0.5 ? et.y : 1));
            a = lerp(a, ct, terminal);
            float lum = dot(a, float3(0.2126, 0.7152, 0.0722));
            a = lerp(a, lum * float3(0.92, 1, 1.1), lerp(0.4, 0.2, terminal));
            o.Albedo = a;
            o.Alpha = 1;
        }

        void finish(Input IN, SurfaceOutput o, inout fixed4 color)
        {
            color.rgb = PortFinish(color.rgb, IN.worldPos, 0);
        }
        ENDCG
    }
}
