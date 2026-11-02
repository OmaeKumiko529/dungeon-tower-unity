Shader "UI/StatBarMana"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)

        //填充与断口
        _Fill ("Fill", Range(0,1)) = 1
        _Slope ("Slope", Float) = 0.45
        _TearSeed ("Seed", Float) = 0
        _TearPhase ("Phase", Float) = 0
        _TearAmp ("Amp", Range(0,0.2)) = 0
        _TearFreq ("Freq", Float) = 26

        //断口弧光
        _HotEdge ("Arcane Edge", Range(0,1)) = 0
        _HotColor ("Arcane Color", Color) = (0.45,0.95,1,1)
        _Heat ("Evaporate", Range(0,3)) = 0
        _HeatColor ("Evaporate Color", Color) = (0.55,0.3,1,1)

        //回蓝光缝
        _Kintsugi ("Seam", Range(0,1)) = 0
        _SeamX ("Seam X", Range(0,1)) = 0
        _SeamWidth ("Seam Width", Range(0,0.08)) = 0.012
        _GoldColor ("Seam Color", Color) = (0.55,0.95,1,1)
        _Scar0X ("Scar 0 X", Float) = -1
        _Scar0A ("Scar 0 Age", Range(0,1)) = 0
        _Scar1X ("Scar 1 X", Float) = -1
        _Scar1A ("Scar 1 Age", Range(0,1)) = 0
        _Scar2X ("Scar 2 X", Float) = -1
        _Scar2A ("Scar 2 Age", Range(0,1)) = 0

        //形变与纸纹
        _WarpAmp ("Warp Amplitude", Float) = 0
        _WarpPhase ("Warp Phase", Float) = 0
        _Flash ("Flash", Range(0,1)) = 0
        _Fiber ("Fiber", Range(0,1)) = 0.15

        //UI标准模板参数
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
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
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
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "StatBarMana"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct appdata_t
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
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
            fixed4 _Color;
            fixed4 _HotColor;
            fixed4 _HeatColor;
            fixed4 _GoldColor;
            float4 _ClipRect;

            float _Fill;
            float _Slope;
            float _TearSeed;
            float _TearPhase;
            float _TearAmp;
            float _TearFreq;
            float _HotEdge;
            float _Heat;
            float _Kintsugi;
            float _SeamX;
            float _SeamWidth;
            float _Scar0X;
            float _Scar0A;
            float _Scar1X;
            float _Scar1A;
            float _Scar2X;
            float _Scar2A;
            float _WarpAmp;
            float _WarpPhase;
            float _Flash;
            float _Fiber;

            //伪随机
            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            //沿纸带方向投影，得到裁切坐标
            float stripT(float2 uv)
            {
                float span = 1.0 + abs(_Slope);
                return (uv.x + _Slope * uv.y) / span;
            }

            //伤疤细线
            float scarLine(float t, float sx, float sa)
            {
                float mark = saturate(1.0 - abs(t - sx) / 0.0045);
                return mark * saturate(sa);
            }

            v2f vert(appdata_t v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                o.worldPosition = v.vertex;

                //纸带形变：受击弯曲与待机呼吸
                float warp = sin(v.vertex.x * 0.035 + _WarpPhase) * _WarpAmp;
                v.vertex.y += warp;

                o.vertex = UnityObjectToClipPos(v.vertex);
                o.texcoord = v.texcoord;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                //纸面底色
                fixed4 tex = tex2D(_MainTex, i.texcoord);
                fixed4 color = tex * i.color;

                //纸带形状：贴图透明度，特效不得超出
                float shape = saturate(tex.a * 4.0);

                //纸纤维：细微明暗
                float grain = hash21(floor(i.texcoord * float2(90.0, 320.0)));
                color.rgb *= 1.0 - _Fiber * 0.18 * grain;

                float t = stripT(i.texcoord);

                //断口：条纹状蒸发，不是硬撕
                float noise = hash21(float2(i.texcoord.y * _TearFreq, _TearSeed + _TearPhase));
                float edge = _Fill + (noise - 0.5) * _TearAmp;
                float stripe = hash21(float2(floor(i.texcoord.x * 150.0), _TearSeed * 7.0));
                float heat = saturate(_Heat * 0.75);
                float far = edge + (stripe - 0.5) * (0.02 + heat * 0.05);
                float aa = max(fwidth(t), 0.0001) * 1.5;

                //裁切：条纹边界右侧蒸发成透明
                float cut = smoothstep(far - aa, far + aa, t);
                float inside = 1.0 - cut;

                //蒸发区：断口左侧泛紫
                float evap = saturate(1.0 - (far - t) / 0.16) * heat;
                color.rgb = lerp(color.rgb, _HeatColor.rgb, evap * 0.55);

                //断口弧光：冷青，随时间抖动
                float flicker = 0.6 + 0.4 * sin(_Time.y * 36.0 + i.texcoord.y * 24.0);
                float rim = saturate(1.0 - abs(t - far) / 0.005) * _HotEdge * flicker;
                color.rgb = lerp(color.rgb, _HotColor.rgb, rim);
                color.a = max(color.a, rim * 0.85 * shape);

                //魔力微光：沿纸带缓慢流动
                float flow = 0.5 + 0.5 * sin(t * 30.0 - _Time.y * 3.0);
                color.rgb += _HotColor.rgb * flow * 0.05 * inside;

                //星尘：零星闪点
                float star = hash21(floor(i.texcoord * float2(70.0, 200.0)) + floor(_Time.y * 3.0) * 0.37);
                float twinkle = smoothstep(0.985, 1.0, star) * (0.6 + 0.4 * sin(_Time.y * 5.0 + i.texcoord.x * 50.0));
                color.rgb += _GoldColor.rgb * twinkle * 0.6 * inside;

                //回蓝光缝：冷光推进
                float seam = saturate(1.0 - abs(t - _SeamX) / max(_SeamWidth, 0.0005));
                float glow = saturate(1.0 - abs(t - _SeamX) / max(_SeamWidth * 4.0, 0.001)) * 0.4;
                color.rgb = lerp(color.rgb, _GoldColor.rgb, (seam + glow) * _Kintsugi);
                color.a = max(color.a, seam * _Kintsugi * shape);

                //旧伤疤：留下的符文光痕
                float scar = scarLine(t, _Scar0X, _Scar0A)
                           + scarLine(t, _Scar1X, _Scar1A)
                           + scarLine(t, _Scar2X, _Scar2A);
                color.rgb = lerp(color.rgb, _GoldColor.rgb * 0.85, saturate(scar) * 0.9);

                //整条白闪：上限变化时用
                color.rgb = lerp(color.rgb, fixed3(1, 1, 1), _Flash * 0.7);

                //应用断口裁切
                color.a *= inside;

                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(i.worldPosition.xy, _ClipRect);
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
