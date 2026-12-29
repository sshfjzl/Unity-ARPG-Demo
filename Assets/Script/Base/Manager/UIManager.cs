using UnityEngine;

public class UIManager : SingleMono<UIManager>
{
    public GameObject WorldSpaceCanvas;
    private int uiStackCount = 0;
    public bool IsUIOpen { get; private set; } = false;

    protected override void Awake()
    {
        base.Awake();
        DontDestroyOnLoad(gameObject);
    }

    public void OpenUI()
    {
        //如果 UI 已经打开，不重复计数
        if (IsUIOpen)
        {
            uiStackCount = 1;
            return;
        }

        uiStackCount++;
        IsUIOpen = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }
    public void CloseUI()
    {
        uiStackCount--;
        if (uiStackCount <= 0)
        {
            uiStackCount = 0;
            IsUIOpen = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    public bool IsBlockingPlayerInput()
    {
        // AltHoldBlock：按住 Alt（显示鼠标、准备点常驻按钮）
        // MapOpenBlock：大地图展开中（要拖地图，不能同时攻击 / 转视角）
        return IsUIOpen || AltHoldBlock || MapOpenBlock;
    }

    /// <summary>
    /// 临时屏蔽标记：按住 Alt 时由 QuickAccessButtons 打开，
    /// 效果是光标可见 + 屏蔽游戏内的鼠标操作（左键攻击 / 右键 / 转视角）。
    /// </summary>
    public bool AltHoldBlock { get; set; }

    /// <summary>地图展开期间由 MapZoomPan 打开：光标可见 + 屏蔽游戏内的鼠标操作</summary>
    public bool MapOpenBlock { get; set; }

    /// <summary>
    /// 把 UI 状态直接清干净（切换场景回来时用）：计数归零、不再屏蔽玩家输入、光标恢复正常。
    /// 不做这个的话，开着菜单切场景会把“UI 打开中”的状态带到新场景，表现成输入被屏蔽 / 卡住。
    /// </summary>
    public void ResetUIState(bool showCursor = true)
    {
        uiStackCount = 0;
        IsUIOpen = false;

        if (showCursor)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}
