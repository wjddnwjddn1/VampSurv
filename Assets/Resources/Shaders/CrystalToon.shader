// Cartoon look for the Tripo characters: two-band light ramp, warm/cool shading,
// a bright rim so silhouettes read against the dark cave floor, and an ink outline
// drawn as an inflated back-face shell (works with skinned meshes).
Shader "Crystal/Toon"
{
    Properties
    {
        _MainTex ("Albedo", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _ShadeColor ("Shade tint", Color) = (0.55, 0.6, 0.85, 1)
        _RimColor ("Rim", Color) = (1, 0.95, 0.8, 1)
        _RimPower ("Rim power", Range(0.5, 8)) = 3
        _RimStrength ("Rim strength", Range(0, 2)) = 0.55
        _SpecStrength ("Specular glint", Range(0, 1)) = 0.28
        _OutlineColor ("Outline", Color) = (0.05, 0.04, 0.07, 1)
        _OutlineWidth ("Outline width (world)", Float) = 0.022
        _Saturation ("Saturation boost", Range(0.5, 2)) = 1.18
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            Name "OUTLINE"
            Cull Front
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            half4 _OutlineColor;
            float _OutlineWidth;
            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; };
            struct Varyings { float4 position : SV_POSITION; };
            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 world = mul(unity_ObjectToWorld, input.position).xyz;
                float3 normal = normalize(UnityObjectToWorldNormal(input.normal));
                world += normal * _OutlineWidth;
                output.position = UnityWorldToClipPos(world);
                return output;
            }
            half4 frag(Varyings input) : SV_Target { return _OutlineColor; }
            ENDCG
        }

        Pass
        {
            Name "FORWARD"
            Tags { "LightMode" = "ForwardBase" }
            Cull Back
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            half4 _Color, _ShadeColor, _RimColor;
            half _RimPower, _RimStrength, _SpecStrength, _Saturation;

            struct Attributes { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 world : TEXCOORD2;
                SHADOW_COORDS(3)
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                TRANSFER_SHADOW(o);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 albedo = tex2D(_MainTex, i.uv).rgb * _Color.rgb;
                half grey = dot(albedo, half3(.299, .587, .114));
                albedo = max(0, lerp(grey.xxx, albedo, _Saturation));
                float3 n = normalize(i.normal);
                float3 l = normalize(_WorldSpaceLightPos0.xyz);
                float3 viewDir = unity_OrthoParams.w > .5 ? normalize(UNITY_MATRIX_V[2].xyz) : normalize(_WorldSpaceCameraPos - i.world);
                half ndl = dot(n, l) * SHADOW_ATTENUATION(i);
                half band = smoothstep(.02, .08, ndl) * .55 + smoothstep(.55, .62, ndl) * .2;
                half3 lit = albedo * lerp(_ShadeColor.rgb, half3(1, 1, 1), band + .25);
                lit *= _LightColor0.rgb * .55 + .45;
                lit += albedo * ShadeSH9(half4(n, 1)) * .35;
                half rim = pow(saturate(1 - dot(n, viewDir)), _RimPower) * _RimStrength;
                lit += _RimColor.rgb * rim * (.4 + .6 * saturate(n.y + .5));
                float3 halfVec = normalize(l + viewDir);
                half spec = smoothstep(.90, .94, saturate(dot(n, halfVec))) * _SpecStrength * SHADOW_ATTENUATION(i);
                lit += _RimColor.rgb * spec;
                return half4(lit, 1);
            }
            ENDCG
        }

        Pass
        {
            Name "SHADOWCASTER"
            Tags { "LightMode" = "ShadowCaster" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_shadowcaster
            #include "UnityCG.cginc"
            struct Varyings { V2F_SHADOW_CASTER; };
            Varyings vert(appdata_base v)
            {
                Varyings o;
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }
            float4 frag(Varyings i) : SV_Target { SHADOW_CASTER_FRAGMENT(i) }
            ENDCG
        }
    }
}
