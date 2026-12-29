using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// TMP 文字「每个字后面一块浅白底」的检查 / 修复工具。
///
/// TMP 字体的材质不是独立的 .mat 文件，而是**字体资源内部的子资源**，
/// 所以在 Project 里翻不到 —— 这个菜单帮你直接改它，并把当前状态打进 Console。
///
/// 用法：
///   · 在 Project 里选中字体资源（xxx SDF.asset），或在场景里选中那段文字
///   · 菜单 Tools/字体/检查并修复 TMP 白底
/// </summary>
public static class TmpTextFixTool
{
    [MenuItem("Tools/字体/检查并修复 TMP 白底", false, 1)]
    public static void Fix()
    {
        Object sel = Selection.activeObject;
        TMP_FontAsset font = sel as TMP_FontAsset;

        // 选中的是场景里的文字对象 → 取它用的字体
        if (font == null)
        {
            GameObject go = sel as GameObject;
            if (go != null)
            {
                TMP_Text t = go.GetComponentInChildren<TMP_Text>(true);
                if (t != null) font = t.font;
            }
        }

        if (font == null)
        {
            EditorUtility.DisplayDialog("TMP 白底",
                "先在 Project 窗口里选中字体资源（xxx SDF.asset），\n"
                + "或者在场景里选中那段出问题的文字，再点这个菜单。", "好");
            return;
        }

        Material m = font.material;
        if (m == null)
        {
            Debug.LogError("[TMP 检查] 字体「" + font.name + "」上没有材质。"
                           + "在字体资源的 Inspector 里点 Material 字段右侧重新指一下（或重新生成字体）。");
            return;
        }

        //--------------------------------------------------
        // 1) 先把当前状态打出来（这决定了是哪种毛病）
        //--------------------------------------------------
        string info = "[TMP 检查] 字体：" + font.name
                    + "\n  材质：" + m.name
                    + "    着色器：" + (m.shader != null ? m.shader.name : "★无★");

        if (m.HasProperty("_GradientScale")) info += "\n  _GradientScale = " + m.GetFloat("_GradientScale") + "  (正常 9~10)";
        if (m.HasProperty("_FaceDilate")) info += "\n  _FaceDilate    = " + m.GetFloat("_FaceDilate") + "  (正常 0)";
        if (m.HasProperty("_OutlineWidth")) info += "\n  _OutlineWidth  = " + m.GetFloat("_OutlineWidth") + "  (正常 0)";
        if (m.HasProperty("_UnderlayColor"))
        {
            Color uc = m.GetColor("_UnderlayColor");
            info += "\n  _UnderlayColor = " + uc.ToString("F2") + "  (a>0 就是给字加底衬)";
        }

        Texture tex = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
        info += "\n  _MainTex = " + (tex != null
                    ? (tex.name + "  " + tex.width + "x" + tex.height + "  格式:" + tex.graphicsFormat)
                    : "★没有贴图（这就会导致每个字一块白底）★");

        string[] keys = m.shaderKeywords;
        info += "\n  材质关键字：" + ((keys != null && keys.Length > 0) ? string.Join(" ", keys) : "（无）");

        Debug.Log(info);

        //--------------------------------------------------
        // 2) 修：关掉描边 / 底衬，Gradient Scale 拉回 9
        //--------------------------------------------------
        Undo.RecordObject(m, "修复 TMP 白底");

        if (m.HasProperty("_GradientScale") && m.GetFloat("_GradientScale") < 5f)
            m.SetFloat("_GradientScale", 9f);

        if (m.HasProperty("_FaceDilate")) m.SetFloat("_FaceDilate", 0f);
        if (m.HasProperty("_OutlineWidth")) m.SetFloat("_OutlineWidth", 0f);

        if (m.HasProperty("_OutlineColor"))
        {
            Color c = m.GetColor("_OutlineColor");
            c.a = 0f;
            m.SetColor("_OutlineColor", c);
        }
        if (m.HasProperty("_UnderlayColor"))
        {
            Color c = m.GetColor("_UnderlayColor");
            c.a = 0f;
            m.SetColor("_UnderlayColor", c);
        }

        m.DisableKeyword("OUTLINE_ON");
        m.DisableKeyword("UNDERLAY_ON");
        m.DisableKeyword("GLOW_ON");

        EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssets();

        Debug.Log("[TMP 检查] 已执行修复：描边/底衬/发光全部关掉，Gradient Scale 拉回 9。\n"
                  + "         现在看文字是否正常；如果还是白底，把上面那一整段日志发给我。");
    }
}
