using UnityEngine;
using UnityEngine.InputSystem;

public class GameManager : SingleMono<GameManager>
{
    public EnemyBase enemyModol;
    public PlayerModol playerModol;

    [Tooltip("游戏场景里背包窗口的缩放（GameStart 用的是 GameStartBootstrap 上的 Bag Scale）")]
    public float bagScale = 0.5f;

    [Header("背包窗口挂到哪个 Canvas 下")]
    [Tooltip("留空会自动找：优先「名字里带 bag 且真的有 Canvas 组件」的对象，其次 Overlay Canvas。\n" +
             "⚠ 千万别指到 esc/f1/bag 那三个常驻按钮上——它们和背包窗口的父 Canvas 同名，" +
             "挂错的话背包的位置和大小都会跑偏")]
    public Transform bagParentCanvas;

    void Start()
    {
        Time.timeScale = 1f;   // 从主菜单（可能暂停过）切进来时复位

        // ★ 把所有「固定像素」的屏幕画布切成「按屏幕缩放」：
        //   原来它们的位置/大小都是写死的像素值，而整套 HUD 是按 3840×2160 摆的，
        //   所以在别的分辨率上血条、缩放条这些会跑出屏幕 / 比例不对。
        HudScaleFixer.ApplyAll(true);

        Transform canvasPos = ResolveBagCanvas();
        WndManager.Instance.Initial(canvasPos);
        WndManager.Instance.SetWndScale(bagScale);   // 不加这句背包在游戏场景里会按 1 倍显示（特别大）
        DateManager.Instance.Initial();

        // 保险：进入游戏场景时再读一次存档（SaveManager 也会在场景加载后自动读，重复读是无害的）。
        // ⚠ 必须放在 DateManager.Initial() 之后，否则读档时物品表还没加载，背包会刷不出来。
        if (SaveManager.Instance != null) SaveManager.Instance.LoadGame();
    }

    /// <summary>
    /// 背包窗口要挂在哪个 Canvas 下面。
    ///
    /// 原来这里写的是 GameObject.Find("Bag")：场景里有个**同名的常驻按钮**（名字就叫 bag），
    /// Find 抓到的是那个按钮，于是背包窗口被挂到按钮下面 —— 表现就是「Game 场景里背包位置/大小不对」。
    /// 现在只认**真的有 Canvas 组件**的对象，找不到就退回 Overlay Canvas（和 GameStart 保持一致）。
    /// </summary>
    private Transform ResolveBagCanvas()
    {
        if (bagParentCanvas != null) return bagParentCanvas;

        // 菜单根物体：GameMenuController 在菜单关闭时会把它 SetActive(false)，
        // 挂到它下面的东西会跟着一起失活 —— 背包挂上去就会「打不开」
        GameObject menuRoot = null;
        GameMenuController menu = FindAnyObjectByType<GameMenuController>(FindObjectsInactive.Include);
        if (menu != null) menuRoot = menu.menuRoot;

        Canvas[] all = FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        // 1) 名字里带 bag 的「真 Canvas」
        for (int i = 0; i < all.Length; i++)
        {
            if (!UsableBagCanvas(all[i], menuRoot)) continue;
            if (all[i].gameObject.name.ToLower().Contains("bag"))
            {
                Debug.Log("[背包] 背包窗口挂到 Canvas：" + all[i].gameObject.name);
                return all[i].transform;
            }
        }

        // 2) 三个常驻按钮（esc / f1 / bag）所在的那个 Canvas：
        //    它一定是常开的、屏幕空间，缩放设置也和 GameStart 的 Overlay Canvas 一样
        QuickAccessButtons quick = FindAnyObjectByType<QuickAccessButtons>(FindObjectsInactive.Include);
        if (quick != null)
        {
            Transform t = FirstButtonTransform(quick);
            if (t != null)
            {
                Canvas c = t.GetComponentInParent<Canvas>();
                if (UsableBagCanvas(c, menuRoot))
                {
                    Debug.Log("[背包] 背包窗口挂到 Canvas：" + c.gameObject.name + "（三个常驻按钮所在的那个）");
                    return c.transform;
                }
            }
        }

        // 3) 和 GameStart 一样的 Overlay Canvas（前提是它不是菜单根、也不是关闭状态）
        for (int i = 0; i < all.Length; i++)
        {
            if (!UsableBagCanvas(all[i], menuRoot)) continue;
            if (all[i].gameObject.name == "Overlay Canvas")
            {
                Debug.Log("[背包] 背包窗口挂到 Canvas：Overlay Canvas");
                return all[i].transform;
            }
        }

        // 4) 兜底：任意一个激活中的屏幕空间 Canvas（排除菜单根）
        for (int i = 0; i < all.Length; i++)
        {
            if (!UsableBagCanvas(all[i], menuRoot)) continue;
            Debug.Log("[背包] 背包窗口挂到 Canvas：" + all[i].gameObject.name + "（兜底选择）");
            return all[i].transform;
        }

        Debug.LogWarning("[背包] 没找到能挂背包窗口的 Canvas。可以在 GameManager 的 Bag Parent Canvas 上手动指定一个。");
        return null;
    }

    /// <summary>这个 Canvas 能不能挂背包：屏幕空间 + 当前激活 + 不是会被关掉的菜单根</summary>
    private bool UsableBagCanvas(Canvas c, GameObject menuRoot)
    {
        if (c == null) return false;
        if (c.renderMode == RenderMode.WorldSpace) return false;
        if (!c.gameObject.activeInHierarchy) return false;
        if (menuRoot != null && c.gameObject == menuRoot) return false;
        return true;
    }

    private Transform FirstButtonTransform(QuickAccessButtons quick)
    {
        if (quick == null) return null;
        if (quick.escButton != null) return quick.escButton.transform;
        if (quick.f1Button != null) return quick.f1Button.transform;
        if (quick.bagButton != null) return quick.bagButton.transform;
        return null;
    }

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.bKey.wasPressedThisFrame)
        {
            ToggleBag();
        }
    }

    /// <summary>开关背包（B 键和常驻按钮都会调它）</summary>
    public void ToggleBag()
    {
        BagWnd bag = WndManager.Instance.GetWnd<BagWnd>();

        if (bag == null)
        {
            WndManager.Instance.OpenWnd<BagWnd>();
            return;
        }

        if (bag.IsActive)
        {
            bag.Close();
        }
        else
        {
            bag.Open();
        }
    }
}
