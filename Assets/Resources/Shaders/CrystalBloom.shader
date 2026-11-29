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

        half3 sampleBox(float2 uv)
        {
            float2 d = abs(_MainTex_TexelSize.xy) * .5;
            return (tex2D(_MainTex, uv + d).rgb + tex2D(_MainTex, uv - d).rgb +
                tex2D(_MainTex, uv + float2(d.x, -d.y)).rgb +
                tex2D(_MainTex, uv + float2(-d.x, d.y)).rgb) * .25;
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
            half4 color = tex2D(_MainTex, i.uv);
            color.rgb += tex2D(_BloomTex, i.uv).rgb * _BloomSettings.z;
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
