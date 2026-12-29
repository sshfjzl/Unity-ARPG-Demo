using UnityEngine;

public class GameStartBootstrap : MonoBehaviour
{
    public Transform uiCanvas; // Inspector 里拖 Canvas
    public float bagScale = 0.5f;

    [Header("主菜单必须能用鼠标")]
    [Tooltip("每帧把光标强制恢复成「显示 + 不锁定」。主菜单的按钮点击全靠它；" +
             "不这么做的话，Game 场景里锁过/藏过的光标状态会被带进这个场景，表现就是运行后鼠标不见了、按钮点不了")]
    public bool forceShowCursor = true;

    [Tooltip("只在这些场景强制显示鼠标（填场景文件名，和 Build Settings 里一致）。" +
             "留空 = 所有场景都强制。⚠ Game 场景千万别加进来：游戏里光标必须锁住，不然视角不转、常驻按钮会被直接点到")]
    public string[] cursorScenes = new string[] { "GameStart" };

    void Awake()
    {
        // 从 Game 场景切回来时复位暂停/输入状态：
        // 菜单打开时会把 Time.timeScale 设成 0，而它是全局值 —— 不复位的话
        // 新场景的菜单动画不会播放，画面看起来就像卡住了。
        Time.timeScale = 1f;
        if (UIManager.Instance != null) UIManager.Instance.ResetUIState(true);   // 主菜单需要鼠标

        // 清掉上一个场景残留的窗口缓存
        WndManager.Instance.ClearAll();

        // 用当前场景的 Canvas 初始化
        WndManager.Instance.Initial(uiCanvas);

        WndManager.Instance.SetWndScale(bagScale);  //设置缩放
        // 初始化物品数据
        DateManager.Instance.Initial();
    }

    void Start()
    {
        // ★ 主菜单的背包要和 Game 场景看到同一份东西。
        //   Game 场景由 SaveManager 读档把背包填进内存，主菜单不会自动读档，
        //   不补这一句的话，在菜单里打开背包永远是空的（和 Game 里不一样）。
        if (SaveManager.Instance != null) SaveManager.Instance.LoadBagIfEmptyFromSave();

        // Awake 的执行顺序是不确定的：UIManager 还没 Awake 时 Instance 为空，
        // 上面那次 ResetUIState 就会被跳过去。这里在 Start 再补一次，保证光标一定是开的。
        if (!ShouldShowCursor()) return;

        if (UIManager.Instance != null) UIManager.Instance.ResetUIState(true);
        ShowCursor();
        Debug.Log("[主菜单] 已复位 UI 状态并把鼠标恢复成「显示 + 不锁定」（如果按钮点不了，先看这条有没有打印）。");
    }

    void OnEnable()
    {
        if (ShouldShowCursor()) ShowCursor();
    }

    void Update()
    {
        if (ShouldShowCursor()) ShowCursor();
    }

    void LateUpdate()
    {
        // 也放一份：别的脚本在 Update 里锁了光标的话，这里还能压回来
        if (ShouldShowCursor()) ShowCursor();
    }

    void OnApplicationFocus(bool hasFocus)
    {
        // 切回游戏窗口时 Unity 会重新锁定光标，这里补一下
        if (hasFocus && ShouldShowCursor()) ShowCursor();
    }

    /// <summary>主菜单场景：光标必须是「显示 + 不锁定」</summary>
    private void ShowCursor()
    {
        if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
        if (!Cursor.visible) Cursor.visible = true;
    }

    /// <summary>
    /// 当前场景要不要强制显示鼠标。
    /// Game 场景绝对不能强制：游戏里光标必须锁住，否则鼠标视角失效、
    /// 而且鼠标不用按 Alt 就能直接点那三个常驻按钮（点的时候还会顺手触发攻击）。
    /// </summary>
    private bool ShouldShowCursor()
    {
        if (!forceShowCursor) return false;
        if (cursorScenes == null || cursorScenes.Length == 0) return true;

        string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        for (int i = 0; i < cursorScenes.Length; i++)
        {
            if (!string.IsNullOrEmpty(cursorScenes[i]) && cursorScenes[i] == scene) return true;
        }
        return false;
    }
}
