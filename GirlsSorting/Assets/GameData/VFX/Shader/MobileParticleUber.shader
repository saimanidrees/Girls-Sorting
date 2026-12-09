// Original lightweight mobile particle shader. No CFXR code or dependencies.
Shader "Custom/VFX/Mobile Particle Uber (URP)"
{
    Properties
    {
        [HideInInspector] _BlendMode ("Blend Mode", Float) = 0
        [HideInInspector] _DstBlend ("Destination RGB Blend", Float) = 10
        [HideInInspector] _SrcAlphaBlend ("Source Alpha Blend", Float) = 1
        [HideInInspector] _DstAlphaBlend ("Destination Alpha Blend", Float) = 10
        [Header(Texture and Color)]
        _MainTex ("Particle Texture", 2D) = "white" {}
        [HDR] _Tint ("HDR Tint", Color) = (1,1,1,1)
        [Enum(RGBA,0,Red Mask,1)] _TextureMode ("Texture Channels", Float) = 0
        _Opacity ("Opacity", Range(0,1)) = 1
        _AlphaPower ("Alpha Falloff", Range(0.25,4)) = 1
        _UVScroll ("UV Scroll XY", Vector) = (0,0,0,0)
        [Header(Glow)]
        _GlowIntensity ("HDR Glow Boost", Range(0,8)) = 0
        [HDR] _GlowTint ("Glow Color", Color) = (1,1,1,1)
        [Toggle(_MPU_HALO)] _UseHalo ("Procedural Halo (Full UV Quad)", Float) = 0
        _HaloOpacity ("Halo Opacity", Range(0,1)) = 0.4
        _HaloRadius ("Halo Radius", Range(0.01,0.5)) = 0.5
        _HaloFalloff ("Halo Falloff", Range(0.25,8)) = 2
        [Header(Optional Effects)]
        [Toggle(_MPU_DISSOLVE)] _UseDissolve ("Dissolve", Float) = 0
        _DissolveTex ("Dissolve Noise (R)", 2D) = "gray" {}
        _Dissolve ("Dissolve Amount", Range(0,1)) = 0
        _DissolveSoftness ("Dissolve Softness", Range(0.001,0.5)) = 0.1
        [Toggle(_MPU_DISTORT)] _UseDistort ("Texture UV Distortion", Float) = 0
        _DistortTex ("Distortion Noise (RG)", 2D) = "gray" {}
        _DistortStrength ("UV Distortion Strength", Range(0,0.25)) = 0.03
        _DistortScroll ("Distortion Scroll XY", Vector) = (0.1,0.1,0,0)
        [Toggle(_MPU_FLIPBOOK)] _UseFlipbook ("Flipbook Frame Blending", Float) = 0
        [Toggle(_MPU_SOFT)] _UseSoft ("Soft Particles (Depth Texture)", Float) = 0
        _SoftDistance ("Intersection Fade Distance", Range(0.01,5)) = 0.5
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "ParticleUnlit"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend One [_DstBlend], [_SrcAlphaBlend] [_DstAlphaBlend]
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local _MPU_HALO
            #pragma shader_feature_local _MPU_DISSOLVE
            #pragma shader_feature_local _MPU_DISTORT
            #pragma shader_feature_local _MPU_FLIPBOOK
            #pragma shader_feature_local _MPU_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #if defined(_MPU_SOFT)
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #endif
            #define OBJECT_TO_CLIP(p) TransformObjectToHClip((p).xyz)
            #define OBJECT_EYE_DEPTH(p) (-TransformWorldToView(TransformObjectToWorld((p).xyz)).z)
            #define SAMPLE_TEX(t,uv) SAMPLE_TEXTURE2D(t,sampler##t,uv)
            #define SAMPLE_SCENE_DEPTH(uv) SampleSceneDepth(uv)
            #define LINEAR_EYE_DEPTH(d) LinearEyeDepth(d,_ZBufferParams)
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_DissolveTex); SAMPLER(sampler_DissolveTex);
            TEXTURE2D(_DistortTex); SAMPLER(sampler_DistortTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST, _DissolveTex_ST, _DistortTex_ST;
                float4 _UVScroll, _DistortScroll;
                half4 _Tint, _GlowTint;
                half _TextureMode, _Opacity, _AlphaPower, _GlowIntensity;
                half _HaloOpacity, _HaloRadius, _HaloFalloff;
                half _Dissolve, _DissolveSoftness, _DistortStrength, _SoftDistance;
                half _BlendMode, _DstBlend, _SrcAlphaBlend, _DstAlphaBlend;
                half _UseHalo, _UseDissolve, _UseDistort, _UseFlipbook, _UseSoft;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                #if defined(_MPU_FLIPBOOK)
                    float4 uv : TEXCOORD0;
                    float animBlend : TEXCOORD1;
                #else
                    float2 uv : TEXCOORD0;
                #endif
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                #if defined(_MPU_FLIPBOOK)
                    float2 uvNext : TEXCOORD1;
                    half animBlend : TEXCOORD2;
                #endif
                #if defined(_MPU_HALO) || defined(_MPU_DISTORT) || defined(_MPU_DISSOLVE)
                    float2 rawUV : TEXCOORD3;
                #endif
                #if defined(_MPU_SOFT)
                    float4 screenPos : TEXCOORD4;
                    float eyeDepth : TEXCOORD5;
                #endif
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = OBJECT_TO_CLIP(v.positionOS);
                o.color = v.color * _Tint;
                float2 scroll = _UVScroll.xy * _Time.y;
                o.uv = v.uv.xy * _MainTex_ST.xy + _MainTex_ST.zw + scroll;
                #if defined(_MPU_FLIPBOOK)
                    o.uvNext = v.uv.zw * _MainTex_ST.xy + _MainTex_ST.zw + scroll;
                    o.animBlend = saturate(v.animBlend);
                #endif
                #if defined(_MPU_HALO) || defined(_MPU_DISTORT) || defined(_MPU_DISSOLVE)
                    o.rawUV = v.uv.xy;
                #endif
                #if defined(_MPU_SOFT)
                    o.screenPos = ComputeScreenPos(o.positionCS);
                    o.eyeDepth = OBJECT_EYE_DEPTH(v.positionOS);
                #endif
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.uv;
                #if defined(_MPU_DISTORT)
                    float2 noiseUV = i.rawUV * _DistortTex_ST.xy + _DistortTex_ST.zw + _DistortScroll.xy * _Time.y;
                    half2 offset = (SAMPLE_TEX(_DistortTex, noiseUV).rg * 2.0h - 1.0h) * _DistortStrength;
                    uv += offset;
                #endif
                half4 tex = SAMPLE_TEX(_MainTex, uv);
                #if defined(_MPU_FLIPBOOK)
                    float2 nextUV = i.uvNext;
                    #if defined(_MPU_DISTORT)
                        nextUV += offset;
                    #endif
                    tex = lerp(tex, SAMPLE_TEX(_MainTex, nextUV), i.animBlend);
                #endif
                half mask = saturate(lerp(tex.a, tex.r, _TextureMode));
                half3 rgb = lerp(tex.rgb, half3(1,1,1), _TextureMode) * i.color.rgb;
                half coverage = pow(mask, _AlphaPower);
                half fade = saturate(i.color.a * _Opacity);
                #if defined(_MPU_DISSOLVE)
                    half n = SAMPLE_TEX(_DissolveTex, i.rawUV * _DissolveTex_ST.xy + _DissolveTex_ST.zw).r;
                    half threshold = lerp(-_DissolveSoftness, 1.0h, saturate(_Dissolve));
                    fade *= smoothstep(threshold, threshold + _DissolveSoftness, n);
                #endif
                #if defined(_MPU_SOFT)
                    float2 screenUV = i.screenPos.xy / i.screenPos.w;
                    float raw = SAMPLE_SCENE_DEPTH(screenUV);
                    float sceneEye;
                    if (unity_OrthoParams.w > 0.5)
                    {
                        #if defined(UNITY_REVERSED_Z)
                            raw = 1.0 - raw;
                        #endif
                        sceneEye = lerp(_ProjectionParams.y, _ProjectionParams.z, raw);
                    }
                    else { sceneEye = LINEAR_EYE_DEPTH(raw); }
                    fade *= saturate((sceneEye - i.eyeDepth) / max(_SoftDistance, 0.001));
                #endif
                // Premultiplied internally for correct core/halo composition and fading.
                // The material's blend state chooses conventional alpha or additive RGB.
                half3 core = rgb * (1.0h + _GlowTint.rgb * _GlowIntensity * mask);
                half alpha = coverage;
                half3 premul = core * coverage;
                #if defined(_MPU_HALO)
                    float2 p = (i.rawUV - 0.5) / max(_HaloRadius, 0.01);
                    half radial = saturate(1.0 - length(p));
                    half halo = pow(radial, _HaloFalloff) * _HaloOpacity;
                    half behind = halo * (1.0h - coverage);
                    premul += _GlowTint.rgb * i.color.rgb * (1.0h + _GlowIntensity) * behind;
                    alpha += behind;
                #endif
                return half4(premul * fade, alpha * fade);
            }
            ENDHLSL
        }
    }
    Fallback Off
    CustomEditor "MobileParticleUberGUI"
}
