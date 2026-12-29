using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 把 Built-in 的 Panda 特效材质一键换成 URP 版 shader（VFX/Pandavfx_URP）。
///
/// 原理：两个 shader 的参数名完全一致，所以 material.shader = 新 shader 之后，
///       贴图、颜色、Toggle、数值都会原样保留，不用一个个重新连。
///
/// 菜单：Tools/VFX/...
/// </summary>
public static class PandaVFXToURP
{
    const string OldShaderName = "VFX/Pandavfx_v2.3";
    const string NewShaderName = "VFX/Pandavfx_URP";

    [MenuItem("Tools/VFX/Panda 材质转 URP（全工程）")]
    public static void ConvertAll()
    {
        List<Material> list = new List<Material>();
        foreach (string guid in AssetDatabase.FindAssets("t:Material"))
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            if (mat != null && IsOldPandaShader(mat.shader)) list.Add(mat);
        }
        Convert(list);
    }

    [MenuItem("Tools/VFX/Panda 材质转 URP（只转选中的）")]
    public static void ConvertSelected()
    {
        List<Material> list = new List<Material>();
        foreach (Object obj in Selection.objects)
        {
            Material mat = obj as Material;
            if (mat != null && IsOldPandaShader(mat.shader)) list.Add(mat);
        }
        if (list.Count == 0)
        {
            Debug.LogWarning("选中的东西里没有正在使用 Built-in PandaShader 的材质。");
            return;
        }
        Convert(list);
    }

    [MenuItem("Tools/VFX/检查 URP 的 Depth / Opaque Texture")]
    public static void CheckUrpAsset()
    {
        UniversalRenderPipelineAsset rp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (rp == null)
        {
            Debug.LogWarning("当前没有在用 URP（Render Pipeline Asset 为空），或者用的不是 URP。");
            return;
        }

        Debug.Log(
            "当前 URP 资产：" + AssetDatabase.GetAssetPath(rp) + "\n" +
            "Depth Texture = " + rp.supportsCameraDepthTexture + "   （软粒子 / 深度淡出需要它）\n" +
            "Opaque Texture = " + rp.supportsCameraOpaqueTexture + "（背景扭曲 _DistortFactor 需要它）");
    }

    static bool IsOldPandaShader(Shader shader)
    {
        if (shader == null) return false;
        if (shader.name == NewShaderName) return false;
        return shader.name == OldShaderName || shader.name.StartsWith("VFX/Pandavfx");
    }

    static void Convert(List<Material> list)
    {
        Shader urpShader = Shader.Find(NewShaderName);
        if (urpShader == null)
        {
            Debug.LogError("找不到 " + NewShaderName + "，请先确认 Assets/Tx/URP/PandaVFX_URP.shader 已经导入并且编译通过。");
            return;
        }

        int count = 0;
        foreach (Material mat in list)
        {
            if (mat == null) continue;
            Undo.RecordObject(mat, "Panda -> URP");
            mat.shader = urpShader;
            EditorUtility.SetDirty(mat);
            count++;
        }

        AssetDatabase.SaveAssets();
        Debug.Log("已把 " + count + " 个 Panda 材质转成 URP（" + NewShaderName + "）。");
    }
}
