Shader "CandyCruisers/StarColors"
{
    Properties
    {
        _MainTex ("Background", 2D) = "white" {}
        [PerRendererData] _TextureFlicker ("Saturation and value", Vector) = (1,1,0,0)
        [PerRendererData] _ArtworkScale ("Artwork scale and offset", Vector) = (1,1,0,0)
        [PerRendererData] _CloudFlashMask ("Cloud highlights", 2D) = "white" {}
        [PerRendererData] _BeatFlash ("Beat pulse and resting opacity", Vector) = (0, 1, 0, 0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZWrite Off Lighting Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "TextureFlicker.cginc"
            sampler2D _MainTex;
            sampler2D _CloudFlashMask;
            float4 _BeatFlash;
            float4 _ArtworkScale;
            struct input { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct output { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; float2 world : TEXCOORD1; };
            output vert(input v)
            {
                output o; o.vertex = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.color = v.color; o.world = mul(unity_ObjectToWorld, v.vertex).xy; return o;
            }
            fixed4 frag(output i) : SV_Target
            {
                clip(2.955 - abs(i.world.x));
                clip(5.575 - abs(i.world.y));
                // Pin the texture edges so a squeeze never exposes gaps between scrolling tiles.
                float2 uv = i.uv;
                if (any(_ArtworkScale.xy != 1))
                {
                    float2 centered = 2 * uv - 1;
                    uv = .5 + .5 * centered / lerp(_ArtworkScale.xy, float2(1, 1), abs(centered));
                }
                // Keep adjacent scrolling tiles joined as the image shakes beneath the frame.
                uv -= _ArtworkScale.zw * saturate(8 * min(uv, 1 - uv));
                fixed4 tex = tex2D(_MainTex, uv);
                float pulse = _BeatFlash.x * tex2D(_CloudFlashMask, uv).r;
                fixed3 tint = lerp(i.color.rgb, 1, .22 * pulse);
                fixed alpha = i.color.a * lerp(_BeatFlash.y, 1, pulse);
                return fixed4(ApplyTextureFlicker(tex.rgb * tint), tex.a * alpha);
            }
            ENDCG
        }
    }
}
