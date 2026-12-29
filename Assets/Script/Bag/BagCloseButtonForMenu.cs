using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 主菜单（GameStart）专用的背包关闭按钮。
///
/// 为什么要单独写一个脚本：
///   GameStart 和 Game 两个场景共用同一个 BagWnd 预制体，只要改预制体，两个场景都会多出按钮。
///   所以这里不碰预制体，改成“只在 GameStart 场景里生效”的运行时按钮。
///
/// 行为：
///   1. 平时隐藏（不显示、点不到），只有背包打开时才出现；
///   2. 出现时自动贴到背包窗口的右上角，窗口关了又自动隐藏；
///   3. 点击 = 关闭背包。
///
/// 用法（两种，任选其一）：
///   A. 什么都不用做 —— 运行 GameStart 时会自动创建一个按钮（先用这个看效果）；
///   B. 想自定义外观 —— 在 GameStart 场景的 UI 里新建一个 Button，
///      把本脚本挂在它“父物体”上（或直接挂在 Button 上），再把自己的 Button 拖到 button 字段。
///      注意：挂父物体上时按钮会真正失活；挂在 Button 自身上时会改用 CanvasGroup 隐藏（效果一样，见代码注释）。
/// </summary>
[DisallowMultipleComponent]
public class BagCloseButtonForMenu : MonoBehaviour
{
    //========================= Inspector =========================

    [Header("生效场景（必须和 Build Settings 里的场景文件名一致）")]
    public string[] onlyInScenes = new string[] { "GameStart" };

    [Header("关闭按钮（留空 = 运行时自动创建）")]
    public Button button;

    [Header("贴住背包窗口右上角（取消勾选 = 完全用你在场景里摆的位置和大小）")]
    public bool followBagWindow = true;

    [Header("偏移：相对背包窗口右上角（x 为负 = 向左，y 为负 = 向下）")]
    public Vector2 offset = new Vector2(-24f, -24f);

    [Header("按钮尺寸（和背包窗口内部控件同一套单位）：留 (0,0) = 用按钮自己的宽高")]
    public Vector2 size = Vector2.zero;

    [Header("自动创建时：外观（手动放按钮时以场景里的设置为准）")]
    public Sprite icon;                       // 有图就用图，没图用纯色底 + 文字
    public string label = "×";
    public Color backgroundColor = new Color(0.10f, 0.10f, 0.10f, 0.85f);
    public Color labelColor = Color.white;
    public int labelFontSize = 60;

    [Header("跟随窗口缩放（背包窗口整体被放大/缩小时按钮跟着一起变）")]
    public bool matchWindowScale = true;

    [Header("关闭背包后要恢复显示的菜单（留空 = 自动用 MainMenuUI）")]
    public MainMenuUI menuToRestore;

    [Header("关闭背包后恢复鼠标（主菜单要点按钮，必须可见）")]
    public bool restoreCursor = true;

    /// <summary>
    /// 没在场景里手动挂过本脚本时，允许自动创建一个关闭按钮。
    /// 想完全手动控制就把它改成 false（或者在场景里手动挂一个，自动创建会自动让路）。
    /// </summary>
    public static bool autoBoot = true;

    /// <summary>自动创建时，哪些场景需要这个按钮</summary>
    private static readonly string[] bootstrapScenes = new string[] { "GameStart" };

    //========================= 内部字段 =========================

    private static BagCloseButtonForMenu instance;

    private RectTransform rt;
    private CanvasGroup canvasGroup;
    private bool hideByCanvasGroup;          // 脚本挂在按钮本身上时，不能失活自己，改用 CanvasGroup
    private Graphic[] graphics;
    private bool[] graphicsEnabled;

    private Transform originalParent;
    private int originalSibling;
    private Vector3 originalLocalScale;
    private Vector2 originalAnchorMin, originalAnchorMax, originalPivot, originalAnchoredPosition, originalSizeDelta;

    private int visibleState = -1;           // -1 还没设置过，0 隐藏，1 显示
    private bool lastBagOpen;                // 上一帧背包是不是开着的（用来发现“背包刚被关掉”）
    private bool attachedToWindow;           // 现在是不是被脚本挪到窗口边上去了

    //========================= 生命周期 =========================

    void Awake()
    {
        // 防止场景里同时存在两个关闭按钮
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;

        if (button == null) button = GetComponentInChildren<Button>(true);
        if (button == null) button = CreateRuntimeButton();
        if (button == null) return;

        rt = button.transform as RectTransform;

        // 脚本就挂在按钮自己身上时不能用 SetActive(false)，否则本脚本的 Update 不再执行，
        // 就永远检测不到背包被打开了 —— 这种情况用 CanvasGroup 隐藏。
        hideByCanvasGroup = (button.gameObject == gameObject);
        if (hideByCanvasGroup)
        {
            canvasGroup = button.GetComponent<CanvasGroup>();
            if (canvasGroup == null) canvasGroup = button.gameObject.AddComponent<CanvasGroup>();
        }

        CacheGraphics();
        CacheOriginalState();
        RegisterClick();
        SetVisible(false);                    // 平时不显示
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    void Update()
    {
        Refresh();
    }

    //========================= 主逻辑 =========================

    private void Refresh()
    {
        if (button == null) return;

        if (!SceneAllowed())                  // 别的场景（比如 Game）一律不显示
        {
            SetVisible(false);
            return;
        }

        BagWnd bag = GetBag();
        bool bagOpen = bag != null
                       && bag.SelfTransform != null
                       && bag.SelfTransform.gameObject.activeInHierarchy;

        if (!bagOpen)
        {
            // 背包刚被关掉（不管点的是不是这个按钮）→ 把主菜单显示回来
            if (lastBagOpen) RestoreMenu();
            lastBagOpen = false;
            SetVisible(false);
            return;
        }

        lastBagOpen = true;

        if (followBagWindow)
        {
            FollowBagWindow(bag.SelfTransform);
        }
        else
        {
            DetachFromWindow();               // 不跟随窗口：位置/大小完全听你在场景里的
            BringToFrontInCanvas(bag.SelfTransform);
        }
        SetVisible(true);
    }

    /// <summary>把按钮贴到背包窗口的右上角</summary>
    private void FollowBagWindow(Transform window)
    {
        RectTransform winRT = window as RectTransform;
        if (winRT == null || rt == null) return;

        // 挪到和背包窗口同一个 Canvas 下：坐标系、缩放、渲染层级才对得上
        Canvas canvas = window.GetComponentInParent<Canvas>();
        if (canvas != null && rt.parent != canvas.transform)
        {
            rt.SetParent(canvas.transform, false);
        }
        rt.SetAsLastSibling();                // 画在背包窗口上面，不会被挡住

        // 窗口右上角是 (rect.xMax, rect.yMax)，内缩 offset 后就是按钮右上角该在的位置
        Vector3 world = winRT.TransformPoint(new Vector3(winRT.rect.xMax + offset.x,
                                                         winRT.rect.yMax + offset.y,
                                                         0f));

        rt.pivot = new Vector2(1f, 1f);       // 轴心 = 右上角
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        // 只有填了非 0 的 Size 才覆盖宽高；默认保持按钮自己的尺寸
        // （手动放在场景里的按钮 = 你在场景里设的宽高，图片/颜色也都保留）
        if (size != Vector2.zero) rt.sizeDelta = size;
        rt.position = world;
        rt.localScale = matchWindowScale ? winRT.localScale : Vector3.one;
        attachedToWindow = true;
    }

    /// <summary>不贴窗口了：把按钮放回你在场景里摆的位置（只还原一次）</summary>
    private void DetachFromWindow()
    {
        if (!attachedToWindow) return;
        attachedToWindow = false;
        RestoreOriginalState();
    }

    /// <summary>
    /// 不跟随窗口时，尽量让按钮画在背包窗口上面（只有按钮和窗口在同一个 Canvas 下时才有效）
    /// </summary>
    private void BringToFrontInCanvas(Transform window)
    {
        if (rt == null || rt.parent == null) return;

        Canvas canvas = window.GetComponentInParent<Canvas>();
        if (canvas == null || rt.parent != canvas.transform) return;

        if (rt.GetSiblingIndex() != rt.parent.childCount - 1) rt.SetAsLastSibling();
    }

    private void SetVisible(bool value)
    {
        int state = value ? 1 : 0;
        if (visibleState == state) return;    // 状态没变就不用重复设置
        visibleState = state;

        if (button == null) return;

        // 图形 + 点击一起开关
        button.enabled = value;
        if (graphics != null)
        {
            for (int i = 0; i < graphics.Length; i++)
            {
                if (graphics[i] == null) continue;
                graphics[i].enabled = value && (graphicsEnabled == null || graphicsEnabled[i]);
            }
        }

        if (hideByCanvasGroup)
        {
            if (canvasGroup != null)
            {
                canvasGroup.alpha = value ? 1f : 0f;
                canvasGroup.interactable = value;
                canvasGroup.blocksRaycasts = value;
            }
            return;                           // 物体保持激活，脚本才能继续检测背包开关
        }

        if (button.gameObject.activeSelf != value)
            button.gameObject.SetActive(value);

        if (!value) DetachFromWindow();        // 隐藏时放回原来的位置
    }

    //========================= 工具 =========================

    private BagWnd GetBag()
    {
        WndManager wnd = WndManager.Instance;
        if (wnd == null || !wnd.IsInitialized) return null;   // 还没 Initial 过就先不管
        return wnd.GetWnd<BagWnd>();
    }

    private bool SceneAllowed()
    {
        if (onlyInScenes == null || onlyInScenes.Length == 0) return true;

        string sceneName = SceneManager.GetActiveScene().name;
        for (int i = 0; i < onlyInScenes.Length; i++)
        {
            if (!string.IsNullOrEmpty(onlyInScenes[i]) && onlyInScenes[i] == sceneName) return true;
        }
        return false;
    }

    private void OnClick()
    {
        BagWnd bag = GetBag();
        if (bag != null && bag.SelfTransform != null && bag.SelfTransform.gameObject.activeSelf)
        {
            bag.Close();                      // 关闭背包 → 下一帧按钮自动隐藏 + 主菜单自动回来
        }
        else
        {
            RestoreMenu();
            SetVisible(false);
        }
    }

    /// <summary>
    /// 打开背包时 MainMenuUI.Exit() 把整个主菜单失活了，
    /// 所以关闭背包时要把菜单 Enter() 回来，不然菜单不会自己出现。
    /// </summary>
    private void RestoreMenu()
    {
        MainMenuUI menu = menuToRestore != null ? menuToRestore : MainMenuUI.Instance;

        if (menu != null && !menu.gameObject.activeSelf)
        {
            menu.Enter();                     // SetActive(true) + 播放 FadeIn
        }

        // 关背包时 UIManager.CloseUI() 会把鼠标锁住并隐藏，主菜单需要鼠标，这里恢复回来
        if (restoreCursor)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void RegisterClick()
    {
        if (button == null) return;
        button.onClick.RemoveListener(OnClick);
        button.onClick.AddListener(OnClick);
    }

    private void CacheGraphics()
    {
        graphics = button.GetComponentsInChildren<Graphic>(true);
        graphicsEnabled = new bool[graphics.Length];
        for (int i = 0; i < graphics.Length; i++)
            graphicsEnabled[i] = graphics[i] != null && graphics[i].enabled;
    }

    private void CacheOriginalState()
    {
        if (button == null) return;

        originalParent = button.transform.parent;
        originalSibling = button.transform.GetSiblingIndex();
        originalLocalScale = button.transform.localScale;

        if (rt != null)
        {
            originalAnchorMin = rt.anchorMin;
            originalAnchorMax = rt.anchorMax;
            originalPivot = rt.pivot;
            originalAnchoredPosition = rt.anchoredPosition;
            originalSizeDelta = rt.sizeDelta;
        }
    }

    private void RestoreOriginalState()
    {
        if (button == null) return;

        if (originalParent != null && button.transform.parent != originalParent)
            button.transform.SetParent(originalParent, false);

        if (rt != null)
        {
            rt.anchorMin = originalAnchorMin;
            rt.anchorMax = originalAnchorMax;
            rt.pivot = originalPivot;
            rt.sizeDelta = originalSizeDelta;
            rt.anchoredPosition = originalAnchoredPosition;
        }
        button.transform.localScale = originalLocalScale;

        if (originalParent != null && originalParent.childCount > 0)
        {
            int idx = Mathf.Clamp(originalSibling, 0, originalParent.childCount - 1);
            button.transform.SetSiblingIndex(idx);
        }
    }

    //========================= 自动创建按钮 =========================

    private Button CreateRuntimeButton()
    {
        GameObject go = new GameObject("BtnCloseBag", typeof(RectTransform));
        go.transform.SetParent(transform, false);

        Image img = go.AddComponent<Image>();
        img.raycastTarget = true;

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = img;

        if (icon != null)
        {
            // 有图片就直接用图片当按钮，不改比例
            img.sprite = icon;
            img.color = Color.white;
            img.preserveAspect = true;
        }
        else
        {
            img.color = backgroundColor;

            GameObject labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(go.transform, false);
            RectTransform labelRT = (RectTransform)labelGo.transform;
            labelRT.anchorMin = Vector2.zero;
            labelRT.anchorMax = Vector2.one;
            labelRT.offsetMin = Vector2.zero;
            labelRT.offsetMax = Vector2.zero;

            Text txt = labelGo.AddComponent<Text>();
            txt.text = label;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = labelColor;
            txt.fontSize = labelFontSize;
            txt.font = GetDefaultFont();
            txt.raycastTarget = false;
        }

        return btn;
    }

    private static Font GetDefaultFont()
    {
        Font f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (f != null) return f;
        try { f = Resources.GetBuiltinResource<Font>("Arial.ttf"); }
        catch { f = null; }
        return f;
    }

    //========================= 自动运行 =========================

    /// <summary>
    /// 场景里没有手动挂本脚本时，在 GameStart 场景自动创建一个，
    /// 这样不改预制体、也不用手动摆 UI 就能用。
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBoot()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!autoBoot) return;

        bool need = false;
        for (int i = 0; i < bootstrapScenes.Length; i++)
        {
            if (bootstrapScenes[i] == scene.name) { need = true; break; }
        }
        if (!need) return;

        // 场景里已经手动挂了就用那个，别重复创建
        BagCloseButtonForMenu[] exists =
            Object.FindObjectsByType<BagCloseButtonForMenu>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (exists != null && exists.Length > 0) return;

        GameObject go = new GameObject("BagCloseButton(自动创建)");
        go.AddComponent<BagCloseButtonForMenu>();
    }
}
