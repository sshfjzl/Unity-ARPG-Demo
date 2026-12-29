using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 游戏页面的三个常驻按钮：esc（菜单）/ f1（刷新敌人）/ bag（背包）。
///
/// 按住 Alt：显示鼠标 → 可以用鼠标点这三个按钮；同时游戏内的鼠标操作全部失效
/// （左键攻击 / 右键 / 移动鼠标转视角 / 移动输入）。
/// 松开 Alt：恢复锁定视角（如果菜单、背包、角色面板还开着，则保持鼠标可见）。
/// 不按 Alt 时：按钮照常显示，但点不动、也不吃点击（避免「点按钮的同时还触发攻击」）。
/// 点了任意一个按钮：三个一起隐藏（松开 Alt 再显示回来）；有菜单/背包/角色面板/大地图打开时也隐藏。
///
/// 用法：把场景里那三个按钮拖到下面字段（留空会按名字 esc / f1 / bag 自动找）。
/// </summary>
[DisallowMultipleComponent]
public class QuickAccessButtons : MonoBehaviour
{
    [Header("三个常驻按钮（留空会按名字自动找：esc / f1 / bag）")]
    public Button escButton;
    public Button f1Button;
    public Button bagButton;

    [Header("按住它显示鼠标并屏蔽游戏内操作")]
    public Key holdKey = Key.LeftAlt;
    public Key holdKey2 = Key.RightAlt;

    [Header("打开时把按钮排到同 Canvas 的最底层（这样菜单打开时会盖住它们）")]
    public bool sendToBackOnStart = true;

    [Tooltip("找不到按钮时打日志")]
    public bool logEnabled = true;

    [Header("被窗口盖住时")]
    [Tooltip("有菜单 / 背包 / 角色面板 / 大地图打开时，把这三个按钮藏起来。\n" +
             "它们所在的 Canvas 永远画在其他页面上面（Overlay 比 Screen Space - Camera 后画），" +
             "不藏的话就会压住菜单页面")]
    public bool hideWhenWindowOpen = true;

    [Tooltip("点了任意一个按钮后，三个一起隐藏（松开 Alt 后、并且没有窗口打开时再显示回来）")]
    public bool hideAllAfterClick = true;

    private bool altHeld;
    private bool buttonsHidden;
    private bool hiddenByClick;          // 刚点过其中一个按钮 → 三个先全藏起来
    private Graphic[][] buttonGraphics = new Graphic[3][];

    void Start()
    {
        if (escButton == null) escButton = FindButton("esc");
        if (f1Button == null) f1Button = FindButton("f1");
        if (bagButton == null) bagButton = FindButton("bag");

        Bind(escButton, OnEscClicked);
        Bind(f1Button, OnF1Clicked);
        Bind(bagButton, OnBagClicked);

        if (sendToBackOnStart)
        {
            SendToBack(escButton);
            SendToBack(f1Button);
            SendToBack(bagButton);
        }

        // 诊断：按钮如果还被放在菜单下面，菜单一关它就会跟着消失（不会常驻）
        WarnIfNotPersistent(escButton);
        WarnIfNotPersistent(f1Button);
        WarnIfNotPersistent(bagButton);

        CacheGraphics();
        SetButtonsClickable(false);        // 平时点不动：只有按住 Alt 时这三个按钮才响应点击

        // 开局把光标状态摆正：没按 Alt 就该是「锁定 + 隐藏」。
        // Game 场景的 Bootstrap 在 Awake 里会 ResetUIState(true) 把光标放出来，
        // 这里在 Start（所有 Awake 之后）收回来，不然鼠标会一直露在外面。
        altHeld = false;
        ApplyHold(false);
        UpdateVisibility();

        if (logEnabled)
        {
            if (escButton == null) Debug.LogWarning("[常驻按钮] 没找到名字叫 esc 的按钮");
            if (f1Button == null) Debug.LogWarning("[常驻按钮] 没找到名字叫 f1 的按钮");
            if (bagButton == null) Debug.LogWarning("[常驻按钮] 没找到名字叫 bag 的按钮");
        }
    }

    void OnDisable()
    {
        // 失活 / 切场景时别把光标状态卡住
        altHeld = false;
        SetButtonsClickable(false);
        if (UIManager.Instance != null) UIManager.Instance.AltHoldBlock = false;
    }

    void Update()
    {
        UpdateVisibility();

        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        bool holding = kb[holdKey].isPressed || kb[holdKey2].isPressed;
        if (holding == altHeld) return;

        altHeld = holding;
        ApplyHold(holding);
    }

    /// <summary>按住 / 松开 Alt 时切换光标与输入屏蔽</summary>
    private void ApplyHold(bool holding)
    {
        if (UIManager.Instance != null) UIManager.Instance.AltHoldBlock = holding;

        // 只有按住 Alt（鼠标显示出来、并且游戏内操作已经被屏蔽）时这三个按钮才可点。
        // 不这样的话：鼠标一直显示着、不用按 Alt 就能点到它们，而且点的时候还会同时触发攻击。
        SetButtonsClickable(holding);

        if (holding)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            return;
        }

        // 松开 Alt：这次按住期间点过的按钮已经生效了，把「点过就全藏起来」的标记清掉，
        // 没有窗口打开的话三个按钮就重新显示出来
        hiddenByClick = false;
        UpdateVisibility();

        // 松开 Alt：如果菜单 / 背包 / 角色面板还开着，就保持鼠标可见（交给 UI 管）
        // ⚠ 必须用 IsAnyWindowOpen()：大地图不一定走 UIManager 的计数，
        //    只判断 UIManager.IsUIOpen 的话，「按住 Alt 点小地图展开大地图 → 松开 Alt」
        //    会把鼠标锁回去并隐藏（就是你遇到的现象）。
        bool uiOpen = (UIManager.Instance != null && UIManager.Instance.IsUIOpen) || IsAnyWindowOpen();
        if (!uiOpen)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    //=========================================================
    // 三个按钮的功能
    //=========================================================

    private void OnEscClicked()
    {
        HideAllAfterClick();

        GameMenuController menu = FindAnyObjectByType<GameMenuController>();
        if (menu != null) menu.Toggle();
        else Debug.LogWarning("[常驻按钮] 场景里没有 GameMenuController，esc 按钮打不开菜单");
    }

    private void OnF1Clicked()
    {
        HideAllAfterClick();

        if (EnemyRespawnManager.Instance != null) EnemyRespawnManager.Instance.ForceRefreshAll();
    }

    private void OnBagClicked()
    {
        HideAllAfterClick();

        if (GameManager.Instance != null) GameManager.Instance.ToggleBag();
    }

    //=========================================================
    // 工具
    //=========================================================

    /// <summary>
    /// 有菜单 / 背包 / 角色面板 / 大地图打开时，把三个按钮藏起来。
    /// 这三个按钮在一个独立的 Screen Space - Overlay Canvas 里，而菜单是 Screen Space - Camera，
    /// Unity 里 Overlay 一定后画 —— 所以光靠层级顺序盖不住，只能藏。
    /// </summary>
    private void UpdateVisibility()
    {
        bool shouldHide = hiddenByClick || (hideWhenWindowOpen && IsAnyWindowOpen());
        if (shouldHide == buttonsHidden) return;      // 状态没变就不折腾

        buttonsHidden = shouldHide;
        SetButtonsVisible(!shouldHide);
    }

    /// <summary>点了任意一个常驻按钮 → 三个一起隐藏（等松开 Alt 或关掉窗口再显示回来）</summary>
    private void HideAllAfterClick()
    {
        if (!hideAllAfterClick) return;

        hiddenByClick = true;
        buttonsHidden = true;
        SetButtonsVisible(false);
    }

    /// <summary>现在有没有“应该盖住它们”的窗口</summary>
    private bool IsAnyWindowOpen()
    {
        if (UIManager.Instance != null && UIManager.Instance.IsUIOpen) return true;
        if (BagWnd.IsOpen) return true;

        CharacterPanelUI panel = CharacterPanelUI.Instance;
        if (panel != null && panel.IsOpen) return true;

        if (MapZoomPan.AnyExpanded) return true;      // 大地图展开时也藏

        return false;
    }

    private void SetButtonsVisible(bool visible)
    {
        SetOneVisible(escButton, visible);
        SetOneVisible(f1Button, visible);
        SetOneVisible(bagButton, visible);

        if (!visible) SetButtonsClickable(false);     // 藏起来时顺手关掉点击
        else SetButtonsClickable(altHeld);
    }

    private void SetOneVisible(Button button, bool visible)
    {
        if (button == null) return;
        if (button.gameObject.activeSelf != visible) button.gameObject.SetActive(visible);
    }

    /// <summary>缓存三个按钮（含子物体）的图形，方便统一切换「能不能点」</summary>
    private void CacheGraphics()
    {
        buttonGraphics[0] = escButton != null ? escButton.GetComponentsInChildren<Graphic>(true) : null;
        buttonGraphics[1] = f1Button != null ? f1Button.GetComponentsInChildren<Graphic>(true) : null;
        buttonGraphics[2] = bagButton != null ? bagButton.GetComponentsInChildren<Graphic>(true) : null;
    }

    /// <summary>
    /// 切换这三个按钮能不能点。
    /// 关掉时只是「点不动 + 不吃点击」，图形照常显示（常驻显示不受影响）。
    /// </summary>
    private void SetButtonsClickable(bool clickable)
    {
        SetOneClickable(escButton, 0, clickable);
        SetOneClickable(f1Button, 1, clickable);
        SetOneClickable(bagButton, 2, clickable);
    }

    private void SetOneClickable(Button button, int index, bool clickable)
    {
        if (button == null) return;

        // 关掉 Button 组件：不会变色（过渡停在普通状态），也不会响应点击
        if (button.enabled != clickable) button.enabled = clickable;

        Graphic[] gs = (buttonGraphics != null && index < buttonGraphics.Length) ? buttonGraphics[index] : null;
        if (gs == null) return;

        // 关掉射线检测：不然按钮虽然点不了，还是会把点击「吃掉」
        for (int i = 0; i < gs.Length; i++)
        {
            if (gs[i] == null) continue;
            if (gs[i].raycastTarget != clickable) gs[i].raycastTarget = clickable;
        }
    }

    /// <summary>
    /// 按名字找按钮（忽略大小写：场景里可能叫 Esc / F1 / Bag）。
    /// 只认挂 Button 组件的对象，避免撞到同名但不是按钮的物体（比如 Bag 是背包 Canvas）。
    /// </summary>
    private Button FindButton(string keyword)
    {
        Button[] all = FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == null) continue;
            if (string.Equals(all[i].gameObject.name, keyword, System.StringComparison.OrdinalIgnoreCase))
                return all[i];
        }
        return null;
    }

    private void Bind(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button == null) return;

        // ⚠ 先清空：这三个按钮如果原来在菜单里，身上可能还挂着菜单的旧监听，
        //    不清掉的话点一下会同时触发两个功能。
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(action);
    }

    /// <summary>排到同 Canvas 的最底层：菜单打开时会盖在它上面</summary>
    private void SendToBack(Button button)
    {
        if (button == null) return;
        button.transform.SetAsFirstSibling();
    }

    private void WarnIfNotPersistent(Button button)
    {
        if (!logEnabled || button == null) return;

        if (!button.gameObject.activeInHierarchy)
        {
            Debug.LogWarning("[常驻按钮] " + button.name + " 不在激活的层级里（多半被放在菜单下面了）。"
                             + "把它从菜单里拖出来放到 Canvas 下才会常驻显示；"
                             + "也可以用菜单 Tools/常驻按钮/把 esc、f1、bag 移到 Canvas 下 一键处理。");
        }
    }
}
