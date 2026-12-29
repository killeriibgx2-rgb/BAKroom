Shader "BAKroom/Puddle"
{
    Properties
    {
        _Color ("Water", Color) = (0.06, 0.09, 0.12, 0.85)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            fixed4 _Color;

            v2f vert (float4 v : POSITION, float2 uv : TEXCOORD0)
            {
                v2f o;
                o.pos = UnityObjectToClipPos (v);
                o.uv = uv;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float2 w = i.uv * 9.0;
                float n = sin (w.x * 3.0 + _Time.y * 2.0) * cos (w.y * 2.5 - _Time.y * 1.6);
                float fres = pow (1.0 - saturate (n * 0.5 + 0.5), 2.0);
                fixed4 c = _Color;
                c.rgb += fres * 0.25;
                c.a *= 0.8f + fres * 0.2f;
                return c;
            }
            ENDCG
        }
    }
}
