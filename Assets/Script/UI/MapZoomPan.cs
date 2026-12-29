using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 展开方式（展开时相机怎么框住你设置的那块场景范围）
/// </summary>
public enum MapExpandFit
{
    [InspectorName("完整显示整个范围（短的那边会留空）")]
    ContainScene = 0,
    [InspectorName("铺满屏幕（超出屏幕的部分裁掉，可拖动看）")]
    FillScreen = 1
}

/// <summary>
/// 小地图的「展开成整个场景的大地图 / 缩放 / 拖动」。
///
/// ⚠ 需要的组件（小地图 RawImage、地图相机、右侧进度条、进度条上下的两张图）
///    都要你事先在场景里做好，这个脚本运行时只会显隐和改数值，不会创建任何组件。
///
/// 展开时它做了什么：
///   1) 把 MiniMap 这张 RawImage 拉满整个 Canvas，并排到最上层（盖住其它 UI）；
///   2) 把右侧进度条也排到最上层 —— 不然整条进度条会被铺满屏幕的地图盖住、看不见；
///   3) 把地图相机从父物体（角色）里拿出来，切成「正交 + 俯视你设置的那块范围」——
///      不拿出来，相机就会被角色每帧带回去，看起来"还是小地图"；
///   4) 场景里若有多台相机渲染同一张地图贴图（每个角色一台），只保留一台（其余临时禁用），
///      并且优先挑「正在生效」的那台：角色没登场时它的相机是失活的（父物体被关掉了），
///      用那台的话贴图不会重新渲染，画面会停在上一帧的小地图上；
///   5) 每帧（LateUpdate）再校正一次相机，别的脚本去动它也会被拉回来。
/// 收起时：相机、跟随关系、小地图位置、进度条位置全部还原。
/// </summary>
[DisallowMultipleComponent]
public class MapZoomPan : MonoBehaviour
{
    [Header("显示")]
    [Tooltip("小地图：Canvas 下的 MiniMap（RawImage）")]
    public RectTransform mapRoot;

    [Header("HUD 画布自适应（让屏幕上的 UI 在不同分辨率下比例一致）")]
    [Tooltip("勾上 = 自动把这个 HUD 画布（MiniMap / 进度条 / 传送简介等所在的 Canvas）\n" +
             "切成「按屏幕缩放」。原来是「固定像素」模式，换分辨率所有 UI 都会变大变小、还会跑偏")]
    public bool autoFitCanvasScaler = true;
    [Tooltip("参考分辨率：你这套 UI 是按这个分辨率摆的（从你场景里的数值反推出来是 3840×2160）")]
    public Vector2 canvasReferenceResolution = new Vector2(3840f, 2160f);

    [Header("小地图大小随分辨率自动缩放")]
    [Tooltip("勾上 = 小地图的「位置 + 大小」都按屏幕比例算，换分辨率不会偏大/跑出画面（推荐）")]
    public bool autoFitMinimap = true;
    [Tooltip("小地图边长 = 屏幕短边 × 这个值。0.25 = 屏幕高度的四分之一（你原来在 4K 下就是 0.25）")]
    public float minimapSizeFraction = 0.25f;
    [Tooltip("小地图离屏幕左上角的边距 = 屏幕短边 × 这个值")]
    public float minimapMarginFraction = 0.02f;

    [Tooltip("小地图上的 RawImage（留空自动取）")]
    public RawImage mapImage;
    [Tooltip("（可选）展开时铺满屏幕的父物体/背景")]
    public RectTransform mapPanel;
    [Tooltip("所属 Canvas（留空自动找）")]
    public Canvas mapCanvas;

    [Header("地图相机（展开时切到俯视整个场景）")]
    [Tooltip("留空会自动定位：优先找“渲染这张地图贴图的相机”")]
    public Camera mapCamera;
    [Tooltip("展开时是否把相机切成俯视整个场景")]
    public bool useSceneView = true;

    [Header("整个场景的范围（世界坐标）：展开时相机就看这一块")]
    [Tooltip("X 轴：最小值、最大值")]
    public Vector2 xRange = new Vector2(-100f, 100f);
    [Tooltip("Z 轴：最小值、最大值")]
    public Vector2 zRange = new Vector2(-100f, 100f);
    [Tooltip("俯视相机放多高（要高于场景里的建筑/山）")]
    public float cameraHeight = 100f;
    [Tooltip("展开时自动把相机抬到「你设置的范围里最高物体」之上，避免相机在山里/地面下（画面发黑、穿模）")]
    public bool autoLiftCamera = true;
    [Tooltip("完整显示=整个范围都在屏幕里；铺满屏幕=放大到填满屏幕，多用进度条/拖动看")]
    public MapExpandFit expandFit = MapExpandFit.ContainScene;
    [Tooltip("展开时把地图贴图临时改成这个高度（0 = 自动用当前屏幕分辨率）。调大更清晰，更吃性能")]
    public int expandRenderTextureSize = 0;
    [Tooltip("展开时是否暂停游戏")]
    public bool pauseGameWhenOpen = false;

    [Header("按键")]
    public Key toggleKey = Key.M;
    [Tooltip("按住 Alt 时点一下小地图也能展开")]
    public bool expandOnAltClick = true;

    [Header("右侧进度条（缩放）")]
    [Tooltip("整条进度条的父物体（留空会自动在 Canvas 下找 MapZoomBar）")]
    public RectTransform zoomBarRoot;
    [Tooltip("竖直进度条，方向要是 Bottom To Top")]
    public Slider zoomSlider;
    [Tooltip("进度条上面那张图（点一下放大）")]
    public Image zoomUpImage;
    [Tooltip("进度条下面那张图（点一下缩小）")]
    public Image zoomDownImage;
    [Tooltip("没展开地图时把进度条藏起来")]
    public bool hideZoomBarWhenClosed = true;
    [Tooltip("最小缩放：1 = 正好看到整个场景")]
    public float minZoom = 1f;
    [Tooltip("最大缩放（越大看得越近）")]
    public float maxZoom = 5f;
    [Tooltip("滚轮每一格改变多少缩放")]
    public float scrollStep = 0.15f;
    [Tooltip("点上下两张图时每次改变的缩放")]
    public float buttonStep = 0.5f;

    [Header("拖动")]
    public bool enableDrag = true;
    [Tooltip("允许拖出场景范围的比例：0 = 不能超出，0.5 = 可以多拖一半")]
    public float panLimit = 0f;

    [Header("日志")]
    [Tooltip("打开/收起时输出地图范围、相机状态等（排查问题用）")]
    public bool logEnabled = true;

    //---------------------------------------------------------

    private bool expanded;
    private float zoom = 1f;
    private Vector2 pan;                    // 相机相对场景中心的偏移（世界单位）
    private bool dragging;
    private Vector2 dragStartMouse;
    private Vector2 dragStartPan;
    private bool syncingSlider;

    // 小地图快照
    private Vector2 rootAnchorMin, rootAnchorMax, rootPivot, rootAnchoredPos, rootSizeDelta;
    private Vector3 rootLocalScale;
    private int rootSibling;
    private Rect imageBaseUv;
    private Vector2 panelAnchorMin, panelAnchorMax, panelPivot, panelAnchoredPos, panelSizeDelta;
    private Vector3 panelLocalScale;

    // 相机快照
    private Transform camOldParent;
    private Vector3 camLocalPos;
    private Quaternion camLocalRot;
    private Vector3 camLocalScale;
    private bool camOrthographic;
    private float camOrthoSize;
    private float camFov;
    private float camAspect;
    private float camNearClip;
    private float camFarClip;
    private float activeHeight;             // 本次展开实际用的相机高度（可能被自动抬高）
    private bool camActiveSelf;
    private bool camForcedActive;
    private bool camDetached;               // 相机是不是被我们从父物体里拿出来过
    private MonoBehaviour[] camScripts;
    private bool[] camScriptsEnabled;

    // 渲染同一张地图贴图的所有相机（可能不止一台）
    private Camera[] rtCameras;
    private bool[] rtCamerasEnabled;

    // 渲染贴图快照
    private RenderTexture camRT;
    private int rtWidth, rtHeight;
    private bool rtSaved;                   // 原始尺寸是否已经记录过（展开中改窗口大小要复用）
    private int lastScreenW, lastScreenH;   // 展开时的屏幕尺寸（变了就重算，避免画面被拉伸）

    // 进度条快照（展开时会被提到最上层，收起时还原）
    private readonly List<Transform> barSnapT = new List<Transform>();
    private readonly List<int> barSnapIndex = new List<int>();
    private Canvas barOtherCanvas;
    private bool barOtherCanvasChanged;
    private bool barOtherOldOverride;
    private int barOtherOldOrder;

    // 父物体 Canvas 正在激活/失活时 Unity 不允许改同级顺序，这时先记下来，等正常帧再补
    private bool deactivating;
    private bool pendingSiblingRestore;

    public bool IsExpanded { get { return expanded; } }

    // 让别的脚本（比如 GameMenuController）能问一句「地图开着吗」
    public static MapZoomPan Current;
    private static int escapeFrame = -1;

    /// <summary>这一帧的 ESC 已经被大地图用掉了（避免同一次 ESC 又去把菜单打开）</summary>
    public static bool EscapeConsumedThisFrame { get { return escapeFrame == Time.frameCount; } }

    /// <summary>有没有大地图正展开着</summary>
    public static bool AnyExpanded { get { return Current != null && Current.expanded; } }

    void Awake()
    {
        Current = this;

        if (mapRoot == null) mapRoot = transform as RectTransform;
        if (mapImage == null) mapImage = GetComponent<RawImage>();
        if (mapCanvas == null && mapRoot != null) mapCanvas = mapRoot.GetComponentInParent<Canvas>();

        if (mapRoot != null)
        {
            rootAnchorMin = mapRoot.anchorMin;
            rootAnchorMax = mapRoot.anchorMax;
            rootPivot = mapRoot.pivot;
            rootAnchoredPos = mapRoot.anchoredPosition;
            rootSizeDelta = mapRoot.sizeDelta;
            rootLocalScale = mapRoot.localScale;
            rootSibling = mapRoot.GetSiblingIndex();
        }

        if (mapImage != null) imageBaseUv = mapImage.uvRect;

        if (mapPanel != null)
        {
            panelAnchorMin = mapPanel.anchorMin;
            panelAnchorMax = mapPanel.anchorMax;
            panelPivot = mapPanel.pivot;
            panelAnchoredPos = mapPanel.anchoredPosition;
            panelSizeDelta = mapPanel.sizeDelta;
            panelLocalScale = mapPanel.localScale;
        }

        AutoFindZoomControls();
        activeHeight = cameraHeight;
        CacheMapCameras();
        CacheCamera();
    }

    void Start()
    {
        ApplyCanvasScaler();

        AutoFindZoomControls();
        SetupSlider();
        WireZoomButtons();

        if (zoomBarRoot == null && zoomSlider == null)
            Debug.LogWarning("[地图] 场景里没有右侧缩放进度条。"
                             + "在 Unity 里点菜单 Tools/地图/① 创建右侧缩放进度条（编辑器也会自动帮你建一个）就能补上；"
                             + "也可以自己在 Canvas 下建一个名字带 MapZoomBar 的竖向 Slider，脚本会自动认出来。");

        // 没展开地图时先把进度条藏起来（在编辑器里它是显示的，方便你调位置/图片）
        if (hideZoomBarWhenClosed) SetZoomBarVisible(false);

        Canvas.ForceUpdateCanvases();
        EnsureMapVisible(true);      // 开局自检一次（顺便打印分辨率，方便排查）
    }

    void OnDisable()
    {
        if (!expanded) return;

        // ⚠ 这里是被「父物体 Canvas 正在失活」触发的，此时 Unity 不允许改同级顺序
        // （会报 Cannot change the sibling position of GameObject ... while activating
        //   or deactivating the parent GameObject）
        // 所以告诉 Collapse 先别动同级顺序，改到下一帧正常的时候再补。
        deactivating = true;
        try { Collapse(); }
        finally { deactivating = false; }
    }

    void OnDestroy()
    {
        if (Current == this) Current = null;
    }

    void Update()
    {
        Keyboard kb = Keyboard.current;
        Mouse mouse = Mouse.current;

        // 上次是在「父物体正在失活」的时候收起的，同级顺序留到这里补（现在改是合法的）
        if (pendingSiblingRestore)
        {
            pendingSiblingRestore = false;
            if (mapRoot != null && mapRoot.parent != null)
                mapRoot.SetSiblingIndex(Mathf.Clamp(rootSibling, 0, mapRoot.parent.childCount - 1));
            ApplyBarSiblingRestore();
        }

        // 展开时按 ESC 也收起（和 M 一样）；顺便标记这一帧的 ESC 已被用掉，
        // 免得 GameMenuController 收到同一个 ESC 又去把菜单打开
        if (expanded && kb != null && kb.escapeKey.wasPressedThisFrame)
        {
            escapeFrame = Time.frameCount;
            Collapse();
            return;
        }

        if (kb != null && kb[toggleKey].wasPressedThisFrame) Toggle();

        if (expandOnAltClick && !expanded && kb != null && mouse != null)
        {
            bool alt = kb.leftAltKey.isPressed || kb.rightAltKey.isPressed;
            if (alt && mouse.leftButton.wasPressedThisFrame && IsPointerOnMap(mouse.position.ReadValue()))
                Expand();
        }

        // 没展开地图时，分辨率变了（切窗口 / 换显示器 / Alt+Enter）就重新自检一次小地图位置
        if (!expanded && (Screen.width != lastScreenW || Screen.height != lastScreenH))
        {
            lastScreenW = Screen.width;
            lastScreenH = Screen.height;
            EnsureMapVisible(false);
        }

        if (!expanded) return;

        if (mouse != null)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
                SetZoom(zoom + Mathf.Sign(scroll) * scrollStep);
        }

        HandleDrag(mouse);
    }

    void LateUpdate()
    {
        if (!expanded || !useSceneView) return;

        // 相机被销毁了（比如开图的时候角色被删掉）→ 直接收起，别让画面卡住
        if (mapCamera == null)
        {
            Collapse();
            return;
        }

        // 展开过程中改了窗口大小 / 分辨率 → 贴图和视野按新比例重算，不然画面会被拉伸
        if (Screen.width != lastScreenW || Screen.height != lastScreenH)
        {
            lastScreenW = Screen.width;
            lastScreenH = Screen.height;

            PrepareRenderTexture();
            if (mapCamera.targetTexture != null)
                mapCamera.aspect = (float)mapCamera.targetTexture.width / Mathf.Max(1, mapCamera.targetTexture.height);
            if (mapPanel == null) Stretch(mapRoot);
        }

        // 相机是被拿出来用的那种（失活相机）→ 继续保持没有父物体；
        // 正常情况压根没动过父子关系，这里啥也不用做
        if (camDetached && mapCamera.transform.parent != null)
            mapCamera.transform.SetParent(null, true);

        ApplyCameraView();
    }

    //=========================================================
    // 展开 / 收起
    //=========================================================

    //=========================================================
    // 小地图位置自检：换分辨率后别跑到屏幕外
    //=========================================================

    /// <summary>
    /// 把这个 HUD 画布切成「按屏幕缩放」。
    ///
    /// 场景里原来是「Constant Pixel Size（固定像素）」：所有 UI 的尺寸/位置都是写死的像素，
    /// 换一台分辨率不同的电脑，整套 UI 的大小比例就全变了（1920 显示器上会显得大一倍），
    /// 而且像传送简介那种"绝对像素"面板还会算成负宽度、直接错位。
    ///
    /// 切成 ScaleWithScreenSize + 参考分辨率后，画布单位固定成参考分辨率，
    /// 实际显示时整体等比缩放 —— 谁的屏幕都能保持一样的比例。
    /// </summary>
    private void ApplyCanvasScaler()
    {
        if (!autoFitCanvasScaler || mapCanvas == null) return;

        CanvasScaler scaler = mapCanvas.GetComponent<CanvasScaler>();
        if (scaler == null) return;

        // 已经是对的就别动（你在 Inspector 里手设过也一样）
        if (scaler.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize
            && scaler.referenceResolution == canvasReferenceResolution)
            return;

        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = canvasReferenceResolution;
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        Debug.Log("[地图] 已把 HUD 画布切成「按屏幕缩放」，参考分辨率 "
                  + canvasReferenceResolution.x + "×" + canvasReferenceResolution.y
                  + "（这样不同分辨率的电脑上 UI 比例都一样）");
    }

    /// <summary>
    /// 小地图是用「离屏幕边缘多少像素」这种**绝对像素**定位的
    /// （你的 MiniMap 就是锚点在右边、Pos X = -3574），
    /// 这个值只有在某一个分辨率下才刚好落在左上角 ——
    /// 换分辨率（编辑器 Game 视图 ≠ 打包后的实际分辨率）它就会整块跑到屏幕外面，
    /// 表现就是「打包后左上角的小地图不见了，但按 M 展开地图还是好的」。
    ///
    /// 这里在开局、以及分辨率变化时检查一次：只要它跑到画面外，就自动拉回左上角，
    /// 并在 Console 里说清楚（连当前分辨率一起打印，方便排查）。
    /// </summary>
    /// <param name="verbose">true = 位置正常时也打印一行（开局用）</param>
    public void EnsureMapVisible(bool verbose)
    {
        if (expanded) return;                  // 展开时它本来就铺满屏幕，不用管
        if (mapRoot == null) return;

        RectTransform canvasRect = (mapCanvas != null)
            ? mapCanvas.transform as RectTransform
            : (mapRoot.parent as RectTransform);
        if (canvasRect == null) return;

        Vector2 canvasSize = canvasRect.rect.size;
        if (canvasSize.x <= 1f || canvasSize.y <= 1f) return;   // 还没排版好，下次再说

        // ① 推荐做法：位置和大小都按屏幕短边算 ——
        //    不然「536 像素」在 4K 上只占 1/4 高，在 1080p 上就占一半高，看起来就是「小地图太大了」。
        if (autoFitMinimap)
        {
            float basis = Mathf.Min(canvasSize.x, canvasSize.y);      // 用短边算，任何宽高比都是正方形
            float size = Mathf.Max(80f, basis * minimapSizeFraction);
            float fitMargin = Mathf.Max(0f, basis * minimapMarginFraction);

            mapRoot.anchorMin = new Vector2(0f, 1f);
            mapRoot.anchorMax = new Vector2(0f, 1f);
            mapRoot.pivot = new Vector2(0.5f, 0.5f);
            mapRoot.sizeDelta = new Vector2(size, size);
            mapRoot.anchoredPosition = new Vector2(fitMargin + size * 0.5f, -(fitMargin + size * 0.5f));

            UpdateSavedRootRect();

            if (verbose)
                Debug.Log("[地图] 小地图已按屏幕自适应：屏幕 " + Screen.width + "x" + Screen.height
                          + "，画布 " + canvasSize.ToString("F0")
                          + "，小地图边长 " + size.ToString("F0")
                          + "（短边 × " + minimapSizeFraction + "），边距 " + fitMargin.ToString("F0"));
            return;
        }

        // ② 没开自适应：只在小地图跑到画面外的时候救一下
        // 元素中心换算到「以 Canvas 中心为原点」的坐标（anchorMin == anchorMax 时才这么算）
        Vector2 anchorPoint = new Vector2(
            canvasRect.rect.xMin + canvasSize.x * mapRoot.anchorMin.x,
            canvasRect.rect.yMin + canvasSize.y * mapRoot.anchorMin.y);

        Vector2 center = anchorPoint + mapRoot.anchoredPosition;
        Rect viewRect = new Rect(canvasRect.rect.xMin, canvasRect.rect.yMin, canvasSize.x, canvasSize.y);

        if (viewRect.Contains(center))
        {
            if (verbose || logEnabled)
                Debug.Log("[地图] 小地图位置正常（屏幕 " + Screen.width + "x" + Screen.height
                          + "，位置 " + center.ToString("F0") + "）");
            return;
        }

        // 跑到画面外了 → 拉回左上角（20 像素边距），并保留原来大小
        float w = mapRoot.rect.width;
        float h = mapRoot.rect.height;
        const float margin = 20f;

        mapRoot.anchorMin = new Vector2(0f, 1f);
        mapRoot.anchorMax = new Vector2(0f, 1f);
        mapRoot.anchoredPosition = new Vector2(margin + w * 0.5f, -(margin + h * 0.5f));

        UpdateSavedRootRect();

        Debug.LogWarning("[地图] 小地图跑到画面外了（当前分辨率 " + Screen.width + "x" + Screen.height
                         + "，位置 " + center.ToString("F0") + "），已自动拉回左上角。\n"
                         + "         想彻底固定：勾上 Auto Fit Minimap（按屏幕比例自动摆），"
                         + "或把 MiniMap 的 Anchor 改成左上角再自己填边距。");
    }

    /// <summary>
    /// 把当前的锚点/位置/大小记成「收起时要还原成的样子」。
    /// 不收起来更新的话，收起地图后会又变回原来那套跑偏/过大的数值。
    /// </summary>
    private void UpdateSavedRootRect()
    {
        if (mapRoot == null) return;

        rootAnchorMin = mapRoot.anchorMin;
        rootAnchorMax = mapRoot.anchorMax;
        rootPivot = mapRoot.pivot;
        rootAnchoredPos = mapRoot.anchoredPosition;
        rootSizeDelta = mapRoot.sizeDelta;
    }

    public void Toggle()
    {
        if (expanded) Collapse();
        else Expand();
    }

    public void Expand()
    {
        if (expanded || mapRoot == null) return;

        if (mapCamera == null || rtCameras == null) CacheMapCameras();
        PickActiveMapCamera();

        expanded = true;
        zoom = Mathf.Clamp(1f, minZoom, maxZoom);
        pan = Vector2.zero;

        // 1) 小地图铺满屏幕
        if (mapPanel != null)
        {
            Stretch(mapPanel);
            Canvas.ForceUpdateCanvases();

            float pw = Mathf.Max(1f, mapPanel.rect.width);
            float ph = Mathf.Max(1f, mapPanel.rect.height);
            float texAspect = (mapCamera != null && mapCamera.aspect > 0.01f) ? mapCamera.aspect : TextureAspect();

            float fitW, fitH;
            if (texAspect >= pw / ph) { fitW = pw; fitH = pw / texAspect; }
            else { fitH = ph; fitW = ph * texAspect; }

            mapRoot.anchorMin = new Vector2(0.5f, 0.5f);
            mapRoot.anchorMax = new Vector2(0.5f, 0.5f);
            mapRoot.pivot = new Vector2(0.5f, 0.5f);
            mapRoot.anchoredPosition = Vector2.zero;
            mapRoot.sizeDelta = new Vector2(fitW, fitH);
            mapRoot.localScale = Vector3.one;
        }
        else
        {
            Stretch(mapRoot);
        }

        mapRoot.SetAsLastSibling();

        // 2) 进度条要排在地图后面（也就是画在地图上面），不然会被铺满屏幕的地图盖住
        BringZoomBarToFront();
        SetZoomBarVisible(true);
        SyncSliderValue();

        // 3) 相机切成俯视整个场景
        if (useSceneView && mapCamera != null)
        {
            CacheCamera();                       // 记录当前状态（每次展开都重新记一次）

            // ① 一般**不**动相机的父子关系：
            //    相机的位置/旋转每帧都会被 ApplyCameraView 重新覆盖，挂在角色下面被带着走也没关系；
            //    而给「预制体实例里的子物体」SetParent(null) 很容易触发 Unity 内部断言
            //    （Assertion failed on expression: 't.GetParent() == nullptr'）。
            //    只有「相机在当前层级里是失活的」时才必须把它拿出来，否则它根本不渲染。
            camDetached = false;
            camForcedActive = false;

            if (!mapCamera.gameObject.activeInHierarchy)
            {
                if (mapCamera.transform.parent != null)
                {
                    mapCamera.transform.SetParent(null, true);
                    camDetached = true;
                }

                if (!mapCamera.gameObject.activeSelf)
                {
                    mapCamera.gameObject.SetActive(true);
                    camForcedActive = true;
                }

                Debug.LogWarning("[地图] 用的相机 " + mapCamera.name
                                 + " 在层级里是失活的（角色没登场？），展开时已临时把它拿出来并打开，收起时会还原。");
            }

            // ③ 关掉相机上的脚本（比如跟随逻辑）；URP 的附加相机数据不动它
            if (camScripts != null)
            {
                for (int i = 0; i < camScripts.Length; i++)
                {
                    if (camScripts[i] == null) continue;
                    if (camScripts[i].GetType().Name.Contains("UniversalAdditionalCameraData")) continue;
                    camScriptsEnabled[i] = camScripts[i].enabled;
                    camScripts[i].enabled = false;
                }
            }

            // ④ 场景里若有多台相机渲染同一张贴图，只留一台
            if (rtCameras != null)
            {
                for (int i = 0; i < rtCameras.Length; i++)
                {
                    if (rtCameras[i] == null) continue;
                    rtCamerasEnabled[i] = rtCameras[i].enabled;
                    rtCameras[i].enabled = (rtCameras[i] == mapCamera);
                }
            }

            // 相机高度：范围内有比 cameraHeight 更高的东西就把它抬上去，免得相机埋在山里
            activeHeight = cameraHeight;
            if (autoLiftCamera)
            {
                float top = ComputeSceneTopY();
                if (top > float.MinValue && top + 30f > activeHeight)
                {
                    activeHeight = top + 30f;
                    if (logEnabled)
                        Debug.Log("[地图] 相机高度自动抬到 " + activeHeight + "（范围内最高物体到 " + top + "）");
                }
            }

            // 远裁剪面要够远，抬得高才不会把地面裁掉
            mapCamera.nearClipPlane = Mathf.Min(camNearClip, 0.1f);
            mapCamera.farClipPlane = Mathf.Max(camFarClip, activeHeight + 500f);

            PrepareRenderTexture();
            lastScreenW = Screen.width;
            lastScreenH = Screen.height;

            mapCamera.orthographic = true;
            if (mapCamera.targetTexture != null)
                mapCamera.aspect = (float)mapCamera.targetTexture.width / Mathf.Max(1, mapCamera.targetTexture.height);
            else
                mapCamera.aspect = (Screen.height > 0) ? (float)Screen.width / Screen.height : mapCamera.aspect;

            ApplyCameraView();

            // 这一行不受 logEnabled 影响：出问题时看这行就知道范围/相机对不对
            Debug.Log("[地图] 展开：相机 " + mapCamera.name
                          + "，范围 X[" + xRange.x + "," + xRange.y + "] Z[" + zRange.x + "," + zRange.y + "]"
                          + "，跨度 " + SceneSize + "，正交大小 " + mapCamera.orthographicSize
                          + "，位置 " + mapCamera.transform.position
                          + "，高度 " + activeHeight
                          + "，贴图 " + (mapCamera.targetTexture != null
                                ? (mapCamera.targetTexture.width + "x" + mapCamera.targetTexture.height) : "无"));
        }
        else if (mapCamera == null)
        {
            Debug.LogWarning("[地图] 没找到地图相机：展开只会放大画面。"
                             + "检查 MiniMapCamera 的 Target Texture 是不是 MiniMap.renderTexture。");
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (UIManager.Instance != null) UIManager.Instance.MapOpenBlock = true;
        if (pauseGameWhenOpen) Time.timeScale = 0f;
    }

    public void Collapse()
    {
        if (!expanded || mapRoot == null) return;

        expanded = false;
        dragging = false;

        // 还原小地图
        mapRoot.anchorMin = rootAnchorMin;
        mapRoot.anchorMax = rootAnchorMax;
        mapRoot.pivot = rootPivot;
        mapRoot.anchoredPosition = rootAnchoredPos;
        mapRoot.sizeDelta = rootSizeDelta;
        mapRoot.localScale = rootLocalScale;

        if (deactivating) pendingSiblingRestore = true;      // 等正常帧再放回原来的层级顺序
        else if (mapRoot.parent != null)
            mapRoot.SetSiblingIndex(Mathf.Clamp(rootSibling, 0, mapRoot.parent.childCount - 1));

        if (mapImage != null) mapImage.uvRect = imageBaseUv;

        if (mapPanel != null)
        {
            mapPanel.anchorMin = panelAnchorMin;
            mapPanel.anchorMax = panelAnchorMax;
            mapPanel.pivot = panelPivot;
            mapPanel.anchoredPosition = panelAnchoredPos;
            mapPanel.sizeDelta = panelSizeDelta;
            mapPanel.localScale = panelLocalScale;
        }

        // 进度条还原
        RestoreZoomBarOrder(!deactivating);
        if (hideZoomBarWhenClosed) SetZoomBarVisible(false);

        // 贴图不管相机在不在都还原（相机被销毁这种极端情况也不会把贴图留在放大状态）
        RestoreRenderTexture();

        // 还原相机
        if (useSceneView && mapCamera != null)
        {
            if (camScripts != null)
            {
                for (int i = 0; i < camScripts.Length; i++)
                {
                    if (camScripts[i] == null) continue;
                    if (camScripts[i].GetType().Name.Contains("UniversalAdditionalCameraData")) continue;
                    camScripts[i].enabled = camScriptsEnabled[i];
                }
            }

            if (rtCameras != null)
            {
                for (int i = 0; i < rtCameras.Length; i++)
                {
                    if (rtCameras[i] == null) continue;
                    rtCameras[i].enabled = rtCamerasEnabled[i];
                }
            }

            // 先决定它自己开着还是关着，再放回原来的父物体
            if (camForcedActive) mapCamera.gameObject.SetActive(camActiveSelf);
            camForcedActive = false;

            if (camDetached && camOldParent != null)
                mapCamera.transform.SetParent(camOldParent, false);
            camDetached = false;

            mapCamera.transform.localPosition = camLocalPos;
            mapCamera.transform.localRotation = camLocalRot;
            mapCamera.transform.localScale = camLocalScale;

            mapCamera.orthographic = camOrthographic;
            mapCamera.orthographicSize = camOrthoSize;
            mapCamera.fieldOfView = camFov;
            mapCamera.aspect = camAspect;
            mapCamera.nearClipPlane = camNearClip;
            mapCamera.farClipPlane = camFarClip;
            activeHeight = cameraHeight;
        }

        if (UIManager.Instance != null) UIManager.Instance.MapOpenBlock = false;
        if (pauseGameWhenOpen) Time.timeScale = 1f;

        if (!(UIManager.Instance != null && UIManager.Instance.IsUIOpen))
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        if (logEnabled) Debug.Log("[地图] 收起");
    }

    //=========================================================
    // 缩放 / 拖动（都是改相机）
    //=========================================================

    public void SetZoom(float value)
    {
        float v = Mathf.Clamp(value, minZoom, maxZoom);
        if (Mathf.Approximately(v, zoom)) return;

        zoom = v;
        ApplyCameraView();
        SyncSliderValue();
    }

    /// <summary>相机视野 = 整个场景范围 / zoom，位置 = 场景中心 + 拖动偏移</summary>
    private void ApplyCameraView()
    {
        if (mapCamera == null) return;

        Vector2 size = SceneSize;
        Vector2 c = SceneCenter;

        float z = Mathf.Max(0.01f, zoom);
        float aspect = (mapCamera.aspect > 0.01f) ? mapCamera.aspect : 1f;

        // 竖直方向至少要覆盖 zRange 的跨度，水平方向至少要覆盖 xRange 的跨度
        float needY = size.y * 0.5f / z;
        float needX = size.x * 0.5f / aspect / z;

        mapCamera.orthographic = true;
        mapCamera.orthographicSize = Mathf.Max(0.01f,
            (expandFit == MapExpandFit.FillScreen) ? Mathf.Min(needY, needX) : Mathf.Max(needY, needX));

        // 拖动范围：不超出场景范围（panLimit 可额外放宽）
        float os = mapCamera.orthographicSize;
        float extra = 1f + Mathf.Max(0f, panLimit);
        float maxX = Mathf.Max(0f, size.x * 0.5f - os * aspect) * extra;
        float maxY = Mathf.Max(0f, size.y * 0.5f - os) * extra;

        pan.x = Mathf.Clamp(pan.x, -maxX, maxX);
        pan.y = Mathf.Clamp(pan.y, -maxY, maxY);

        mapCamera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        mapCamera.transform.position = new Vector3(c.x + pan.x, activeHeight, c.y + pan.y);
    }

    private void HandleDrag(Mouse mouse)
    {
        if (!enableDrag || mouse == null || mapCamera == null) return;

        Vector2 pos = mouse.position.ReadValue();
        bool holding = mouse.middleButton.isPressed || mouse.leftButton.isPressed;

        if (mouse.middleButton.wasPressedThisFrame ||
            (mouse.leftButton.wasPressedThisFrame && IsPointerOnMap(pos) && !IsPointerOnZoomBar(pos)))
        {
            dragging = true;
            dragStartMouse = pos;
            dragStartPan = pan;
        }

        if (dragging && !holding) dragging = false;
        if (!dragging) return;

        Vector2 delta = pos - dragStartMouse;

        // 屏幕像素 → 世界单位（屏幕高 = 2 × orthographicSize）
        float worldPerPixel = (mapCamera.orthographicSize * 2f) / Mathf.Max(1f, Screen.height);

        pan = dragStartPan - delta * worldPerPixel;
        ApplyCameraView();
    }

    //=========================================================
    // 相机 / 贴图
    //=========================================================

    private void CacheMapCameras()
    {
        RenderTexture rt = (mapImage != null) ? mapImage.texture as RenderTexture : null;
        List<Camera> list = new List<Camera>();

        if (rt != null)
        {
            Camera[] all = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].targetTexture == rt) list.Add(all[i]);
            }
        }

        if (list.Count == 0 && mapCamera != null) list.Add(mapCamera);

        if (list.Count == 0)
        {
            Camera found = FindMapCameraByName();
            if (found != null) list.Add(found);
        }

        if (list.Count == 0) return;

        mapCamera = list[0];
        rtCameras = list.ToArray();
        rtCamerasEnabled = new bool[rtCameras.Length];
        for (int i = 0; i < rtCameras.Length; i++)
            rtCamerasEnabled[i] = (rtCameras[i] != null) && rtCameras[i].enabled;

        if (logEnabled)
            Debug.Log("[地图] 渲染这张地图贴图的相机共 " + rtCameras.Length + " 台，使用：" + mapCamera.name);
    }

    /// <summary>
    /// 每台渲染同一张贴图的相机里，挑一台「正在生效」的。
    /// 角色没登场时它的相机是失活的（父物体被 SetActive(false)），用那台贴图不会刷新。
    /// </summary>
    private void PickActiveMapCamera()
    {
        if (rtCameras == null || rtCameras.Length == 0) return;

        for (int i = 0; i < rtCameras.Length; i++)
        {
            if (rtCameras[i] == null) continue;
            if (rtCameras[i].isActiveAndEnabled) { mapCamera = rtCameras[i]; return; }
        }

        for (int i = 0; i < rtCameras.Length; i++)
        {
            if (rtCameras[i] != null) { mapCamera = rtCameras[i]; return; }
        }
    }

    private void CacheCamera()
    {
        if (mapCamera == null) return;

        camOldParent = mapCamera.transform.parent;
        camLocalPos = mapCamera.transform.localPosition;
        camLocalRot = mapCamera.transform.localRotation;
        camLocalScale = mapCamera.transform.localScale;
        camActiveSelf = mapCamera.gameObject.activeSelf;

        camOrthographic = mapCamera.orthographic;
        camOrthoSize = mapCamera.orthographicSize;
        camFov = mapCamera.fieldOfView;
        camAspect = mapCamera.aspect;
        camNearClip = mapCamera.nearClipPlane;
        camFarClip = mapCamera.farClipPlane;

        camScripts = mapCamera.GetComponents<MonoBehaviour>();   // Camera 本身不是 MonoBehaviour，所以这里只有脚本
        camScriptsEnabled = new bool[camScripts.Length];
        for (int i = 0; i < camScripts.Length; i++)
            camScriptsEnabled[i] = (camScripts[i] != null) && camScripts[i].enabled;
    }

    private Camera FindMapCameraByName()
    {
        Camera[] all = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == null) continue;
            if (all[i].gameObject.name.ToLower().Contains("minimap")) return all[i];
        }
        return null;
    }

    /// <summary>当前设置的范围里最高物体的 Y（用来决定相机要放多高）</summary>
    private float ComputeSceneTopY()
    {
        float top = float.MinValue;

        float minX = Mathf.Min(xRange.x, xRange.y);
        float maxX = Mathf.Max(xRange.x, xRange.y);
        float minZ = Mathf.Min(zRange.x, zRange.y);
        float maxZ = Mathf.Max(zRange.x, zRange.y);

        Renderer[] rs = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < rs.Length; i++)
        {
            Renderer r = rs[i];
            if (r == null) continue;
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;

            Vector3 s = r.bounds.size;
            if (s.x > 1500f || s.z > 1500f) continue;   // 天空盒/海面这种超大物体不算

            Bounds bb = r.bounds;
            if (bb.max.x < minX || bb.min.x > maxX) continue;
            if (bb.max.z < minZ || bb.min.z > maxZ) continue;

            if (bb.max.y > top) top = bb.max.y;
        }

        return top;
    }

    /// <summary>
    /// 展开时把渲染贴图改成「和屏幕一样的比例和分辨率」。
    /// 贴图本来是 256×256 的正方形，直接拉到 16:9 的屏幕上会变形、还糊。
    /// </summary>
    private void PrepareRenderTexture()
    {
        if (mapCamera == null) return;

        if (camRT == null)
        {
            camRT = mapCamera.targetTexture;
            if (camRT == null) return;
        }

        // 原始尺寸只记一次：展开过程中如果窗口被改了大小，这里会被再调一次，
        // 不能把「已经改过的尺寸」当成原始尺寸记下来，否则收起时还原不回去
        if (!rtSaved)
        {
            rtWidth = camRT.width;
            rtHeight = camRT.height;
            rtSaved = true;
        }

        int targetW, targetH;
        if (expandRenderTextureSize > 0)
        {
            targetH = Mathf.Clamp(expandRenderTextureSize, 64, 4096);
            float aspect = (Screen.height > 0) ? (float)Screen.width / Screen.height : 1f;
            targetW = Mathf.Clamp(Mathf.RoundToInt(targetH * aspect), 64, 4096);
        }
        else
        {
            // 自动：用屏幕的分辨率，但**必须保持屏幕的宽高比**。
            // （之前是把宽高各自压到 2048，4K 屏上会变成 2048×2048 正方形，
            //   再铺满 16:9 的屏幕就被横向拉长了 —— 表现就是「地图跟着一起被拉伸」。）
            targetW = Mathf.Max(1, Screen.width);
            targetH = Mathf.Max(1, Screen.height);

            const int maxLongSide = 2560;        // 长边最多这么多像素，够清晰又不太吃显存
            int longSide = Mathf.Max(targetW, targetH);
            if (longSide > maxLongSide)
            {
                float k = (float)maxLongSide / longSide;
                targetW = Mathf.Max(1, Mathf.RoundToInt(targetW * k));
                targetH = Mathf.Max(1, Mathf.RoundToInt(targetH * k));
            }
        }

        if (targetW == rtWidth && targetH == rtHeight) return;

        camRT.Release();
        camRT.width = targetW;
        camRT.height = targetH;
        camRT.Create();

        if (logEnabled) Debug.Log("[地图] 贴图临时改成 " + targetW + "x" + targetH);
    }

    private void RestoreRenderTexture()
    {
        if (camRT == null) return;

        if (rtSaved)
        {
            camRT.Release();
            camRT.width = rtWidth;
            camRT.height = rtHeight;
            camRT.Create();
            rtSaved = false;
        }
        camRT = null;
    }

    //=========================================================
    // 进度条（Slider）
    //=========================================================

    private void SetupSlider()
    {
        if (zoomSlider == null) return;

        zoomSlider.minValue = minZoom;
        zoomSlider.maxValue = maxZoom;
        zoomSlider.wholeNumbers = false;
        zoomSlider.value = Mathf.Clamp(zoom, minZoom, maxZoom);

        zoomSlider.onValueChanged.RemoveListener(OnSliderChanged);
        zoomSlider.onValueChanged.AddListener(OnSliderChanged);

        if (zoomSlider.direction != Slider.Direction.BottomToTop)
            Debug.LogWarning("[地图] 进度条 " + zoomSlider.name
                             + " 的 Direction 不是 Bottom To Top，向上拖会变成缩小。");
    }

    private void OnSliderChanged(float value)
    {
        if (syncingSlider) return;
        SetZoom(value);
    }

    private void SyncSliderValue()
    {
        if (zoomSlider == null) return;

        syncingSlider = true;
        zoomSlider.value = Mathf.Clamp(zoom, zoomSlider.minValue, zoomSlider.maxValue);
        syncingSlider = false;
    }

    /// <summary>进度条上面那张图（点一下放大）</summary>
    public void ZoomIn() { SetZoom(zoom + buttonStep); }

    /// <summary>进度条下面那张图（点一下缩小）</summary>
    public void ZoomOut() { SetZoom(zoom - buttonStep); }

    /// <summary>上下两张图身上如果有 Button，这里帮它连上放大/缩小</summary>
    private void WireZoomButtons()
    {
        if (zoomUpImage != null)
        {
            Button b = zoomUpImage.GetComponent<Button>();
            if (b != null)
            {
                b.onClick.RemoveListener(ZoomIn);
                b.onClick.AddListener(ZoomIn);
            }
            else Debug.LogWarning("[地图] " + zoomUpImage.name + " 上没有 Button，点了不会放大。");
        }

        if (zoomDownImage != null)
        {
            Button b = zoomDownImage.GetComponent<Button>();
            if (b != null)
            {
                b.onClick.RemoveListener(ZoomOut);
                b.onClick.AddListener(ZoomOut);
            }
            else Debug.LogWarning("[地图] " + zoomDownImage.name + " 上没有 Button，点了不会缩小。");
        }
    }

    /// <summary>没连引用时，自动在 Canvas 下按名字找进度条（MapZoomBar / MapZoomSlider / MapZoomIn / MapZoomOut）</summary>
    private void AutoFindZoomControls()
    {
        Transform root = (mapCanvas != null) ? mapCanvas.transform : (mapRoot != null ? mapRoot.parent : null);

        if (zoomBarRoot == null && root != null)
            zoomBarRoot = FindDeep(root, new string[] { "mapzoombar", "地图进度条", "地图缩放条" });

        if (zoomBarRoot != null)
        {
            if (zoomSlider == null) zoomSlider = zoomBarRoot.GetComponentInChildren<Slider>(true);
            if (zoomUpImage == null) zoomUpImage = FindDirectImage(zoomBarRoot, new string[] { "mapzoomin", "zoomup", "放大" });
            if (zoomDownImage == null) zoomDownImage = FindDirectImage(zoomBarRoot, new string[] { "mapzoomout", "zoomdown", "缩小" });
        }

        if (zoomBarRoot == null && zoomSlider != null)
            zoomBarRoot = zoomSlider.transform.parent as RectTransform;
    }

    private static RectTransform FindDeep(Transform parent, string[] keys)
    {
        if (parent == null) return null;

        for (int i = 0; i < parent.childCount; i++)
        {
            Transform c = parent.GetChild(i);
            string lower = c.name.ToLower();
            for (int k = 0; k < keys.Length; k++)
            {
                if (lower.Contains(keys[k].ToLower()))
                    return c as RectTransform;
            }
            RectTransform deep = FindDeep(c, keys);
            if (deep != null) return deep;
        }
        return null;
    }

    /// <summary>只在进度条的直接子物体里找图片（避免把 Slider 自带的背景/滑块认成上下按钮）</summary>
    private static Image FindDirectImage(RectTransform bar, string[] keys)
    {
        if (bar == null) return null;

        for (int i = 0; i < bar.childCount; i++)
        {
            Transform c = bar.GetChild(i);
            string lower = c.name.ToLower();
            for (int k = 0; k < keys.Length; k++)
            {
                if (lower.Contains(keys[k].ToLower()))
                    return c.GetComponent<Image>();
            }
        }
        return null;
    }

    private void SetZoomBarVisible(bool visible)
    {
        if (zoomBarRoot != null)
        {
            if (zoomBarRoot.gameObject.activeSelf != visible)
                zoomBarRoot.gameObject.SetActive(visible);
            return;
        }

        if (zoomSlider != null && zoomSlider.gameObject.activeSelf != visible)
            zoomSlider.gameObject.SetActive(visible);
        if (zoomUpImage != null && zoomUpImage.gameObject.activeSelf != visible)
            zoomUpImage.gameObject.SetActive(visible);
        if (zoomDownImage != null && zoomDownImage.gameObject.activeSelf != visible)
            zoomDownImage.gameObject.SetActive(visible);
    }

    /// <summary>展开时把进度条排到地图上面（同层就排到最后，不同 Canvas 就临时提高它的渲染层级）</summary>
    private void BringZoomBarToFront()
    {
        barSnapT.Clear();
        barSnapIndex.Clear();

        if (zoomBarRoot != null) BringToFront(zoomBarRoot);
        else
        {
            if (zoomSlider != null) BringToFront(zoomSlider.transform);
            if (zoomUpImage != null) BringToFront(zoomUpImage.transform);
            if (zoomDownImage != null) BringToFront(zoomDownImage.transform);
        }
    }

    private void RestoreZoomBarOrder(bool restoreSiblings = true)
    {
        if (restoreSiblings)
        {
            ApplyBarSiblingRestore();
        }
        else if (barSnapT.Count > 0)
        {
            // 父物体正在失活 → 同级顺序留到下一帧再补（快照要留着）
            pendingSiblingRestore = true;
        }

        // Canvas 的渲染层级不是「同级顺序」，任何时候都能还原
        if (barOtherCanvasChanged && barOtherCanvas != null)
        {
            barOtherCanvas.overrideSorting = barOtherOldOverride;
            barOtherCanvas.sortingOrder = barOtherOldOrder;
        }
        barOtherCanvas = null;
        barOtherCanvasChanged = false;
    }

    /// <summary>把进度条（以及它的父物体）放回展开前的层级顺序</summary>
    private void ApplyBarSiblingRestore()
    {
        for (int i = 0; i < barSnapT.Count; i++)
        {
            Transform t = barSnapT[i];
            if (t == null || t.parent == null) continue;
            t.SetSiblingIndex(Mathf.Clamp(barSnapIndex[i], 0, t.parent.childCount - 1));
        }
        barSnapT.Clear();
        barSnapIndex.Clear();
    }

    private void BringToFront(Transform t)
    {
        if (t == null) return;

        Canvas c = t.GetComponentInParent<Canvas>();

        // 进度条和地图不在同一个 Canvas：把它的渲染层级临时提到地图之上
        if (c != null && mapCanvas != null && c != mapCanvas)
        {
            if (!barOtherCanvasChanged && c.sortingOrder <= mapCanvas.sortingOrder)
            {
                barOtherCanvas = c;
                barOtherOldOverride = c.overrideSorting;
                barOtherOldOrder = c.sortingOrder;
                barOtherCanvasChanged = true;
                c.overrideSorting = true;
                c.sortingOrder = mapCanvas.sortingOrder + 10;
                Debug.LogWarning("[地图] 进度条在另一个 Canvas（" + c.name
                                 + "）里，已临时把它的 Sorting Order 提到地图之上。");
            }
            return;
        }

        if (t.parent == null) return;
        barSnapT.Add(t);
        barSnapIndex.Add(t.GetSiblingIndex());
        t.SetAsLastSibling();
    }

    //=========================================================
    // 工具
    //=========================================================

    private Vector2 SceneCenter
    {
        get { return new Vector2((xRange.x + xRange.y) * 0.5f, (zRange.x + zRange.y) * 0.5f); }
    }

    private Vector2 SceneSize
    {
        get
        {
            float w = Mathf.Abs(xRange.y - xRange.x);
            float h = Mathf.Abs(zRange.y - zRange.x);

            // 保护：某一轴填成 0（最小值 = 最大值）时相机会缩到几乎看不见，这里补一个合理值
            if (w < 1f) w = (h >= 1f) ? h : 100f;
            if (h < 1f) h = (w >= 1f) ? w : 100f;

            return new Vector2(w, h);
        }
    }

    private void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.localScale = Vector3.one;
    }

    private float TextureAspect()
    {
        if (mapImage == null || mapImage.texture == null) return 1f;
        Texture t = mapImage.texture;
        if (t.height <= 0) return 1f;
        return (float)t.width / t.height;
    }

    private bool IsPointerOnMap(Vector2 screenPos)
    {
        return RectHas(mapRoot, screenPos);
    }

    private bool IsPointerOnZoomBar(Vector2 screenPos)
    {
        if (RectHas(zoomBarRoot, screenPos)) return true;
        if (zoomSlider != null && RectHas(zoomSlider.transform as RectTransform, screenPos)) return true;
        if (zoomUpImage != null && RectHas(zoomUpImage.transform as RectTransform, screenPos)) return true;
        if (zoomDownImage != null && RectHas(zoomDownImage.transform as RectTransform, screenPos)) return true;
        return false;
    }

    private bool RectHas(RectTransform rt, Vector2 screenPos)
    {
        if (rt == null || !rt.gameObject.activeInHierarchy) return false;

        Camera cam = null;
        if (mapCanvas != null && mapCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            cam = mapCanvas.worldCamera;

        return RectTransformUtility.RectangleContainsScreenPoint(rt, screenPos, cam);
    }
}
