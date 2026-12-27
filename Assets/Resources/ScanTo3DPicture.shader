// Shows the figure in its own colours, with a little shading on curved parts.
// Transparent parts of the picture (outside the figure) are not drawn.
Shader "ScanTo3D/Picture"
{
    Properties
    {
        _MainTex ("Picture", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
        _Shade ("Shading", Range(0,1)) = 0.25
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            fixed4 _Color;
            half _Shade;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 n : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.n = v.normal;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.uv);
                clip(c.a - 0.5);

                // Light from the top left, the same for front and back. Flat parts keep their exact colour.
                float3 n = normalize(i.n);
                n.y = abs(n.y);
                float3 l = normalize(float3(-0.4, 0.8, 0.5));
                float shade = 1.0 + _Shade * (dot(n, l) - l.y);
                return fixed4(c.rgb * _Color.rgb * shade, 1);
            }
            ENDHLSL
        }
    }
}
