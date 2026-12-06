Shader "Crystal/Bloom"
{
    Properties
    {
        _MainTex ("Scene", 2D) = "white" {}
        _BloomTex ("Bloom", 2D) = "black" {}
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex;
        sampler2D _BloomTex;
        float4 _MainTex_TexelSize;
        half4 _BloomSettings;
        float4 _VfxScreenParams; // x: lowHp (0..1), y: impactFrame (0..1), z: cos(angle), w: sin(angle)
        float4 _ShockwaveWarp;   // xy: screenUV center, z: current radius (0..0.6), w: warp strength

        half3 sampleBox(float2 uv)
        {
            float2 d = abs(_MainTex_TexelSize.xy) * .5;
            return (tex2D(_MainTex, uv + d).rgb + tex2D(_MainTex, uv - d).rgb +
                tex2D(_MainTex, uv + float2(d.x, -d.y)).rgb +
                tex2D(_MainTex, uv + float2(-d.x, d.y)).rgb) * .25;
        }

        half3 samplePeripheralBlur(float2 uv, float radiusTexels)
        {
            float2 d = abs(_MainTex_TexelSize.xy) * radiusTexels;
            half3 sum = tex2D(_MainTex, uv).rgb * .28;
            sum += tex2D(_MainTex, uv + float2(d.x, 0)).rgb * .18;
            sum += tex2D(_MainTex, uv - float2(d.x, 0)).rgb * .18;
            sum += tex2D(_MainTex, uv + float2(0, d.y)).rgb * .18;
            sum += tex2D(_MainTex, uv - float2(0, d.y)).rgb * .18;
            return sum;
        }

        half4 prefilter(v2f_img i) : SV_Target
        {
            half3 c = sampleBox(i.uv);
            half brightness = max(c.r, max(c.g, c.b));
            half knee = _BloomSettings.y;
            half soft = clamp(brightness - _BloomSettings.x + knee, 0, 2 * knee);
            soft = soft * soft / max(4 * knee, .001);
            half weight = max(brightness - _BloomSettings.x, soft) / max(brightness, .001);
            return half4(c * weight, 1);
        }
        half4 downsample(v2f_img i) : SV_Target
        {
            return half4(sampleBox(i.uv), 1);
        }
        half4 upsample(v2f_img i) : SV_Target
        {
            return half4(tex2D(_BloomTex, i.uv).rgb + sampleBox(i.uv) * .62, 1);
        }
        half4 combine(v2f_img i) : SV_Target
        {
            float2 uv = i.uv;
            if (_ShockwaveWarp.w > .0005)
            {
                // Radial air-pressure shockwave refraction (Unity 6 post-process UV displacement)
                float aspect = _MainTex_TexelSize.y / max(_MainTex_TexelSize.x, .00001);
                float2 delta = uv - _ShockwaveWarp.xy;
                float2 aspectDelta = float2(delta.x * aspect, delta.y);
                float dist = length(aspectDelta);
                float ring = exp(-pow((dist - _ShockwaveWarp.z) * 18.0, 2.0));
                float2 dir = dist > .0001 ? delta / dist : float2(0, 0);
                uv = saturate(uv - dir * (ring * _ShockwaveWarp.w));
            }

            half4 color = tex2D(_MainTex, uv);
            half lowHp = saturate(_VfxScreenParams.x);
            if (lowHp > .001)
            {
                // #09 Low-HP Screen: keep center around player crisp, blur & warm-red grade periphery
                float2 centered = (uv - .5) * float2(1.32, 1.0);
                half edge = smoothstep(.26, .84, length(centered));
                half3 blurred = samplePeripheralBlur(uv, edge * lowHp * 5.2);
                color.rgb = lerp(color.rgb, blurred, edge * lowHp * .82);
                half3 crimson = half3(color.r * 1.18 + .09, color.g * .72, color.b * .74);
                color.rgb = lerp(color.rgb, crimson, saturate(edge * .85 + .15) * lowHp * .62);
            }

            color.rgb += tex2D(_BloomTex, uv).rgb * _BloomSettings.z;

            half impact = saturate(_VfxScreenParams.y);
            if (impact > .001)
            {
                // #05 Impact Frame (Option C: Light & Shadow diagonal split preserving natural scene hues)
                float2 dir = float2(_VfxScreenParams.z, _VfxScreenParams.w);
                float diag = dot(i.uv - .5, dir);
                half litSide = smoothstep(-.035, .035, diag);
                half lum = dot(color.rgb, half3(.299, .587, .114));
                half3 warmLit = color.rgb * half3(1.38, 1.31, 1.16) + half3(.09, .08, .05);
                half3 coolShadow = lerp(half3(lum, lum, lum), color.rgb, .55) * half3(.64, .67, .78);
                half3 splitColor = lerp(coolShadow, warmLit, litSide);
                half seam = exp(-abs(diag) * 85.0) * .28;
                color.rgb = lerp(color.rgb, splitColor + half3(seam, seam * .95, seam * .82), impact * .72);
            }
            return color;
        }
        ENDCG

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment prefilter
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment downsample
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment upsample
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment combine
            ENDCG
        }
    }
}
