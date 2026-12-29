using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Game 场景的 ESC 菜单控制器（挂在 Game 场景任意一个物体上，比如 Bootstrap）。
///
/// 只负责这几件事：
///   1) ESC 开关菜单；在子菜单里按 ESC = 返回主菜单；背包开着时按 ESC = 先关背包；
///   2) 同时只显示一个页面（主菜单 / 子菜单），互相不干扰；
///   3) 把菜单 / 背包的 UI 层级抬高，别被小地图之类的东西挡住；
///   4) F1 立即刷新所有敌人。
///
/// 刻意不管的事（全部由你在场景里控制，脚本一个字节都不碰）：
///   · 菜单、按钮的位置 / 大小 / 透明度；
///   · 图标、菜单背景（自己创建）；
///   · 动画（Game 场景菜单的 Animator 已在场景里禁用；GameStart 是另一份，不受影响）。
/// </summary>
public class GameMenuController : MonoBehaviour
{
    [Header("菜单根物体（Game 场景里的菜单 UI；留空会按下面的名字自动找）")]
    public GameObject menuRoot;
    public string autoFindMenuName = "Overlay Canvas";

    [Header("菜单主体（挂 MainMenuUI 的那个物体；留空会自动在菜单里找）")]
    public MainMenuUI mainMenuUI;

    [Header("按键 / 暂停")]
    public bool escapeTogglesMenu = true;
    [Tooltip("菜单打开时把游戏暂停（Time.timeScale = 0）")]
    public bool pauseGameWhenOpen = true;
    [Tooltip("在菜单里打开了背包这类的窗口时，自动把菜单收起来")]
    public bool closeMenuWhenOpeningBag = true;

    [Header("UI 层级（防止被小地图之类挡住）")]
    [Tooltip("菜单 Canvas 的 Sorting Order（0 = 不修改）")]
    public int menuSortingOrder = 100;
    [Tooltip("背包 Canvas 的 Sorting Order（0 = 不修改）；要比菜单大，背包才会盖在菜单上面")]
    public int bagSortingOrder = 120;

    [Header("F1 立即刷新所有敌人")]
    public bool f1RefreshEnemies = true;

    private bool isOpen;
    private readonly List<MonoBehaviour> pages = new List<MonoBehaviour>();
    private readonly Dictionary<MonoBehaviour, bool> lastPageActive = new Dictionary<MonoBehaviour, bool>();
    private Canvas raisedBagCanvas;      // 已经抬高过层级的背包 Canvas

    public bool IsOpen { get { return isOpen; } }

    //=========================================================
    // 生命周期
    //=========================================================

    void Awake()
    {
        FindMenuRoot();
    }

    void Start()
    {
        FindMenuRoot();

        if (menuRoot != null) menuRoot.SetActive(false);
        else Debug.LogWarning("[ESC菜单] 没找到菜单根物体：把菜单拖到 Menu Root，或让它的名字叫 " + autoFindMenuName);

        FixMenuCanvas();
        RaiseBagCanvas();
        CachePages();
    }

    void Update()
    {
        EnsureBagCanvasRaised();   // 背包是运行时才创建的，等它出来再把层级抬高

        // 状态自检：内部记着「菜单开着」，但物体其实被别处关掉了 → 自动纠正，
        // 否则会出现「按 Esc / 点 esc 按钮都打不开菜单」（Toggle 以为该关，结果什么都不显示）
        if (isOpen && (menuRoot == null || !menuRoot.activeSelf))
        {
            Debug.LogWarning("[ESC菜单] 检测到菜单状态不同步（isOpen=true 但菜单物体是关的），已自动纠正。");
            isOpen = false;
            if (UIManager.Instance != null) UIManager.Instance.CloseUI();
        }

        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (kb.escapeKey.wasPressedThisFrame) HandleEscape();

        if (f1RefreshEnemies && kb.f1Key.wasPressedThisFrame && EnemyRespawnManager.Instance != null)
            EnemyRespawnManager.Instance.ForceRefreshAll();

        EnforceSinglePage();

        // 在菜单里打开了背包 → 收起菜单（只收菜单，不动光标状态，否则背包点不了）
        if (isOpen && closeMenuWhenOpeningBag && BagWnd.IsOpen) HideMenuKeepUIState();
    }

    //=========================================================
    // 开关菜单
    //=========================================================

    public void Toggle()
    {
        // 以「菜单物体到底显示没有」为准，避免状态卡住导致点了没反应
        bool reallyOpen = isOpen && menuRoot != null && menuRoot.activeSelf;

        if (reallyOpen) Close();
        else Open();
    }

    public void Open()
    {
        if (menuRoot == null)
        {
            FindMenuRoot();
            if (menuRoot == null)
            {
                Debug.LogWarning("[ESC菜单] 找不到菜单根物体，打不开菜单。检查：菜单根物体名字是不是「"
                                 + autoFindMenuName + "」，或者把它拖到 Menu Root 字段。");
                return;
            }
        }

        if (isOpen && menuRoot.activeSelf) return;      // 已经开着

        isOpen = true;
        menuRoot.SetActive(true);

        if (mainMenuUI == null) mainMenuUI = menuRoot.GetComponentInChildren<MainMenuUI>(true);
        if (mainMenuUI != null)
        {
            mainMenuUI.Enter();
            // 提到同层最上面，避免标题/装饰元素压在按钮上把点击吃掉
            mainMenuUI.transform.SetAsLastSibling();
        }

        MakeDecorationsClickThrough();
        CachePages();
        HideOtherPages(mainMenuUI);

        if (pauseGameWhenOpen) Time.timeScale = 0f;
        if (UIManager.Instance != null) UIManager.Instance.OpenUI();   // 光标可见 + 屏蔽玩家输入
    }

    public void Close()
    {
        if (!isOpen) return;

        isOpen = false;
        if (menuRoot != null) menuRoot.SetActive(false);

        if (pauseGameWhenOpen) Time.timeScale = 1f;
        if (UIManager.Instance != null) UIManager.Instance.CloseUI();
    }

    /// <summary>
    /// 只把菜单收起来，不动 UIManager 的光标/输入计数。
    /// 用在“菜单里打开了背包”这种场合 —— 窗口自己会管光标，菜单不该插一脚。
    /// </summary>
    private void HideMenuKeepUIState()
    {
        isOpen = false;
        if (menuRoot != null) menuRoot.SetActive(false);
        if (pauseGameWhenOpen) Time.timeScale = 1f;
    }

    private void FindMenuRoot()
    {
        if (menuRoot != null) return;
        if (string.IsNullOrEmpty(autoFindMenuName)) return;

        GameObject found = GameObject.Find(autoFindMenuName);

        // ⚠ GameObject.Find 只找「激活」的物体。菜单根本来就是「关着」的状态
        //    （GameMenuController 关闭菜单时会把它 SetActive(false)），
        //    如果场景里保存的就是失活状态，Find 会直接找不到 → 菜单永远打不开。
        //    所以这里兜底在「包括失活」的对象里按名字找。
        if (found == null)
        {
            Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < canvases.Length; i++)
            {
                if (canvases[i] != null && canvases[i].gameObject.name == autoFindMenuName)
                {
                    found = canvases[i].gameObject;
                    Debug.Log("[ESC菜单] 菜单根「" + autoFindMenuName + "」当前是失活的，已在失活对象里找到它。");
                    break;
                }
            }
        }

        // 再兜底：直接找主菜单页面，用它的 Canvas 当菜单根
        if (found == null)
        {
            MainMenuUI menu = FindAnyObjectByType<MainMenuUI>(FindObjectsInactive.Include);
            if (menu != null)
            {
                Canvas c = menu.GetComponentInParent<Canvas>(true);
                found = (c != null) ? c.gameObject : menu.gameObject;
                Debug.Log("[ESC菜单] 没找到叫「" + autoFindMenuName + "」的物体，改用主菜单页面所在的 Canvas 作为菜单根。");
            }
        }

        if (found != null) menuRoot = found;
    }

    //=========================================================
    // ESC：关背包 / 返回上一页 / 关闭菜单
    //=========================================================

    private void HandleEscape()
    {
        if (!escapeTogglesMenu) return;

        // 这一帧的 ESC 已经被角色面板自己用掉了 → 别再往下处理（否则一次 ESC 会退两层）
        if (CharacterPanelUI.EscapeConsumedThisFrame) return;

        // 大地图展开着 → 这次的 ESC 先关地图
        // （地图自己也会处理 ESC，这里主要防「两个脚本抢同一次按键」，出现一次 ESC 关地图 + 开菜单）
        if (MapZoomPan.EscapeConsumedThisFrame) return;

        // 地图真的开着就先关地图（用「物体到底显示没有」来判断，别被残留状态骗了）
        if (MapZoomPan.AnyExpanded && MapZoomPan.Current != null)
        {
            MapZoomPan.Current.Collapse();
            return;
        }

        // 角色面板开着时：ESC 先关面板
        CharacterPanelUI panel = CharacterPanelUI.Instance;
        if (panel != null && panel.IsOpen)
        {
            panel.HandleEscapeBack();   // 面板内部先分层返回：装备信息 → 装备列表 → 全屏属性 → 关面板
            return;
        }

        // 背包开着 → ESC 先关背包
        WndManager wnd = WndManager.Instance;
        if (wnd != null && wnd.IsInitialized)
        {
            BagWnd bag = wnd.GetWnd<BagWnd>();
            if (bag != null && bag.SelfTransform != null && bag.SelfTransform.gameObject.activeSelf)
            {
                bag.Close();
                return;
            }
        }

        if (!isOpen) { Open(); return; }

        MonoBehaviour sub = FindActiveSubPage();
        if (sub == null) Close();       // 当前在主菜单 → 关闭整个菜单
        else BackToMain(sub);           // 当前在子菜单 → 返回上一页
    }

    /// <summary>当前正在显示的子菜单页面（不是主菜单的那个），没有就返回 null</summary>
    private MonoBehaviour FindActiveSubPage()
    {
        CachePages();

        for (int i = 0; i < pages.Count; i++)
        {
            MonoBehaviour p = pages[i];
            if (p == null) continue;
            if (mainMenuUI != null && p.gameObject == mainMenuUI.gameObject) continue;
            if (p.gameObject.activeSelf) return p;
        }
        return null;
    }

    /// <summary>子菜单 → 退回主菜单（不管这个子菜单有没有“退出”按钮，ESC 都回上一页）</summary>
    private void BackToMain(MonoBehaviour subPage)
    {
        if (subPage == null) return;

        IUI page = subPage as IUI;
        MainMenuUI main = mainMenuUI;

        if (page != null)
        {
            page.Exit(() => { if (main != null) main.Enter(); });
        }
        else
        {
            subPage.gameObject.SetActive(false);
            if (main != null) main.Enter();
        }
    }

    //=========================================================
    // 同时只显示一个页面
    //=========================================================

    private void CachePages()
    {
        if (menuRoot == null || pages.Count > 0) return;

        MonoBehaviour[] all = menuRoot.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] is IUI) pages.Add(all[i]);
        }
    }

    /// <summary>新页面被打开时，把其它页面关掉</summary>
    private void EnforceSinglePage()
    {
        if (!isOpen || pages.Count == 0) return;

        MonoBehaviour keep = null;
        int activeCount = 0;

        for (int i = 0; i < pages.Count; i++)
        {
            MonoBehaviour p = pages[i];
            if (p == null) continue;

            bool active = p.gameObject.activeSelf;
            bool was = lastPageActive.ContainsKey(p) && lastPageActive[p];

            if (active)
            {
                activeCount++;
                if (!was) keep = p;      // 这一帧刚被打开的页面
            }
            lastPageActive[p] = active;
        }

        if (activeCount <= 1 || keep == null) return;

        for (int i = 0; i < pages.Count; i++)
        {
            MonoBehaviour p = pages[i];
            if (p == null || p == keep) continue;
            if (p.gameObject.activeSelf) p.gameObject.SetActive(false);
        }
    }

    /// <summary>把除 keep 以外的页面全部关掉（打开菜单时用，保证只剩主菜单）</summary>
    private void HideOtherPages(MonoBehaviour keep)
    {
        for (int i = 0; i < pages.Count; i++)
        {
            MonoBehaviour p = pages[i];
            if (p == null || p == keep) continue;
            if (p.gameObject.activeSelf) p.gameObject.SetActive(false);
        }
    }

    //=========================================================
    // 点击不被装饰元素吃掉
    //=========================================================

    /// <summary>
    /// 菜单里除了按钮以外的图片/文字（标题、分割线、装饰图……）都不该接收点击，
    /// 关掉它们的 Raycast Target，避免压在按钮上把点击吃掉。
    /// </summary>
    private void MakeDecorationsClickThrough()
    {
        if (mainMenuUI == null) return;

        Graphic[] graphics = mainMenuUI.GetComponentsInChildren<Graphic>(true);
        for (int i = 0; i < graphics.Length; i++)
        {
            Graphic g = graphics[i];
            if (g == null) continue;

            // 按钮自己、以及按钮内部的图片/文字保持原样
            if (g.GetComponentInParent<Button>() != null) continue;

            g.raycastTarget = false;
        }
    }

    //=========================================================
    // UI 层级
    //=========================================================

    /// <summary>把菜单 Canvas 的排序抬高（不被小地图之类的挡住）</summary>
    private void FixMenuCanvas()
    {
        if (menuRoot == null) return;

        Canvas canvas = menuRoot.GetComponent<Canvas>();
        if (canvas == null) canvas = menuRoot.GetComponentInParent<Canvas>();
        if (canvas == null) return;

        if (menuSortingOrder != 0 && canvas.sortingOrder != menuSortingOrder)
            canvas.sortingOrder = menuSortingOrder;
    }

    /// <summary>背包窗口也别被左上角的小地图压住</summary>
    private void RaiseBagCanvas()
    {
        if (bagSortingOrder == 0) return;

        GameObject bag = GameObject.Find("Bag");
        if (bag == null) return;

        Canvas c = bag.GetComponent<Canvas>();
        if (c == null) c = bag.GetComponentInChildren<Canvas>(true);
        if (c == null) return;

        if (c.sortingOrder < bagSortingOrder) c.sortingOrder = bagSortingOrder;
    }

    /// <summary>
    /// 背包窗口是运行时才创建的（而且挂在一个普通 Canvas 下面，自己不是 Canvas），
    /// 所以 Start 时那次 RaiseBagCanvas 抓不到它。这里每帧轻轻检查一下：
    /// 一旦背包出现，就把「它真正所在的那个 Canvas」的层级抬高。
    /// </summary>
    private void EnsureBagCanvasRaised()
    {
        if (bagSortingOrder == 0) return;

        WndManager wnd = WndManager.Instance;
        if (wnd == null || !wnd.IsInitialized) return;

        BagWnd bag = wnd.GetWnd<BagWnd>();
        if (bag == null || bag.SelfTransform == null) return;

        Canvas c = bag.SelfTransform.GetComponentInParent<Canvas>();
        if (c == null || c == raisedBagCanvas) return;

        if (c.sortingOrder < bagSortingOrder) c.sortingOrder = bagSortingOrder;
        raisedBagCanvas = c;
    }
}
