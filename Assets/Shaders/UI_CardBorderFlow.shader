Shader "ProjectS/UI/Card Border Flow"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _EffectColor ("Effect Color", Color) = (1, 0.78, 0.22, 0.9)
        _LineWidth ("Line Width", Range(0.001, 0.5)) = 0.055
        _Softness ("Softness", Range(0.001, 0.25)) = 0.035
        _Speed ("Speed", Float) = 1.2
        _ManualTime ("Manual Time", Float) = 0
        _WaveScale ("Wave Scale", Float) = 18
        _WaveStrength ("Wave Strength", Range(0, 1)) = 0.45
        _PulseStrength ("Pulse Strength", Range(0, 2)) = 0.7

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha One
        ColorMask [_ColorMask]

        Pass
        {
            Name "Default"

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct appdata_t
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;
            fixed4 _EffectColor;
            float _LineWidth;
            float _Softness;
            float _Speed;
            float _ManualTime;
            float _WaveScale;
            float _WaveStrength;
            float _PulseStrength;

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.worldPosition = v.vertex;
                OUT.vertex = UnityObjectToClipPos(OUT.worldPosition);
                OUT.texcoord = v.texcoord;
                OUT.color = v.color;
                return OUT;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                fixed4 tex = tex2D(_MainTex, IN.texcoord) + _TextureSampleAdd;
                float2 uv = IN.texcoord;

                float edgeDistance = min(min(uv.x, 1.0 - uv.x), min(uv.y, 1.0 - uv.y));
                float wave = sin((uv.x * 1.7 + uv.y * 1.13 + _ManualTime * _Speed) * _WaveScale) * 0.5 + 0.5;
                float width = max(0.001, _LineWidth * lerp(1.0 - _WaveStrength, 1.0 + _WaveStrength, wave));
                float borderMask = 1.0 - smoothstep(width, width + _Softness, edgeDistance);

                float runner = sin((uv.x - uv.y + _ManualTime * _Speed * 0.7) * (_WaveScale * 0.55)) * 0.5 + 0.5;
                float intensity = 1.0 + runner * _PulseStrength;

                fixed4 color = _EffectColor * IN.color;
                color.rgb *= intensity;
                color.a *= tex.a * borderMask;

                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - 0.001);
                #endif

                return color;
            }
            ENDCG
        }
    }
}
