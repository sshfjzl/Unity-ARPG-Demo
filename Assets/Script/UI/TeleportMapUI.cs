using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 展开大地图时的「传送」界面。
///
/// 重要说明：展开地图**不是运行时新建的物体**，就是 `Canvas/MiniMap` 这张 RawImage 被拉满屏幕
/// （MapZoomPan 干的）。所以你完全可以像做普通 UI 一样，在同一个 Canvas 下预先做好：
///   · 传送按钮的父物体（例如 Canvas/TeleportButtons，里面按你的排版放好按钮）
///   · 右侧介绍栏（例如 Canvas/TeleportPanel，在场景里摆成「展开后」该在的位置）
/// 本脚本只负责：展开时把它们显示出来、排到地图上面、把按钮和场景里的 TeleportPoint 对上、
/// 点按钮滑出介绍栏、点介绍栏下部的按钮完成传送。**运行时不创建任何 UI**。
/// </summary>
[DisallowMultipleComponent]
public class TeleportMapUI : MonoBehaviour
{
    [Header("展开地图时显示的物体（都预先做好）")]
    [Tooltip("传送按钮的父物体：里面按你想要的排版放好按钮，脚本按顺序用它们")]
    public RectTransform buttonsRoot;

    [Tooltip("右侧介绍栏：在场景里摆成「展开后」该在的位置，脚本负责把它从右侧滑进来")]
    public RectTransform infoPanel;

    [Header("介绍栏里的文字 / 按钮（预先做好并拖进来）")]
    public TMP_Text infoTitle;
    public TMP_Text infoDesc;

    [Tooltip("（可选）介绍栏里的第二段文字：显示 TeleportPoint 的 Description 2，留空就自动隐藏它")]
    public TMP_Text infoDesc2;

    [Tooltip("介绍栏下部那个「传送」按钮")]
    public Button confirmButton;

    [Header("传送")]
    [Tooltip("要传送的目标（留空自动用当前登场角色）")]
    public Transform playerRoot;

    [Header("按钮当地图标记")]
    [Tooltip("勾上（默认）：每个按钮自动钉在「它对应传送点」在地图上的位置 ——\n" +
             "地图放大 / 缩小（进度条、滚轮）、拖动，按钮都会跟着地图内容一起移动和缩放。\n" +
             "（按钮容器必须是 MiniMap 的子物体，脚本会自动把它铺满整张地图）")]
    public bool useAsMapMarkers = true;

    [Tooltip("标记大小倍率：1 = 按地图缩放比例跟着放大缩小，想更大/更小就调它")]
    public float markerSizeMultiplier = 1f;

    [Tooltip("介绍栏滑出速度（Canvas 单位/秒）")]
    public float panelSlideSpeed = 1600f;

    [Tooltip("勾上：介绍栏展开时，点地图上任意位置（没点到按钮/没点到介绍栏）就把它收起来，回到地图界面")]
    public bool closeWhenClickOutside = true;

    [Tooltip("传送完成后是否自动收起地图")]
    public bool closeMapAfterTeleport = true;

    [Header("地图")]
    [Tooltip("留空自动找场景里的 MapZoomPan")]
    public MapZoomPan map;

    [Header("调试")]
    public bool logTeleport = true;

    [Header("介绍栏尺寸自适应（换分辨率不会跑偏）")]
    [Tooltip("介绍栏宽度（画布单位）。默认 1470 = 你原来在场景里摆的宽度\n" +
             "（0 = 保持场景里的宽度，那种绝对像素摆法换分辨率容易跑偏）")]
    public float infoPanelWidth = 1470f;
    [Tooltip("介绍栏上下各留多少边距（像素）")]
    public float infoPanelMarginY = 120f;
    [Tooltip("介绍栏距屏幕右边多少像素（0 = 贴边）")]
    public float infoPanelRightOffset = 0f;

    //---------------------------------------------------------

    private readonly List<TeleportPoint> points = new List<TeleportPoint>();
    private readonly List<Button> buttons = new List<Button>();

    private TeleportPoint selected;
    private bool isOpen;
    private bool panelVisible;

    private Vector2 panelShownPos;
    private Vector2 panelHiddenPos;

    void Start()
    {
        if (map == null) map = FindAnyObjectByType<MapZoomPan>(FindObjectsInactive.Include);

        CollectPoints();
        CollectButtons();
        BindButtons();
        PrepareMarkerRoot();

        if (confirmButton != null)
        {
            confirmButton.onClick.RemoveAllListeners();
            confirmButton.onClick.AddListener(OnConfirmTeleport);
        }

        // 介绍栏：你在场景里摆好的位置 = 完全展开的位置；收起位置 = 再往右挪一个面板宽
        if (infoPanel != null)
        {
            NormalizeInfoPanelRect();

            panelShownPos = infoPanel.anchoredPosition;

            // 面板宽度读不到（还没排版）时给个兜底值，免得"滑出屏幕"的距离太小、看起来没收起来
            float w = infoPanel.rect.width;
            if (w < 1f) w = 800f;

            panelHiddenPos = panelShownPos + new Vector2(w + 40f, 0f);
            infoPanel.anchoredPosition = panelHiddenPos;
        }

        SetVisible(false);
    }

    /// <summary>
    /// 把介绍栏的 RectTransform 归一成「贴屏幕右边、固定宽度、上下留边距」。
    ///
    /// 原来场景里用的是「左右拉伸 + 绝对像素偏移」
    /// （SizeDelta.x = -2369.89、AnchoredPosition.x = 1184.94），
    /// 这种摆法只有在某一个分辨率下才对：1920 宽的屏幕上宽度会算成 1920-2369.89 = 负数，
    /// 面板直接错位/挤没 —— 表现就是"打包后介绍栏显示错误，编辑器里正常"。
    /// </summary>
    private void NormalizeInfoPanelRect()
    {
        if (infoPanel == null || infoPanelWidth <= 0f) return;

        // 锚点：右边竖直方向拉伸（高度跟着屏幕走）
        infoPanel.anchorMin = new Vector2(1f, 0f);
        infoPanel.anchorMax = new Vector2(1f, 1f);
        infoPanel.pivot = new Vector2(1f, 0.5f);

        // 宽度固定、高度 = 屏幕高 - 上下边距
        infoPanel.sizeDelta = new Vector2(infoPanelWidth, -Mathf.Abs(infoPanelMarginY) * 2f);
        infoPanel.anchoredPosition = new Vector2(-Mathf.Abs(infoPanelRightOffset), 0f);
    }

    /// <summary>
    /// 按钮当地图标记时，容器必须是 MiniMap 的子物体、并且铺满整张地图 ——
    /// 这样按钮用 0~1 的锚点就能精确对应地图上的世界位置。
    /// </summary>
    void PrepareMarkerRoot()
    {
        if (!useAsMapMarkers) return;
        if (buttonsRoot == null || map == null || map.mapRoot == null) return;

        if (buttonsRoot.parent != map.mapRoot)
        {
            Debug.LogWarning("[传送] 按钮容器 " + buttonsRoot.name + " 不是 MiniMap 的子物体，"
                             + "按钮不会跟着地图移动 —— 请把它拖到 Hierarchy 里的 MiniMap 下面。");
            return;
        }

        buttonsRoot.anchorMin = Vector2.zero;
        buttonsRoot.anchorMax = Vector2.one;
        buttonsRoot.offsetMin = Vector2.zero;
        buttonsRoot.offsetMax = Vector2.zero;
        buttonsRoot.pivot = new Vector2(0.5f, 0.5f);
        buttonsRoot.localScale = Vector3.one;

        // 挂了 Layout Group 的话，它会自己改按钮的位置/大小，和「地图标记」冲突
        LayoutGroup lg = buttonsRoot.GetComponent<LayoutGroup>();
        if (lg != null)
        {
            Debug.LogWarning("[传送] 按钮容器 " + buttonsRoot.name + " 上有 " + lg.GetType().Name
                             + "，它会覆盖脚本给按钮的位置 —— 用地图标记模式时请把它移除。");
        }
    }

    void Update()
    {
        bool open = map != null && map.IsExpanded;
        if (open != isOpen)
        {
            isOpen = open;
            SetVisible(open);
        }

        if (isOpen) SlidePanel();
        if (isOpen) UpdateMarkers();
        if (isOpen) HandleClickOutside();
    }

    /// <summary>
    /// 介绍栏展开时，点地图上任意位置（没点到传送按钮、也没点到介绍栏里）→ 收起来回到地图界面。
    /// </summary>
    void HandleClickOutside()
    {
        if (!closeWhenClickOutside) return;
        if (!panelVisible) return;

        Mouse mouse = Mouse.current;
        if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;

        Vector2 pos = mouse.position.ReadValue();

        // 点在介绍栏里（含里面的确认按钮）→ 不处理
        if (IsPointerOver(infoPanel, pos)) return;

        // 点在某个传送按钮上 → 交给按钮自己的点击（它会重新播一遍滑出）
        for (int i = 0; i < buttons.Count; i++)
        {
            Button b = buttons[i];
            if (b == null || !b.gameObject.activeInHierarchy) continue;
            if (IsPointerOver(b.transform as RectTransform, pos)) return;
        }

        // 其它位置 → 收起介绍栏，回到地图
        panelVisible = false;
    }

    bool IsPointerOver(RectTransform rt, Vector2 screenPos)
    {
        if (rt == null || !rt.gameObject.activeInHierarchy) return false;

        Canvas canvas = rt.GetComponentInParent<Canvas>();
        Camera cam = null;
        if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
            cam = canvas.worldCamera;

        return RectTransformUtility.RectangleContainsScreenPoint(rt, screenPos, cam);
    }

    /// <summary>
    /// 按钮当地图标记：按「传送点的世界坐标」换算成地图上的 0~1 位置，
    /// 用锚点把按钮钉在那里 —— 这样地图缩放（进度条 / 滚轮）、拖动时，
    /// 按钮都会跟着地图内容一起移动、一起缩放。
    /// </summary>
    void UpdateMarkers()
    {
        if (!useAsMapMarkers) return;
        if (map == null || map.mapRoot == null || buttonsRoot == null) return;

        Camera cam = map.mapCamera;
        if (cam == null || !cam.orthographic) return;

        Vector3 cp = cam.transform.position;
        float halfH = Mathf.Max(0.001f, cam.orthographicSize);
        float aspect = cam.aspect > 0.01f ? cam.aspect : 1f;
        float halfW = halfH * aspect;

        // 缩放倍率：地图刚好看整个范围（zoom = 1）时为 1，放大后按钮跟着变大
        float baseOrtho = ComputeBaseOrtho(aspect);
        float zoomScale = (baseOrtho > 0.001f) ? (baseOrtho / halfH) : 1f;
        float scale = zoomScale * markerSizeMultiplier;

        for (int i = 0; i < buttons.Count && i < points.Count; i++)
        {
            Button b = buttons[i];
            if (b == null) continue;

            RectTransform rt = b.transform as RectTransform;
            if (rt == null) continue;

            Vector3 wp = points[i].transform.position;
            float u = (wp.x - cp.x) / (halfW * 2f) + 0.5f;
            float v = (wp.z - cp.z) / (halfH * 2f) + 0.5f;

            rt.anchorMin = new Vector2(u, v);
            rt.anchorMax = new Vector2(u, v);
            rt.anchoredPosition = Vector2.zero;
            rt.localScale = new Vector3(scale, scale, 1f);

            // 视野外的标记先藏起来，免得飘在地图外面
            bool inside = u >= 0f && u <= 1f && v >= 0f && v <= 1f;
            if (b.gameObject.activeSelf != inside) b.gameObject.SetActive(inside);
        }
    }

    /// <summary>zoom = 1 时相机的正交大小（和 MapZoomPan 的算法一致），用来算标记缩放倍率</summary>
    float ComputeBaseOrtho(float aspect)
    {
        float minX = Mathf.Min(map.xRange.x, map.xRange.y);
        float maxX = Mathf.Max(map.xRange.x, map.xRange.y);
        float minZ = Mathf.Min(map.zRange.x, map.zRange.y);
        float maxZ = Mathf.Max(map.zRange.x, map.zRange.y);

        float sizeX = Mathf.Max(1f, maxX - minX);
        float sizeZ = Mathf.Max(1f, maxZ - minZ);

        float needY = sizeZ * 0.5f;
        float needX = sizeX * 0.5f / Mathf.Max(0.01f, aspect);

        return (map.expandFit == MapExpandFit.FillScreen) ? Mathf.Min(needY, needX) : Mathf.Max(needY, needX);
    }

    //=========================================================
    // 收集 / 绑定
    //=========================================================

    void CollectPoints()
    {
        points.Clear();

        TeleportPoint[] found = FindObjectsByType<TeleportPoint>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < found.Length; i++)
        {
            if (found[i] != null) points.Add(found[i]);
        }

        // 按 order 排，order 相同再按名字，保证「哪个按钮对应哪个点」是确定的
        points.Sort((a, b) =>
        {
            int c = a.order.CompareTo(b.order);
            if (c != 0) return c;
            return string.Compare(a.title, b.title, System.StringComparison.Ordinal);
        });

        if (logTeleport)
            Debug.Log("[传送] 场景里的传送点共 " + points.Count + " 个：" +
                      string.Join("、", points.ConvertAll(p => p.title)));
    }

    void CollectButtons()
    {
        buttons.Clear();
        if (buttonsRoot == null) return;

        // GetComponentsInChildren 返回的就是 Hierarchy 里的先后顺序
        Button[] found = buttonsRoot.GetComponentsInChildren<Button>(true);
        for (int i = 0; i < found.Length; i++) buttons.Add(found[i]);
    }

    void BindButtons()
    {
        for (int i = 0; i < buttons.Count; i++)
        {
            Button b = buttons[i];
            bool used = i < points.Count;

            b.gameObject.SetActive(used);
            if (!used) continue;

            TeleportPoint p = points[i];

            TMP_Text label = b.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = p.title;

            TeleportPoint captured = p;
            b.onClick.RemoveAllListeners();
            b.onClick.AddListener(() => Select(captured));
        }

        if (logTeleport && buttons.Count < points.Count)
        {
            Debug.LogWarning("[传送] 传送点有 " + points.Count + " 个，但按钮只有 " + buttons.Count
                             + " 个 —— 在 " + (buttonsRoot != null ? buttonsRoot.name : "Buttons Root")
                             + " 里再多放几个按钮吧。");
        }
    }

    //=========================================================
    // 显示 / 隐藏
    //=========================================================

    void SetVisible(bool visible)
    {
        if (buttonsRoot != null)
        {
            buttonsRoot.gameObject.SetActive(visible);
            if (visible) BringAboveMap(buttonsRoot);          // 排到地图上面
        }

        if (infoPanel != null)
        {
            infoPanel.gameObject.SetActive(visible);
            if (visible) BringAboveMap(infoPanel);
        }

        if (!visible)
        {
            selected = null;
            panelVisible = false;
            if (infoPanel != null) infoPanel.anchoredPosition = panelHiddenPos;
        }
    }

    /// <summary>
    /// 把某个 UI 排到地图上面：
    ///   · 和地图在同一个 Canvas → 排到最后（画在最上层）
    ///   · 在别的 Canvas → 把它的 Sorting Order 提到比地图高
    /// </summary>
    void BringAboveMap(RectTransform rt)
    {
        if (rt == null) return;

        rt.SetAsLastSibling();

        Canvas c = rt.GetComponentInParent<Canvas>();
        Canvas mapCanvas = (map != null) ? map.mapCanvas : null;

        if (c != null && mapCanvas != null && c != mapCanvas && c.sortingOrder <= mapCanvas.sortingOrder)
        {
            c.overrideSorting = true;
            c.sortingOrder = mapCanvas.sortingOrder + 10;
        }
    }

    void SlidePanel()
    {
        if (infoPanel == null) return;

        Vector2 target = panelVisible ? panelShownPos : panelHiddenPos;
        Vector2 cur = infoPanel.anchoredPosition;

        if ((cur - target).sqrMagnitude < 0.01f)
        {
            infoPanel.anchoredPosition = target;
            return;
        }

        // ⚠ 用 unscaledDeltaTime：开地图时游戏是暂停的（timeScale = 0），用 deltaTime 就永远不动
        infoPanel.anchoredPosition = Vector2.MoveTowards(cur, target, panelSlideSpeed * Time.unscaledDeltaTime);
    }

    //=========================================================
    // 交互
    //=========================================================

    void Select(TeleportPoint p)
    {
        if (p == null) return;

        selected = p;

        if (infoTitle != null) infoTitle.text = p.title;
        if (infoDesc != null) infoDesc.text = p.description;

        // 第二段文字（可选）：没有内容就把那个文本藏起来，免得留着上一个传送点的字
        if (infoDesc2 != null)
        {
            bool has2 = !string.IsNullOrEmpty(p.description2);
            infoDesc2.text = has2 ? p.description2 : "";
            if (infoDesc2.gameObject.activeSelf != has2)
                infoDesc2.gameObject.SetActive(has2);
        }

        // 每次点按钮都重新播一遍「滑出」：
        // 如果介绍栏已经展开着，先瞬移回屏幕外，再滑进来 —— 这样点不同按钮都会有划出动画
        if (infoPanel != null && panelVisible)
            infoPanel.anchoredPosition = panelHiddenPos;

        panelVisible = true;
    }

    void OnConfirmTeleport()
    {
        if (selected == null)
        {
            if (logTeleport) Debug.LogWarning("[传送] 还没选传送点（先点地图上的传送按钮）");
            return;
        }

        Transform target = ResolvePlayer();
        if (target == null)
        {
            Debug.LogWarning("[传送] 找不到玩家角色");
            return;
        }

        Vector3 dest = selected.Destination;

        // 有刚体：先清速度再改位置，否则物理解算会把它拽回去
        Rigidbody rb = target.GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.position = dest;
        }
        target.position = dest;

        // 让移动脚本下一帧重新判定落地，别残留「悬空」状态
        SimplePlayerMovement mv = target.GetComponent<SimplePlayerMovement>();
        if (mv != null) mv.ForceGroundedRefresh();

        if (logTeleport)
            Debug.Log("[传送] 已传送到「" + selected.title + "」→ " + dest);

        panelVisible = false;

        if (closeMapAfterTeleport && map != null) map.Collapse();
    }

    Transform ResolvePlayer()
    {
        if (playerRoot != null) return playerRoot;

        if (GameManager.Instance != null && GameManager.Instance.playerModol != null)
            return GameManager.Instance.playerModol.transform;

        if (PlayerControl.Instance != null && PlayerControl.Instance.currentPlayerModol != null)
            return PlayerControl.Instance.currentPlayerModol.transform;

        GameObject p = GameObject.Find("Player");
        return p != null ? p.transform : null;
    }
}
