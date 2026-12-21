Shader "UI/Menu Backdrop"
{
    Properties { [PerRendererData] _MainTex ("Scene", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;

            half4 frag(v2f_img input) : SV_Target
            {
                float2 stepUV = abs(_MainTex_TexelSize.xy) * 1.35;
                half3 scene = 0;
                [unroll] for (int y = -1; y <= 1; y++)
                {
                    [unroll] for (int x = -1; x <= 1; x++)
                    {
                        half weight = (x == 0 ? 2 : 1) * (y == 0 ? 2 : 1);
                        scene += weight * tex2D(_MainTex, input.uv + float2(x,y) * stepUV).rgb;
                    }
                }
                return half4(scene / 16, 1);
            }
            ENDCG
        }
    }
}