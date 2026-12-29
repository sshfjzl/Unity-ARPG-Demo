using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 一键在 Game 场景里搭好伤害数字系统（模板对象是场景里的实体，运行时只复制一批循环使用）：
///
///   DamageNumberSystem   ← 挂 DamageNumberSpawner（颜色渐变、飘动参数都在这调）
///     └─ Template        ← 数字模板（默认失活）：字体 / 字号 / 描边在这里改
///
/// 菜单：Tools/伤害数字/在 Game 场景创建伤害数字系统
/// </summary>
public static class DamageNumberSetupTool
{
    [MenuItem("Tools/伤害数字/在 Game 场景创建伤害数字系统")]
    public static void Create()
    {
        // 1) 系统对象
        GameObject sys = GameObject.Find("DamageNumberSystem");
        if (sys == null) sys = new GameObject("DamageNumberSystem");

        DamageNumberSpawner spawner = sys.GetComponent<DamageNumberSpawner>();
        if (spawner == null) spawner = sys.AddComponent<DamageNumberSpawner>();

        // 2) 模板对象（3D TextMeshPro，世界空间飘字）
        Transform exist = sys.transform.Find("Template");
        GameObject tmpl;
        if (exist != null)
        {
            tmpl = exist.gameObject;
        }
        else
        {
            tmpl = new GameObject("Template");
            tmpl.transform.SetParent(sys.transform, false);
        }

        TextMeshPro tmp = tmpl.GetComponent<TextMeshPro>();
        if (tmp == null) tmp = tmpl.AddComponent<TextMeshPro>();

        if (string.IsNullOrEmpty(tmp.text)) tmp.text = "999";
        tmp.alignment = TextAlignmentOptions.Center;
        if (tmp.fontSize < 0.5f) tmp.fontSize = 0.6f;   // 3D TMP 是世界单位：0.6 ≈ 60 厘米高
        tmp.color = Color.white;

        DamageNumber dn = tmpl.GetComponent<DamageNumber>();
        if (dn == null) dn = tmpl.AddComponent<DamageNumber>();
        dn.label = tmp;

        spawner.template = dn;
        tmpl.SetActive(false);

        EditorUtility.SetDirty(spawner);
        EditorUtility.SetDirty(dn);
        EditorUtility.SetDirty(tmp);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(sys.scene);
        Selection.activeGameObject = sys;

        Debug.Log("[伤害数字] 已在场景里创建 DamageNumberSystem + Template。\n"
                  + "· 换字体 / 字号 / 描边：选中 Template → 改 TextMeshPro 组件\n"
                  + "· 换渐变颜色：选中 DamageNumberSystem → Color Top Left（深红）/ Color Bottom Right（白）\n"
                  + "· 飘动距离、存活时间、随机散开：也在 DamageNumberSystem 上\n"
                  + "记得 Ctrl+S 保存场景。");
    }
}
