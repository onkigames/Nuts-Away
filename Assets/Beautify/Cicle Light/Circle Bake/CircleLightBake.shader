// Used by CircleLightController to bake the Circle Light into a texture (UV space).
// Works in both URP and Built-in. Do not assign to materials.
Shader "Hidden/TCP2/CircleLightBake"
{
	SubShader
	{
		Pass
		{
			Cull Off
			ZWrite Off
			ZTest Always

			CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 3.0
			#include "UnityCG.cginc"

			sampler2D _BaseMap;
			float4 _BaseMap_ST;
			float4 _BaseColor;
			float  _CircleLightFlipY;
			float4 _CircleLightBakeViewPos;
			float  _CircleLightBakeSpec;
			#define CIRCLE_VIEW_POS _CircleLightBakeViewPos.xyz

			#define CIRCLE_LIGHT_MAX 8
			#ifndef CIRCLE_VIEW_POS
				#define CIRCLE_VIEW_POS _WorldSpaceCameraPos.xyz
			#endif
			float4 _CircleLightPosition;
			float4 _CircleLightPositions[CIRCLE_LIGHT_MAX];
			float  _CircleLightCount;
			float  _CircleLightRealtimeOn;
			float  _CircleLightUseBaked;
			float  _CircleLightBakedUV;
			float  _CircleLightBakedHasSpec;
			float4 _CircleLightAxis;
			float  _CircleLightRangeMode;
			float  _CircleLightDirMode;
			float4 _CircleLightDirection;
			float  _CircleLightShape;
			float  _CircleLightRadius;
			float  _CircleLightFalloff;
			float  _CircleLightSoftness;
			float  _CircleLightBands;
			float  _CircleLightInvert;
			float  _CircleLightIsolation;
			float4 _CircleLightColor;
			float  _CircleLightIntensity;
			float  _CircleLightAlbedo;
			float  _CircleLightHeight;
			float  _CircleLightNormalInfluence;
			float  _CircleLightToonDiffuse;
			float  _CircleLightRampThreshold;
			float  _CircleLightRampSmoothing;
			float  _CircleLightSpecType;
			float4 _CircleLightSpecColor;
			float  _CircleLightSpecIntensity;
			float  _CircleLightSpecGloss;
			float  _CircleLightSpecToonSize;
			float  _CircleLightSpecToonSmoothing;
			float4 _CircleLightRimColor;
			float  _CircleLightRimIntensity;
			float  _CircleLightRimMin;
			float  _CircleLightRimMax;
			float  _CircleLightPulseSpeed;
			float  _CircleLightPulseAmount;
			float  _CircleLightPulseRadius;

			void CircleLightOne(float3 center, float3 positionWS, float3 N, float3 V, float3 axis, float pulse,
			                    inout float3 diffuse, inout float3 specRim, inout float maxMask)
			{
				// distance (sphere or disc/cylinder around the axis)
				float3 d       = positionWS - center;
				float3 dPlanar = d - axis * dot(d, axis);
				float  dist    = lerp(length(d), length(dPlanar), _CircleLightShape);
				float  radius  = max(_CircleLightRadius * lerp(1.0, pulse, _CircleLightPulseRadius), 0.0001);
				float  x       = saturate(dist / radius);   // 0 = center, 1 = edge

				float mask;
				if (_CircleLightFalloff < 0.5)        // Smooth
				{
					float soft = max(_CircleLightSoftness, 0.0001);
					mask = 1.0 - smoothstep(1.0 - soft, 1.0, x);
				}
				else if (_CircleLightFalloff < 1.5)   // Linear
				{
					mask = 1.0 - x;
				}
				else if (_CircleLightFalloff < 2.5)   // Physical
				{
					mask = saturate(1.0 - x * x);
					mask *= mask;
				}
				else                                  // Bands
				{
					float bands = max(_CircleLightBands, 1.0);
					mask = ceil((1.0 - x) * bands) / bands;
				}
				mask = lerp(mask, 1.0 - mask, _CircleLightInvert);
				mask = lerp(mask, 1.0, _CircleLightRangeMode);   // Infinite World

				// light direction
				float3 lightPos = center + axis * _CircleLightHeight;
				float3 L = lightPos - positionWS;
				L = dot(L, L) > 1e-8 ? normalize(L) : axis;
				float3 sunDir = _CircleLightDirection.xyz;
				sunDir = dot(sunDir, sunDir) > 1e-6 ? -normalize(sunDir) : axis;
				L = _CircleLightDirMode > 0.5 ? sunDir : L;
				float ndl = dot(N, L);

				// diffuse
				float diff = saturate(ndl);
				if (_CircleLightToonDiffuse > 0.5)
				{
					float h = _CircleLightRampSmoothing * 0.5;
					diff = smoothstep(_CircleLightRampThreshold - h, _CircleLightRampThreshold + h, ndl * 0.5 + 0.5);
				}
				float diffTerm = lerp(1.0, diff, _CircleLightNormalInfluence);
				diffuse += _CircleLightColor.rgb * _CircleLightIntensity * pulse * diffTerm * mask;

				// specular
				if (_CircleLightSpecType > 0.5)
				{
					float3 H   = normalize(L + V);
					float  ndh = saturate(dot(N, H));
					float  spec;
					if (_CircleLightSpecType < 1.5)   // Smooth (Blinn-Phong)
					{
						float power = exp2(_CircleLightSpecGloss * 10.0 + 1.0);
						spec = pow(ndh, power);
					}
					else                               // Toon
					{
						float t = 1.0 - _CircleLightSpecToonSize * _CircleLightSpecToonSize;
						float s = _CircleLightSpecToonSmoothing;
						spec = smoothstep(t - s, t + s, ndh);
					}
					spec *= saturate(ndl * 4.0);
					specRim += _CircleLightSpecColor.rgb * _CircleLightSpecIntensity * pulse * spec * mask;
				}

				// rim
				float rim = smoothstep(_CircleLightRimMin, _CircleLightRimMax, 1.0 - saturate(dot(N, V)));
				specRim += _CircleLightRimColor.rgb * _CircleLightRimIntensity * pulse * rim * mask;

				maxMask = max(maxMask, mask);
			}

			// diffuse = albedo-tinted light, specRim = view dependent part, keep = how much of the base shading is kept
			void CircleLightAll(float3 positionWS, float3 normalWS, float3 albedo,
			                    out float3 diffuse, out float3 specRim, out float keep)
			{
				float3 axis = _CircleLightAxis.xyz;
				axis = dot(axis, axis) > 1e-6 ? normalize(axis) : float3(0, 1, 0);
				float  pulse = 1.0 + sin(_Time.y * _CircleLightPulseSpeed * 6.2831853) * _CircleLightPulseAmount;
				float3 N = normalize(normalWS);
				float3 V = normalize(CIRCLE_VIEW_POS - positionWS);

				diffuse = 0;
				specRim = 0;
				float maxMask = 0;

				int count = (int)round(_CircleLightCount);
				if (count <= 0)
				{
					CircleLightOne(_CircleLightPosition.xyz, positionWS, N, V, axis, pulse, diffuse, specRim, maxMask);
				}
				else
				{
					[loop]
					for (int i = 0; i < CIRCLE_LIGHT_MAX; i++)
					{
						if (i >= count) break;
						CircleLightOne(_CircleLightPositions[i].xyz, positionWS, N, V, axis, pulse, diffuse, specRim, maxMask);
					}
				}

				diffuse *= lerp(float3(1, 1, 1), albedo, _CircleLightAlbedo);
				diffuse = max(diffuse, 0);
				specRim = max(specRim, 0);
				keep = lerp(1.0, saturate(maxMask), _CircleLightIsolation);
			}

			struct appdata_bake
			{
				float4 vertex : POSITION;
				float3 normal : NORMAL;
				float2 uv0    : TEXCOORD0;
				float2 uv1    : TEXCOORD1;
			};

			struct v2f_bake
			{
				float4 pos        : SV_POSITION;
				float2 uv         : TEXCOORD0;
				float3 positionWS : TEXCOORD1;
				float3 normalWS   : TEXCOORD2;
			};

			v2f_bake vert(appdata_bake v)
			{
				v2f_bake o;
				float2 b = _CircleLightBakedUV > 0.5 ? v.uv1 : v.uv0;
				float4 p = float4(b * 2.0 - 1.0, 0.5, 1.0);
				#if UNITY_UV_STARTS_AT_TOP
					p.y = -p.y;
				#endif
				if (_CircleLightFlipY > 0.5) p.y = -p.y;
				o.pos        = p;
				o.uv         = TRANSFORM_TEX(v.uv0, _BaseMap);
				o.positionWS = mul(unity_ObjectToWorld, v.vertex).xyz;
				o.normalWS   = UnityObjectToWorldNormal(v.normal);
				return o;
			}

			float4 frag(v2f_bake i) : SV_Target
			{
				float4 albedo = tex2D(_BaseMap, i.uv) * _BaseColor;
				float3 diff, specRim;
				float keep;
				CircleLightAll(i.positionWS, i.normalWS, albedo.rgb, diff, specRim, keep);
				return float4(diff + specRim * _CircleLightBakeSpec, keep);
			}
			ENDCG
		}
	}
}
