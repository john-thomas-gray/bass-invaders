Shader "Hidden/CandyCruisers/PaletteBloom"
{
    Properties { _MainTex ("Artwork", 2D) = "black" {} }
    SubShader
    {
        ZTest Always ZWrite Off Cull Off Blend One One ColorMask RGB
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex;
        float4 _MainTex_TexelSize;
        half _PaletteBloomStrength;

        half3 Light(float2 uv, bool threshold)
        {
            half3 color = tex2D(_MainTex, uv).rgb;
            if (!threshold) return color;
            half bright = max(max(color.r, color.g), color.b);
            return color * smoothstep(.02, .45, bright);
        }

        // Select highlights before spreading them, so faint edges glow equally in both axes.
        half3 SoftLight(float2 uv, float2 axis, bool threshold)
        {
            half3 light = Light(uv, threshold) * .227027;
            light += (Light(uv + axis * 1.384615, threshold) +
                      Light(uv - axis * 1.384615, threshold)) * .316216;
            light += (Light(uv + axis * 3.230769, threshold) +
                      Light(uv - axis * 3.230769, threshold)) * .070270;
            return light;
        }
        half4 Horizontal(v2f_img i) : SV_Target
        {
            return half4(SoftLight(i.uv, float2(_MainTex_TexelSize.x * 1.3, 0), true) * _PaletteBloomStrength, 0);
        }
        half4 Vertical(v2f_img i) : SV_Target
        {
            return half4(SoftLight(i.uv, float2(0, _MainTex_TexelSize.y * 1.3), false) * .85, 0);
        }
        ENDCG
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Horizontal
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Vertical
            ENDCG
        }
    }
}
