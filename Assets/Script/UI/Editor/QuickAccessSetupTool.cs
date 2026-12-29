using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 把游戏页面那三个常驻按钮（esc / f1 / bag）从菜单里搬到 Canvas 下，让它们常驻显示。
/// 菜单：Tools/常驻按钮/把 esc、f1、bag 移到 Canvas 下
/// </summary>
public static class QuickAccessSetupTool
{
    [MenuItem("Tools/常驻按钮/把 esc、f1、bag 移到 Canvas 下")]
    public static void MoveToCanvas()
    {
        // 目标父物体：菜单根所在的 Canvas（Game 场景里就是 Overlay Canvas）
        Transform parent = null;

        GameMenuController menu = Object.FindAnyObjectByType<GameMenuController>(FindObjectsInactive.Include);
        if (menu != null && menu.menuRoot != null)
        {
            Canvas c = menu.menuRoot.GetComponentInParent<Canvas>();
            if (c == null) c = menu.menuRoot.GetComponent<Canvas>();
            if (c != null) parent = c.transform;
        }

        if (parent == null)
        {
            GameObject bag = GameObject.Find("Bag");
            if (bag != null)
            {
                Canvas c = bag.GetComponentInParent<Canvas>();
                if (c != null) parent = c.transform;
            }
        }
        if (parent == null)
        {
            Canvas any = Object.FindAnyObjectByType<Canvas>();
            if (any != null) parent = any.transform;
        }

        if (parent == null)
        {
            EditorUtility.DisplayDialog("找不到 Canvas", "场景里没有可用的 Canvas。", "好");
            return;
        }

        int moved = 0;
        string[] names = { "esc", "f1", "bag" };

        Button[] all = Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        foreach (string n in names)
        {
            Button btn = null;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null) continue;
                // 忽略大小写（场景里通常叫 Esc / F1 / Bag）
                if (string.Equals(all[i].gameObject.name, n, System.StringComparison.OrdinalIgnoreCase))
                {
                    btn = all[i];
                    break;
                }
            }
            if (btn == null) continue;
            if (btn.transform.parent == parent) continue;

            Undo.SetTransformParent(btn.transform, parent, "Move quick access button");
            btn.transform.SetParent(parent, true);   // true = 保持原来的屏幕位置
            btn.transform.SetAsFirstSibling();       // 排到最底层 → 菜单会盖住它
            moved++;
        }

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(parent.gameObject.scene);

        Debug.Log("[常驻按钮] 已把 " + moved + " 个按钮移到 " + parent.name + " 下（保持原来的屏幕位置）。\n"
                  + "· 现在它们会常驻显示，菜单/背包/角色面板打开时会盖住它们\n"
                  + "· 记得 Ctrl+S 保存场景");
    }
}
