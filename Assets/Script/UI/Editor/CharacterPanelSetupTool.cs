using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 一键在 Game 场景里搭好角色 / 装备面板骨架（全部是场景里的实体对象，默认失活）。
/// 生成后可以随便调大小、位置、背景颜色、图片；运行时脚本只负责显示/隐藏和填数据。
///
/// 菜单：Tools/角色面板/在 Game 场景创建角色面板
/// </summary>
public static class CharacterPanelSetupTool
{
    private static readonly Color PanelBg = new Color(0f, 0f, 0f, 0.86f);
    private static readonly Color SubBg = new Color(1f, 1f, 1f, 0.08f);
    private static readonly Color BtnColor = new Color(0.25f, 0.55f, 0.85f, 0.85f);
    private static readonly Color EquipBtnColor = new Color(0.55f, 0.78f, 1f, 0.35f);   // 浅蓝、低透明

    [MenuItem("Tools/角色面板/在 Game 场景创建角色面板")]
    public static void CreatePanel()
    {
        // 已经有了就直接选中，不重复创建
        CharacterPanelUI exist = Object.FindAnyObjectByType<CharacterPanelUI>(FindObjectsInactive.Include);
        if (exist != null)
        {
            Selection.activeGameObject = exist.gameObject;
            Debug.Log("[角色面板] 场景里已经有角色面板了，已选中它（想重建就先删掉旧的）");
            return;
        }

        // Canvas（层级最高，盖在菜单/背包上面）
        GameObject canvasGo = new GameObject("CharacterPanelCanvas",
            typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 150;

        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // 面板根
        GameObject panel = NewUI("CharacterPanel", canvasGo.transform, true);
        FullStretch(panel);
        CharacterPanelUI ui = panel.AddComponent<CharacterPanelUI>();
        ui.panelRoot = panel;
        CharacterPreview preview = panel.AddComponent<CharacterPreview>();

        // 背景
        Image bg = NewImage("Background", panel.transform, PanelBg);
        FullStretch(bg.gameObject);

        // 右上角“退出”按钮（关面板）
        Button closeBtn = NewButton("CloseBtn", panel.transform, "退出", BtnColor);
        RectTransform closeRT = closeBtn.GetComponent<RectTransform>();
        closeRT.anchorMin = closeRT.anchorMax = new Vector2(1f, 1f);
        closeRT.pivot = new Vector2(1f, 1f);
        closeRT.sizeDelta = new Vector2(110f, 50f);
        closeRT.anchoredPosition = new Vector2(-16f, -16f);
        ui.panelCloseButton = closeBtn;

        // 左侧角色按钮列（屏幕宽度 1/10）
        GameObject left = NewUI("LeftColumn", panel.transform, true);
        RectTransform leftRT = left.GetComponent<RectTransform>();
        leftRT.anchorMin = new Vector2(0f, 0f);
        leftRT.anchorMax = new Vector2(0.1f, 1f);
        leftRT.offsetMin = new Vector2(10f, 10f);
        leftRT.offsetMax = new Vector2(-4f, -10f);

        VerticalLayoutGroup leftLayout = left.AddComponent<VerticalLayoutGroup>();
        leftLayout.spacing = 10f;
        leftLayout.childControlWidth = true;
        leftLayout.childControlHeight = false;
        leftLayout.childForceExpandWidth = true;
        leftLayout.childForceExpandHeight = false;

        for (int i = 1; i <= 4; i++)   // 先做 4 个，多余的运行时自动隐藏；想加就在这复制
        {
            Button b = NewButton("BtnChar" + i, left.transform, "角色 " + i, BtnColor);
            LayoutElement le = b.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 70f;
        }

        // 中间展示区
        GameObject stage = NewUI("CenterStage", panel.transform, true);
        FullStretch(stage);

        GameObject previewPoint = NewUI("PreviewPoint", stage.transform, true);
        RectTransform ppRT = previewPoint.GetComponent<RectTransform>();
        ppRT.anchorMin = ppRT.anchorMax = new Vector2(0.5f, 0.5f);
        ppRT.sizeDelta = new Vector2(10f, 10f);
        ppRT.anchoredPosition = new Vector2(0f, -80f);

        // 环绕角色的 4 个装备按钮（0武器 1头盔 2护甲 3饰品）
        string[] slotNames = { "武器", "头盔", "护甲", "饰品" };
        Vector2[] slotPos =
        {
            new Vector2(-320f, 120f),   // 武器（左上）
            new Vector2( 320f, 120f),   // 头盔（右上）
            new Vector2(-320f, -260f),  // 护甲（左下）
            new Vector2( 320f, -260f)   // 饰品（右下）
        };

        for (int i = 0; i < 4; i++)
        {
            Button b = NewButton("EquipBtn_" + i, stage.transform, slotNames[i], EquipBtnColor);
            RectTransform rt = b.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(140f, 140f);
            rt.anchoredPosition = slotPos[i];

            Image icon = NewImage("Icon", b.transform, new Color(1f, 1f, 1f, 0.15f));
            RectTransform iconRT = icon.GetComponent<RectTransform>();
            iconRT.anchorMin = Vector2.zero;
            iconRT.anchorMax = Vector2.one;
            iconRT.offsetMin = new Vector2(10f, 26f);
            iconRT.offsetMax = new Vector2(-10f, -6f);
            icon.raycastTarget = false;

            // 按钮文字往下挪一点，别压住图标
            Transform label = b.transform.Find("Label");
            if (label != null)
            {
                RectTransform lrt = label as RectTransform;
                lrt.anchorMin = new Vector2(0f, 0f);
                lrt.anchorMax = new Vector2(1f, 0f);
                lrt.pivot = new Vector2(0.5f, 0f);
                lrt.anchoredPosition = new Vector2(0f, 4f);
                lrt.sizeDelta = new Vector2(-10f, 24f);
            }
        }

        // 右侧装备列表面板
        GameObject right = NewUI("RightPanel", panel.transform, false);
        Image rightBg = right.AddComponent<Image>();
        rightBg.color = PanelBg;
        RectTransform rightRT = right.GetComponent<RectTransform>();
        rightRT.anchorMin = new Vector2(0.72f, 0.05f);
        rightRT.anchorMax = new Vector2(0.98f, 0.95f);
        rightRT.offsetMin = Vector2.zero;
        rightRT.offsetMax = Vector2.zero;

        TMP_Text rightTitle = NewText("Title", right.transform, "装备", 34f, TextAlignmentOptions.Center);
        RectTransform rtTitle = rightTitle.rectTransform;
        rtTitle.anchorMin = new Vector2(0f, 1f);
        rtTitle.anchorMax = new Vector2(1f, 1f);
        rtTitle.pivot = new Vector2(0.5f, 1f);
        rtTitle.anchoredPosition = new Vector2(0f, -10f);
        rtTitle.sizeDelta = new Vector2(-20f, 50f);

        RectTransform content = NewScrollView(right.transform, out Button rightClose);
        rightClose.GetComponent<RectTransform>().anchoredPosition = new Vector2(-10f, -10f);

        // 列表条目（预创建 20 条，运行时填数据）
        for (int i = 0; i < 20; i++)
        {
            GameObject item = NewUI("Item" + (i + 1), content, true);
            RectTransform irt = item.GetComponent<RectTransform>();
            irt.sizeDelta = new Vector2(0f, 64f);

            Image itemBg = item.AddComponent<Image>();
            itemBg.color = SubBg;

            Button itemBtn = item.AddComponent<Button>();
            itemBtn.targetGraphic = itemBg;

            Image itemIcon = NewImage("Icon", item.transform, Color.clear);
            RectTransform iRT = itemIcon.GetComponent<RectTransform>();
            iRT.anchorMin = new Vector2(0f, 0.5f);
            iRT.anchorMax = new Vector2(0f, 0.5f);
            iRT.pivot = new Vector2(0f, 0.5f);
            iRT.sizeDelta = new Vector2(52f, 52f);
            iRT.anchoredPosition = new Vector2(6f, 0f);

            TMP_Text itemName = NewText("Name", item.transform, "物品", 24f, TextAlignmentOptions.Left);
            RectTransform nRT = itemName.rectTransform;
            nRT.anchorMin = new Vector2(0f, 0f);
            nRT.anchorMax = new Vector2(1f, 1f);
            nRT.offsetMin = new Vector2(66f, 0f);
            nRT.offsetMax = new Vector2(-50f, 0f);

            TMP_Text itemCount = NewText("Count", item.transform, "", 22f, TextAlignmentOptions.Right);
            RectTransform cRT = itemCount.rectTransform;
            cRT.anchorMin = new Vector2(1f, 0f);
            cRT.anchorMax = new Vector2(1f, 1f);
            cRT.pivot = new Vector2(1f, 0.5f);
            cRT.sizeDelta = new Vector2(50f, 0f);
            cRT.anchoredPosition = new Vector2(-6f, 0f);

            EquipListItem itemScript = item.AddComponent<EquipListItem>();
            itemScript.button = itemBtn;
            itemScript.icon = itemIcon;
            itemScript.nameText = itemName;
            itemScript.countText = itemCount;

            item.SetActive(false);
        }

        // 装备信息面板
        GameObject info = NewUI("InfoPanel", panel.transform, false);
        Image infoBg = info.AddComponent<Image>();
        infoBg.color = PanelBg;
        RectTransform infoRT = info.GetComponent<RectTransform>();
        infoRT.anchorMin = infoRT.anchorMax = new Vector2(0.5f, 0.5f);
        infoRT.sizeDelta = new Vector2(560f, 620f);
        infoRT.anchoredPosition = Vector2.zero;

        Image infoIcon = NewImage("Icon", info.transform, Color.clear);
        RectTransform iiRT = infoIcon.GetComponent<RectTransform>();
        iiRT.anchorMin = iiRT.anchorMax = new Vector2(0.5f, 1f);
        iiRT.pivot = new Vector2(0.5f, 1f);
        iiRT.sizeDelta = new Vector2(160f, 160f);
        iiRT.anchoredPosition = new Vector2(0f, -20f);

        TMP_Text infoName = NewText("Name", info.transform, "装备名", 32f, TextAlignmentOptions.Center);
        infoName.rectTransform.anchorMin = infoName.rectTransform.anchorMax = new Vector2(0.5f, 1f);
        infoName.rectTransform.pivot = new Vector2(0.5f, 1f);
        infoName.rectTransform.sizeDelta = new Vector2(-40f, 46f);
        infoName.rectTransform.anchoredPosition = new Vector2(0f, -190f);

        TMP_Text infoStats = NewText("Stats", info.transform, "属性", 26f, TextAlignmentOptions.TopLeft);
        infoStats.rectTransform.anchorMin = new Vector2(0f, 0.35f);
        infoStats.rectTransform.anchorMax = new Vector2(1f, 0.66f);
        infoStats.rectTransform.offsetMin = new Vector2(24f, 0f);
        infoStats.rectTransform.offsetMax = new Vector2(-24f, 0f);

        TMP_Text infoDesc = NewText("Desc", info.transform, "说明", 24f, TextAlignmentOptions.TopLeft);
        infoDesc.rectTransform.anchorMin = new Vector2(0f, 0.12f);
        infoDesc.rectTransform.anchorMax = new Vector2(1f, 0.34f);
        infoDesc.rectTransform.offsetMin = new Vector2(24f, 0f);
        infoDesc.rectTransform.offsetMax = new Vector2(-24f, 0f);

        Button confirm = NewButton("ConfirmBtn", info.transform, "确认装备", BtnColor);
        confirm.GetComponent<RectTransform>().anchorMin = confirm.GetComponent<RectTransform>().anchorMax = new Vector2(0.5f, 0f);
        confirm.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0f);
        confirm.GetComponent<RectTransform>().sizeDelta = new Vector2(220f, 64f);
        confirm.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, 24f);

        Button infoClose = NewButton("CloseBtn", info.transform, "关闭", BtnColor);
        infoClose.GetComponent<RectTransform>().anchorMin = infoClose.GetComponent<RectTransform>().anchorMax = new Vector2(1f, 1f);
        infoClose.GetComponent<RectTransform>().pivot = new Vector2(1f, 1f);
        infoClose.GetComponent<RectTransform>().sizeDelta = new Vector2(70f, 40f);
        infoClose.GetComponent<RectTransform>().anchoredPosition = new Vector2(-6f, -6f);

        info.SetActive(false);

        // 右上角小属性面板（1/5 宽 × 1/4 高，可调）
        GameObject small = NewUI("AttrSmall", panel.transform, false);
        Image smallBg = small.AddComponent<Image>();
        smallBg.color = PanelBg;
        RectTransform smallRT = small.GetComponent<RectTransform>();
        smallRT.anchorMin = new Vector2(0.79f, 0.74f);
        smallRT.anchorMax = new Vector2(0.99f, 0.98f);
        smallRT.offsetMin = Vector2.zero;
        smallRT.offsetMax = Vector2.zero;

        TMP_Text smallValues = NewText("Values", small.transform, "属性", 26f, TextAlignmentOptions.TopLeft);
        RectTransform svRT = smallValues.rectTransform;
        svRT.anchorMin = new Vector2(0f, 0f);
        svRT.anchorMax = new Vector2(1f, 1f);
        svRT.offsetMin = new Vector2(16f, 60f);
        svRT.offsetMax = new Vector2(-16f, -12f);

        Button expand = NewButton("ExpandBtn", small.transform, "展开全部属性", new Color(BtnColor.r, BtnColor.g, BtnColor.b, 0.95f));
        RectTransform exRT = expand.GetComponent<RectTransform>();
        exRT.anchorMin = new Vector2(0f, 0f);
        exRT.anchorMax = new Vector2(1f, 0f);
        exRT.pivot = new Vector2(0.5f, 0f);
        exRT.sizeDelta = new Vector2(-20f, 46f);
        exRT.anchoredPosition = new Vector2(0f, 10f);

        // 全屏属性面板（滚动）
        GameObject full = NewUI("AttrFull", panel.transform, false);
        Image fullBg = full.AddComponent<Image>();
        fullBg.color = PanelBg;
        FullStretch(full);

        RectTransform fullContent = NewScrollView(full.transform, out Button collapse);
        collapse.GetComponent<RectTransform>().anchoredPosition = new Vector2(-10f, -10f);

        TMP_Text fullValues = NewText("Values", fullContent, "属性", 28f, TextAlignmentOptions.TopLeft);
        fullValues.rectTransform.anchorMin = new Vector2(0f, 1f);
        fullValues.rectTransform.anchorMax = new Vector2(1f, 1f);
        fullValues.rectTransform.pivot = new Vector2(0.5f, 1f);
        fullValues.rectTransform.sizeDelta = new Vector2(-40f, 100f);
        fullValues.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        fullValues.enableWordWrapping = true;

        full.SetActive(false);

        // 面板默认失活（打开时才显示）
        panel.SetActive(false);

        ui.preview = preview;
        preview.stage = previewPoint.transform;

        EditorUtility.SetDirty(ui);
        EditorUtility.SetDirty(preview);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(panel.scene);
        Selection.activeGameObject = canvasGo;

        Debug.Log("[角色面板] 已生成 CharacterPanelCanvas / CharacterPanel。\n"
                  + "· 背景颜色：CharacterPanel/Background 的 Image\n"
                  + "· 右上角小面板大小：AttrSmall 的 Rect Transform（默认 1/5 宽 × 1/4 高）\n"
                  + "· 左右按钮、装备按钮位置大小都可以直接改\n"
                  + "· 记得 Ctrl+S 保存场景；然后在场景里挂一个空的 CharacterPanelUI 引用就能用了（脚本会自动找子物体）");
    }

    /// <summary>给“已经生成过”的面板补一个右上角的退出按钮（老版本生成的面板没有它）</summary>
    [MenuItem("Tools/角色面板/给角色面板补一个退出按钮")]
    public static void AddCloseButton()
    {
        CharacterPanelUI ui = Object.FindAnyObjectByType<CharacterPanelUI>(FindObjectsInactive.Include);
        if (ui == null)
        {
            EditorUtility.DisplayDialog("找不到角色面板",
                "场景里没有 CharacterPanelUI。\n先运行 Tools/角色面板/在 Game 场景创建角色面板。", "好");
            return;
        }

        Transform root = (ui.panelRoot != null) ? ui.panelRoot.transform : ui.transform;

        Transform exist = root.Find("CloseBtn");
        Button btn;
        if (exist != null)
        {
            btn = exist.GetComponent<Button>();
        }
        else
        {
            btn = NewButton("CloseBtn", root, "退出", BtnColor);
            RectTransform rt = btn.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.sizeDelta = new Vector2(110f, 50f);
            rt.anchoredPosition = new Vector2(-16f, -16f);
        }

        ui.panelCloseButton = btn;
        EditorUtility.SetDirty(ui);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(btn.gameObject.scene);
        Selection.activeGameObject = btn.gameObject;

        Debug.Log("[角色面板] 已在面板右上角补上“退出”按钮，并连到 CharacterPanelUI.panelCloseButton。记得 Ctrl+S。");
    }

    //=========================================================
    // 小工具
    //=========================================================

    private static GameObject NewUI(string name, Transform parent, bool withRect)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    private static Image NewImage(string name, Transform parent, Color color)
    {
        GameObject go = NewUI(name, parent, true);
        Image img = go.AddComponent<Image>();
        img.color = color;
        return img;
    }

    private static TMP_Text NewText(string name, Transform parent, string content, float size, TextAlignmentOptions align)
    {
        GameObject go = NewUI(name, parent, true);
        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.text = content;
        tmp.fontSize = size;
        tmp.alignment = align;
        tmp.raycastTarget = false;
        if (TMP_Settings.defaultFontAsset != null) tmp.font = TMP_Settings.defaultFontAsset;
        return tmp;
    }

    private static Button NewButton(string name, Transform parent, string label, Color color)
    {
        Image img = NewImage(name, parent, color);

        Button btn = img.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;

        TMP_Text txt = NewText("Label", img.transform, label, 26f, TextAlignmentOptions.Center);
        RectTransform rt = txt.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        return btn;
    }

    private static void FullStretch(GameObject go)
    {
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    /// <summary>建一个带滚动条的列表：Scroll → Viewport → Content，返回 Content（并输出关闭按钮）</summary>
    private static RectTransform NewScrollView(Transform parent, out Button closeButton)
    {
        GameObject scrollGo = NewUI("Scroll", parent, true);
        RectTransform scrollRT = scrollGo.GetComponent<RectTransform>();
        scrollRT.anchorMin = new Vector2(0f, 0f);
        scrollRT.anchorMax = new Vector2(1f, 1f);
        scrollRT.offsetMin = new Vector2(12f, 12f);
        scrollRT.offsetMax = new Vector2(-12f, -70f);

        ScrollRect scroll = scrollGo.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;

        GameObject viewport = NewUI("Viewport", scrollGo.transform, true);
        RectTransform vRT = viewport.GetComponent<RectTransform>();
        vRT.anchorMin = Vector2.zero;
        vRT.anchorMax = Vector2.one;
        vRT.offsetMin = Vector2.zero;
        vRT.offsetMax = Vector2.zero;
        viewport.AddComponent<RectMask2D>();

        GameObject content = NewUI("Content", viewport.transform, true);
        RectTransform cRT = content.GetComponent<RectTransform>();
        cRT.anchorMin = new Vector2(0f, 1f);
        cRT.anchorMax = new Vector2(1f, 1f);
        cRT.pivot = new Vector2(0.5f, 1f);
        cRT.sizeDelta = new Vector2(0f, 0f);

        VerticalLayoutGroup layout = content.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 6f;
        layout.padding = new RectOffset(6, 6, 6, 6);
        layout.childControlWidth = true;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter = content.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scroll.viewport = vRT;
        scroll.content = cRT;

        closeButton = NewButton("CloseBtn", parent, "关闭", BtnColor);
        RectTransform btnRT = closeButton.GetComponent<RectTransform>();
        btnRT.anchorMin = btnRT.anchorMax = new Vector2(1f, 1f);
        btnRT.pivot = new Vector2(1f, 1f);
        btnRT.sizeDelta = new Vector2(70f, 40f);

        return cRT;
    }
}
