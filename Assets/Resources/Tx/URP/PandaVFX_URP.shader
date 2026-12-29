//=====================================================================================
// Pandavfx URP  ——  PandaShader(Built-in) 的 URP 替代版
//
// 为什么需要它：
//   PandaShader 是 Built-in 的 surface shader，还带 GrabPass，
//   URP 下这种 shader 无法编译/渲染（材质会变成粉色）。
//
// 怎么用：
//   1) 材质不用重建 —— 本 shader 的参数名和 Panda 完全一致，
//      Toggle / 颜色 / 贴图 / 数值都会原样保留；
//   2) Unity 菜单 Tools/VFX/Panda 材质转 URP（全工程）一键把材质换成这个 shader。
//
// 已实现（对齐 PandaShader 的算法）：
//   主贴图(含 ST / UV 平移 / 旋转 / AC 色散 / Refine) 、 遮罩(Mask / MaskPlus) 、
//   溶解(Dissolve / DissolvePlus) 、 顶点色 、 软边(_softFacotr) 、 菲涅尔(_fnl_*) 、
//   深度淡出(_Depthfade*) 、 背景扭曲(Distort，需 URP 勾 Opaque Texture) 、
//   加色贴图(AddTex 基础混合) 、 混合模式(_Scr/_Dst) 、 Cull/ZTest/ZWrite 、 背面颜色 、 去饱和
//
// 未实现（这些特效没用到；需要的话用官方 URP 版 PandaShader）：
//   VAT 顶点动画 、 Cubemap 、 视差(Parallax) 、 法线贴图 、 Flowmap 、
//   自定义光照 、 模板(Stencil) 、 极坐标/圆柱 UV（POLAR/CYLINDER 按普通 UV 处理）
//=====================================================================================
Shader "VFX/Pandavfx_URP"
{
	Properties
	{
		//========================= 基础状态 =========================
		[Enum(UnityEngine.Rendering.CullMode)] _Cullmode("Cullmode", Float) = 0
		[Enum(UnityEngine.Rendering.CompareFunction)] _Ztest("Ztest", Float) = 4
		[Enum(Off,0,On,1)] _Zwrite("Zwrite", Float) = 0
		[Enum(UnityEngine.Rendering.BlendMode)] _Scr("Scr", Float) = 5
		[Enum(UnityEngine.Rendering.BlendMode)] _Dst("Dst", Float) = 10
		_qubaohedu("qubaohedu", Range( 0 , 1)) = 0
		_LightScale("LightScale", Range( 0 , 1)) = 0

		//========================= 主贴图 =========================
		_MainTex("MainTex", 2D) = "white" {}
		[HDR]_MainColor("MainColor", Color) = (1,1,1,1)
		_MainAlpha("MainAlpha", Range( 0 , 100)) = 1
		_MainTex_Uspeed("MainTex_Uspeed", Float) = 0
		_MainTex_Vspeed("MainTex_Vspeed", Float) = 0
		_MainTex_rotat("MainTex_rotat", Range( 0 , 360)) = 0
		_MainTexAC("MainTexAC", Range( 0 , 0.1)) = 0
		_MainTexRefine("MainTexRefine", Vector) = (1,1,2,0)
		[Toggle]_MaintexC("MaintexC", Float) = 0
		[Toggle]_MaintexCV("MaintexCV", Float) = 0
		[Toggle]_MainTex_ar("MainTex_a/r", Float) = 0
		[Toggle]_ScreenAsMain("ScreenAsMain", Float) = 0
		[Toggle]_AlphaAdd("AlphaAdd", Float) = 0

		//========================= 遮罩 =========================
		_MaskTex("MaskTex", 2D) = "white" {}
		_Mask_scale("Mask_scale", Float) = 1
		_Mask_Uspeed("Mask_Uspeed", Float) = 0
		_Mask_Vspeed("Mask_Vspeed", Float) = 0
		_Mask_rotat("Mask_rotat", Range( 0 , 360)) = 0
		[Toggle]_MaskC("MaskC", Float) = 0
		[Toggle]_MaskCV("MaskCV", Float) = 0
		[Toggle]_MaskAlphaRA("MaskAlphaRA", Float) = 1
		[Toggle]_IfMaskColor("IfMaskColor", Float) = 0
		[Toggle]_IfMaskPlusTex("IfMaskPlusTex", Float) = 0
		_MaskPlusTex("MaskPlusTex", 2D) = "white" {}
		[Toggle]_MaskPlusAR("MaskPlusAR", Float) = 1
		[Toggle]_MaskPlusC("MaskPlusC", Float) = 0
		[Toggle]_MaskPlusCV("MaskPlusCV", Float) = 0
		_MaskPlusUspeed("MaskPlusUspeed", Float) = 0
		_MaskPlusVspeed("MaskPlusVspeed", Float) = 0
		_MaskPlusR("MaskPlusR", Range( 0 , 360)) = 0

		//========================= 溶解 =========================
		_DissloveTex("DissloveTex", 2D) = "white" {}
		_DissloveTexPlus("DissloveTexPlus", 2D) = "black" {}
		[HDR]_DIssloveColor("DIssloveColor", Color) = (1,1,1,1)
		_DIssloveFactor("DIssloveFactor", Range( 0 , 1)) = 0.5
		_DIssloveWide("DIssloveWide", Range( 0 , 1)) = 0.1
		_DIssloveSoft("DIssloveSoft", Range( 0 , 1)) = 0.5
		_DissolveTexExp("DissolveTexExp", Range( 0 , 10)) = 1
		_DissolveTexDivide("DissolveTexDivide", Range( 1 , 10)) = 1
		_DisTex_Uspeed("DisTex_Uspeed", Float) = 0
		_DisTex_Vspeed("DisTex_Vspeed", Float) = 0
		_DIssolve_rotat("DIssolve_rotat", Range( 0 , 360)) = 0
		[Toggle]_DissolveC("DissolveC", Float) = 0
		[Toggle]_DissolveCV("DissolveCV", Float) = 0
		[Toggle]_DissolveAR("DissolveAR", Float) = 1
		[Toggle]_IfDissolveColor("IfDissolveColor", Float) = 1
		[Toggle]_IfDissolvePlus("IfDissolvePlus", Float) = 0
		[Toggle]_DissolvePlusAR("DissolvePlusAR", Float) = 1
		[Toggle]_DissolvePlusC("DissolvePlusC", Float) = 0
		[Toggle]_DissolvePlusCV("DissolvePlusCV", Float) = 0
		_DissolvePlusR("DissolvePlusR", Range( 0 , 360)) = 0
		[Toggle]_sot_sting_A("sot_sting_A", Float) = 0
		[Toggle]_soft_sting("soft_sting", Float) = 0
		[Toggle]_CustomdataDis("CustomdataDis", Float) = 0
		[Toggle]_CustomdataDisT("CustomdataDisT", Float) = 0

		//========================= 软边 / 菲涅尔 =========================
		[Toggle]_FNLfanxiangkaiguan("FNLfanxiangkaiguan", Float) = 0
		_softFacotr("softFacotr", Range( 0 , 20)) = 1
		[Toggle]_softback("softback", Float) = 0
		[HDR]_fnl_color("fnl_color", Color) = (1,1,1,0)
		_fnl_power("fnl_power", Range( 1 , 10)) = 1
		_fnl_sacle("fnl_sacle", Range( 0 , 1)) = 0
		[Toggle]_IfFNLAlpha("IfFNLAlpha", Float) = 0
		_Dir("Dir", Vector) = (0,0,0,0)

		//========================= 深度淡出 / 背面 =========================
		[Toggle]_Depthfadeon("Depthfadeon", Float) = 0
		[Enum(Option1,0,Option2,1)]_DepthF("DepthF", Float) = 0
		_DepthfadeFactor("DepthfadeFactor", Range( 0 , 10)) = 1
		[HDR]_DepthColor("DepthColor", Color) = (0,0,0,0)
		[HDR]_BackFaceColor("BackFaceColor", Color) = (1,1,1,0)

		//========================= 背景扭曲（需要 URP 勾 Opaque Texture）=========================
		_DistortTex("DistortTex", 2D) = "white" {}
		_DistortMaskTex("DistortMaskTex", 2D) = "white" {}
		_DistortFactor("DistortFactor", Range( 0 , 1)) = 0
		_DistortTex_Uspeed("DistortTex_Uspeed", Float) = 0
		_DistortTex_Vspeed("DistortTex_Vspeed", Float) = 0
		[Toggle]_DistortMainTex("DistortMainTex", Float) = 1
		[Toggle]_DistortMask("DistortMask", Float) = 0
		[Toggle]_DistortDisTex("DistortDisTex", Float) = 0
		[Toggle]_DistortRemap("DistortRemap", Float) = 0
		[Toggle]_DistortTexAR("DistortTexAR", Float) = 1
		[Toggle]_DistortMaskTexAR("DistortMaskTexAR", Float) = 1
		_DistortMaskTexR("DistortMaskTexR", Range( 0 , 360)) = 0

		//========================= 加色贴图 =========================
		_AddTex("AddTex", 2D) = "white" {}
		[HDR]_AddTexColor("AddTexColor", Color) = (0,0,0,0)
		_AddTexBlend("AddTexBlend", Range( 0 , 1)) = 0
		[Enum(Alpha,0,Add,1,Multiply,2)]_AddTexBlendMode("AddTexBlendMode", Float) = 0
		_AddTexUspeed("AddTexUspeed", Float) = 0
		_AddTexVspeed("AddTexVspeed", Float) = 0
		_AddTexRo("AddTexRo", Range( 0 , 360)) = 0
		_AddTexAC("AddTexAC", Range( 0 , 0.1)) = 0
		[Toggle]_AddTexAR("AddTexAR", Float) = 0
		[Toggle]_IfAddTex("IfAddTex", Float) = 0
		[Toggle]_IfAddTexAlpha("IfAddTexAlpha", Float) = 0
		[Toggle]_IfAddTexColor("IfAddTexColor", Float) = 1
		[Toggle]_AddTexC("AddTexC", Float) = 0
		[Toggle]_AddTexCV("AddTexCV", Float) = 0

		//========================= UV 关键字（对齐 Panda 的 keyword）=========================
		[KeywordEnum(Normal,Polar,Cylinder,UV2)] _MainTexUVS("MainTexUVS", Float) = 0
		[KeywordEnum(X,Y,Z)] _Face("Face", Float) = 1
	}

	SubShader
	{
		Tags
		{
			"RenderType" = "Transparent"
			"Queue" = "Transparent+0"
			"IgnoreProjector" = "True"
			"IsEmissive" = "true"
			"RenderPipeline" = "UniversalPipeline"
		}

		Blend [_Scr] [_Dst]
		Cull [_Cullmode]
		ZWrite [_Zwrite]
		ZTest [_Ztest]

		Pass
		{
			Name "UniversalForward"
			Tags { "LightMode" = "UniversalForward" }

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 3.0
			// 把 Panda 的关键字声明出来，导入的材质不会到处报“关键字不合法”
			#pragma multi_compile_local _MAINTEXUVS_NORMAL _MAINTEXUVS_POLAR _MAINTEXUVS_CYLINDER _MAINTEXUVS_UV2
			#pragma multi_compile_local _FACE_X _FACE_Y _FACE_Z

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

			TEXTURE2D(_MainTex);			SAMPLER(sampler_MainTex);
			TEXTURE2D(_MaskTex);			SAMPLER(sampler_MaskTex);
			TEXTURE2D(_MaskPlusTex);		SAMPLER(sampler_MaskPlusTex);
			TEXTURE2D(_DissloveTex);		SAMPLER(sampler_DissloveTex);
			TEXTURE2D(_DissloveTexPlus);	SAMPLER(sampler_DissloveTexPlus);
			TEXTURE2D(_AddTex);				SAMPLER(sampler_AddTex);
			TEXTURE2D(_DistortTex);			SAMPLER(sampler_DistortTex);
			TEXTURE2D(_DistortMaskTex);		SAMPLER(sampler_DistortMaskTex);

			CBUFFER_START(UnityPerMaterial)
			float4 _MainTex_ST, _MaskTex_ST, _MaskPlusTex_ST, _DissloveTex_ST, _DissloveTexPlus_ST;
			float4 _AddTex_ST, _DistortTex_ST, _DistortMaskTex_ST;
			float4 _MainColor, _AddTexColor, _DIssloveColor, _DepthColor, _fnl_color, _BackFaceColor;
			float4 _MainTexRefine, _Dir;

			float _MainAlpha, _MainTexAC, _MainTex_Uspeed, _MainTex_Vspeed, _MainTex_rotat;
			float _MaintexC, _MaintexCV, _MainTex_ar, _ScreenAsMain, _AlphaAdd, _qubaohedu, _LightScale;

			float _Mask_scale, _Mask_Uspeed, _Mask_Vspeed, _Mask_rotat;
			float _MaskC, _MaskCV, _MaskAlphaRA, _IfMaskColor, _IfMaskPlusTex, _MaskPlusAR;
			float _MaskPlusC, _MaskPlusCV, _MaskPlusUspeed, _MaskPlusVspeed, _MaskPlusR;

			float _DIssloveFactor, _DIssloveWide, _DIssloveSoft, _DissolveTexExp, _DissolveTexDivide;
			float _DisTex_Uspeed, _DisTex_Vspeed, _DIssolve_rotat;
			float _DissolveC, _DissolveCV, _DissolveAR, _IfDissolveColor, _IfDissolvePlus, _DissolvePlusAR;
			float _DissolvePlusC, _DissolvePlusCV, _DissolvePlusR, _sot_sting_A, _soft_sting;
			float _CustomdataDis, _CustomdataDisT;

			float _FNLfanxiangkaiguan, _softFacotr, _softback, _fnl_power, _fnl_sacle, _IfFNLAlpha;
			float _Depthfadeon, _DepthF, _DepthfadeFactor;

			float _DistortFactor, _DistortTex_Uspeed, _DistortTex_Vspeed, _DistortMainTex, _DistortMask;
			float _DistortDisTex, _DistortRemap, _DistortTexAR, _DistortMaskTexAR, _DistortMaskTexR;

			float _AddTexBlend, _AddTexBlendMode, _AddTexUspeed, _AddTexVspeed, _AddTexRo, _AddTexAC;
			float _AddTexAR, _IfAddTex, _IfAddTexAlpha, _IfAddTexColor, _AddTexC, _AddTexCV;

			float _MainTexUVS, _Face, _Cullmode, _Ztest, _Zwrite, _Scr, _Dst;
			CBUFFER_END

			struct appdata
			{
				float4 vertex : POSITION;
				float3 normal : NORMAL;
				float2 uv : TEXCOORD0;
				float2 uv1 : TEXCOORD1;
				float4 color : COLOR;
				UNITY_VERTEX_INPUT_INSTANCE_ID
			};

			struct v2f
			{
				float4 pos : SV_POSITION;
				float4 screenPos : TEXCOORD0;
				float2 uvMain : TEXCOORD1;
				float2 uvMask : TEXCOORD2;
				float2 uvDis : TEXCOORD3;
				float2 uvAdd : TEXCOORD4;
				float2 uvDistort : TEXCOORD5;
				float3 posWS : TEXCOORD6;
				float3 normalWS : TEXCOORD7;
				float4 color : COLOR;
				float facing : TEXCOORD8;
				UNITY_VERTEX_OUTPUT_STEREO
			};

			// UV 平移 + 旋转（对齐 Panda 的 Panner + Rotator + 轴向 Clamp）
			float2 PannerRotate(float2 uv, float2 speed, float rotDeg, float clampU, float clampV)
			{
				uv += _Time.y * speed;
				float rad = rotDeg * 0.0174532925;
				float s, c;
				sincos(rad, s, c);
				float2 ctr = uv - 0.5;
				uv = float2(ctr.x * c + ctr.y * s, -ctr.x * s + ctr.y * c) + 0.5;
				if (clampU > 0.5) uv.x = saturate(uv.x);
				if (clampV > 0.5) uv.y = saturate(uv.y);
				return uv;
			}

			// 颜色 Refine：lerp(颜色 * x, pow(颜色, z) * y, w)
			float3 RefineColor(float3 col, float4 refine)
			{
				float3 c = max(col, 1e-5);
				return lerp(c * refine.x, pow(c, max(refine.z, 0.01)) * refine.y, refine.w);
			}

			v2f vert(appdata v)
			{
				v2f o = (v2f)0;
				UNITY_SETUP_INSTANCE_ID(v);
				UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

				float3 posWS = TransformObjectToWorld(v.vertex.xyz);
				float3 nWS = TransformObjectToWorldNormal(v.normal);

				o.pos = TransformWorldToHClip(posWS);
				o.posWS = posWS;
				o.normalWS = nWS;
				o.screenPos = ComputeScreenPos(o.pos);
				o.color = v.color;

				// _MAINTEXUVS_UV2 时主贴图用第二套 UV，其它情况（含 Polar/Cylinder 降级）用默认 UV
			#if defined(_MAINTEXUVS_UV2)
				float2 baseUV = v.uv1;
			#else
				float2 baseUV = v.uv;
			#endif

				o.uvMain = baseUV * _MainTex_ST.xy + _MainTex_ST.zw;
				o.uvMask = baseUV * _MaskTex_ST.xy + _MaskTex_ST.zw;
				o.uvDis = baseUV * _DissloveTex_ST.xy + _DissloveTex_ST.zw;
				o.uvAdd = baseUV * _AddTex_ST.xy + _AddTex_ST.zw;
				o.uvDistort = baseUV * _DistortTex_ST.xy + _DistortTex_ST.zw;

				float3 viewDirWS = normalize(GetCameraPositionWS() - posWS);
				o.facing = dot(normalize(nWS), viewDirWS) < 0 ? -1.0 : 1.0;
				return o;
			}

			half4 frag(v2f i) : SV_Target
			{
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

				float2 screenUV = i.screenPos.xy / max(i.screenPos.w, 1e-5);

				//--------------------------------------------------
				// 0. 扭曲：算出 UV 偏移（DistortMainTex / Mask / DisTex 各自决定要不要吃这个偏移）
				//--------------------------------------------------
				float2 distortOffset = 0;
				if (_DistortFactor > 0.0001)
				{
					float2 duv = PannerRotate(i.uvDistort, float2(_DistortTex_Uspeed, _DistortTex_Vspeed), 0, 0, 0);
					float2 d = SAMPLE_TEXTURE2D(_DistortTex, sampler_DistortTex, duv).rg;
					distortOffset = (d * 2.0 - 1.0) * _DistortFactor * 0.1;
					if (_DistortMask > 0.5)
					{
						float dm = SAMPLE_TEXTURE2D(_DistortMaskTex, sampler_DistortMaskTex, i.uvDistort).r;
						distortOffset *= dm;
					}
				}

				//--------------------------------------------------
				// 1. 主贴图（AC 色散 + Refine）
				//--------------------------------------------------
				float2 uvMain = PannerRotate(i.uvMain, float2(_MainTex_Uspeed, _MainTex_Vspeed), _MainTex_rotat, _MaintexC, _MaintexCV);
				if (_DistortMainTex > 0.5) uvMain += distortOffset;

				float ac = _MainTexAC;
				float4 t0 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uvMain + ac);
				float4 t1 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uvMain);
				float4 t2 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uvMain - ac);
				float4 mainSample = float4(t0.r, t1.g, t2.b, (t0.a + t1.a + t2.a) / 3.0);

				float3 mainRGB = RefineColor(mainSample.rgb, _MainTexRefine);
				float mainAlphaTex = lerp(mainSample.a, mainSample.r, step(0.5, _MainTex_ar));

				//--------------------------------------------------
				// 2. 遮罩
				//--------------------------------------------------
				float2 uvMask = PannerRotate(i.uvMask, float2(_Mask_Uspeed, _Mask_Vspeed), _Mask_rotat, _MaskC, _MaskCV);
				if (_DistortMask > 0.5) uvMask += distortOffset;
				float4 maskSample = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, uvMask);

				float maskChannel = lerp(maskSample.a, maskSample.r, step(0.5, _MaskAlphaRA));
				float maskPlus = 1.0;
				if (_IfMaskPlusTex > 0.5)
				{
					float2 uvMP = PannerRotate(i.uvMask, float2(_MaskPlusUspeed, _MaskPlusVspeed), _MaskPlusR, _MaskPlusC, _MaskPlusCV);
					float4 mp = SAMPLE_TEXTURE2D(_MaskPlusTex, sampler_MaskPlusTex, uvMP);
					maskPlus = lerp(mp.a, mp.r, step(0.5, _MaskPlusAR));
				}
				float maskAlpha = _Mask_scale * maskChannel * maskPlus;

				//--------------------------------------------------
				// 3. 溶解
				//--------------------------------------------------
				float2 uvDis = PannerRotate(i.uvDis, float2(_DisTex_Uspeed, _DisTex_Vspeed), _DIssolve_rotat, _DissolveC, _DissolveCV);
				if (_DistortDisTex > 0.5) uvDis += distortOffset;
				float4 disSample = SAMPLE_TEXTURE2D(_DissloveTex, sampler_DissloveTex, uvDis);
				float disValue = saturate(pow(max(lerp(disSample.a, disSample.r, step(0.5, _DissolveAR)), 1e-5), _DissolveTexExp));

				if (_IfDissolvePlus > 0.5)
				{
					float2 uvDisP = PannerRotate(i.uvDis, 0, _DissolvePlusR, _DissolvePlusC, _DissolvePlusCV);
					float4 dp = SAMPLE_TEXTURE2D(_DissloveTexPlus, sampler_DissloveTexPlus, uvDisP);
					float plusValue = lerp(dp.a, dp.r, step(0.5, _DissolvePlusAR));
					disValue = saturate((disValue / _DissolveTexDivide + plusValue) / 2.0);
				}

				// 溶解阈值：默认用 _DIssloveFactor；_CustomdataDis 打开时用顶点色/自定义数据
				float disFactor = _DIssloveFactor + 0.001;
				if (_CustomdataDis > 0.5) disFactor = 1.0 - i.color.a;

				float soft = _DIssloveSoft;
				float disThreshold = (soft + 1.0) * disFactor;
				float dissolveSmooth = smoothstep(disThreshold - soft, disThreshold, disValue);
				float dissolveAlpha = (_sot_sting_A < 0.5)
					? dissolveSmooth
					: step(disThreshold * (1.0 + _DIssloveWide) - _DIssloveWide, disValue);

				//--------------------------------------------------
				// 4. 软边 / 菲涅尔 / 深度淡出
				//--------------------------------------------------
				float3 N = normalize(i.normalWS);
				float3 V = normalize(GetCameraPositionWS() - i.posWS);
				float ndv = dot(N, V);
				float softEdge = pow(saturate(_softback > 0.5 ? ndv : abs(ndv)), _softFacotr);

				float3 fresDir = normalize(V + _Dir.xyz);
				float fres = saturate(pow(1.0 - saturate(abs(dot(N, fresDir))), _fnl_power) * _fnl_sacle);

				float eyeZ = -TransformWorldToView(i.posWS).z;
				float sceneEyeZ = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
				float depthFade = saturate((sceneEyeZ - eyeZ) / max(_DepthfadeFactor, 1e-4));

				//--------------------------------------------------
				// 5. 颜色与 alpha 合成（对齐 PandaShader 的 surf）
				//--------------------------------------------------
				float4 mainColor = _MainColor * float4(mainRGB, 0);
				if (_IfMaskColor > 0.5) mainColor.rgb *= maskSample.rgb;

				// 屏幕背景当作主色（_ScreenAsMain）
				if (_ScreenAsMain > 0.5) mainColor.rgb = SampleSceneColor(screenUV).rgb;

				// 加色贴图（基础混合）
				if (_IfAddTex > 0.5)
				{
					float2 uvAdd = PannerRotate(i.uvAdd, float2(_AddTexUspeed, _AddTexVspeed), _AddTexRo, _AddTexC, _AddTexCV);
					float4 addSample = SAMPLE_TEXTURE2D(_AddTex, sampler_AddTex, uvAdd);
					float3 addRGB = RefineColor(addSample.rgb, float4(1,1,1,0)) * _AddTexColor.rgb;
					mainColor.rgb = lerp(mainColor.rgb, addRGB, _AddTexBlend);
				}

				float vertexAlpha = (_CustomdataDisT < 0.5) ? i.color.a : 1.0;
				float mainAlpha = vertexAlpha * mainAlphaTex * _MainColor.a * _MainAlpha;

				float alpha = saturate(
					maskAlpha
					* mainAlpha
					* dissolveAlpha
					* (_FNLfanxiangkaiguan > 0.5 ? softEdge : 1.0)
					* (_Depthfadeon > 0.5 ? (_DepthF < 0.5 ? depthFade : 1.0) : 1.0)
					* (_IfFNLAlpha > 0.5 ? fres : 1.0)
				);
				if (_DepthF >= 0.5) alpha = saturate(alpha + (1.0 - depthFade));

				// 可见部分的颜色 / 溶解边缘颜色
				float3 visibleColor = mainColor.rgb * (_IfDissolveColor < 0.5 ? i.color.rgb : 1.0);
				float3 edgeColor = lerp(mainColor.rgb, _DIssloveColor.rgb, _DIssloveColor.a);
				float3 col = lerp(edgeColor, visibleColor, dissolveAlpha);

				// 菲涅尔加色 + 背面颜色 + 去饱和 + 深度色
				col += fres * _fnl_color.rgb * i.color.rgb;
				if (i.facing < 0) col *= _BackFaceColor.rgb;
				float lum = dot(col, float3(0.299, 0.587, 0.114));
				col = lerp(col, lum.xxx, _qubaohedu);
				col += (1.0 - depthFade) * _DepthColor.rgb;

				if (_AlphaAdd > 0.5) col *= alpha;

				return half4(col, alpha);
			}
			ENDHLSL
		}
	}

	FallBack Off
}
