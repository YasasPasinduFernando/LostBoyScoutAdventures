Shader "UI/GlassRainOverlay"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Tint ("Tint", Color) = (0.88, 0.92, 0.97, 1)
        _Alpha ("Alpha", Range(0, 1)) = 0.22
        _Contrast ("Contrast", Range(0.5, 3)) = 1.55
        _Threshold ("Threshold", Range(0, 1)) = 0.48
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex : POSITION;
                float2 texcoord : TEXCOORD0;
                float4 color : COLOR;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 texcoord : TEXCOORD0;
                fixed4 color : COLOR;
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Tint;
            float _Alpha;
            float _Contrast;
            float _Threshold;

            v2f vert(appdata_t v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 tex = tex2D(_MainTex, i.texcoord);
                float luminance = dot(tex.rgb, float3(0.299, 0.587, 0.114));
                float dropletMask = saturate((luminance - _Threshold) * _Contrast);

                fixed4 col = _Tint;
                col.rgb *= lerp(0.85, 1.0, dropletMask);
                col.a = dropletMask * _Alpha * tex.a;
                return col * i.color;
            }
            ENDCG
        }
    }
}
