Shader "Randomizer/Box-Shader"
{
	Properties
	{
		_OuterColor ("OuterColor", Color) = (0.5, 0.5, 0.5, 1)
		_InnerColor ("InnerColor", Color) = (0.5, 0.5, 0.5, 0.5)

		_SrcBlend ("SrcBlend", Int) = 5.0 // SrcAlpha
		_DstBlend ("DstBlend", Int) = 10.0 // OneMinusSrcAlpha
		_ZWrite ("ZWrite", Int) = 1.0 // On
		_ZTest ("ZTest", Int) = 4.0 // LEqual
		_Cull ("Cull", Int) = 0.0 // Off
		_ZBias ("ZBias", Float) = 0.0
		_ColorMask ("Color Mask", Float) = 15
	}

	SubShader
	{
		Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
		Pass
		{
			Blend [_SrcBlend] [_DstBlend]
			ZWrite [_ZWrite]
			ZTest [_ZTest]
			Cull [_Cull]
			Offset [_ZBias], [_ZBias]
			ColorMask [_ColorMask]

			CGPROGRAM
			#pragma only_renderers d3d11
			#pragma vertex vert
			#pragma fragment frag
			#include "UnityCG.cginc"

			struct appdata_t {
				float4 vertex : POSITION;
				float4 edgeValues : TANGENT;
			};

			struct v2f {
				float4 vertex : SV_POSITION;
				float4 edgeValues : TANGENT;
			};

			v2f vert(appdata_t v)
			{
				v2f o;
				o.vertex = mul(UNITY_MATRIX_MVP, v.vertex);
				o.edgeValues = v.edgeValues;
				return o;
			}

			fixed4 _OuterColor;
			fixed4 _InnerColor;

			float4 clampFactor(float4 v)
			{
				return isnan(v) ? 0 : clamp(v, 0, 1);
			}

			fixed4 frag(v2f i) : SV_Target
			{
				float4 dx = ddx(i.edgeValues);
				float4 dy = ddy(i.edgeValues);
				float4 dd = sqrt(dx * dx + dy * dy);

				float4 edge = clampFactor(i.edgeValues / dd);
				float opacity = min(min(edge.x, edge.y), edge.z);
				float outerEdge = edge.w;

				fixed4 color = lerp(_InnerColor, _OuterColor, outerEdge);
				color.a *= opacity;
				return color;
			}
			ENDCG
		}
	}
}
