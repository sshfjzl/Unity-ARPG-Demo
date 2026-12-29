using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 玩家输入单例（挂在 Player 父物体）：提供移动输入、奔跑、攻击判定窗口。
/// 角色切换由 PlayerSwitchManager 负责，这里不再包含任何切换逻辑。
/// </summary>
public class PlayerControl : SingleMono<PlayerControl>
{
    public PlayerModol currentPlayerModol; // 由 PlayerSwitchManager 指向父物体的 PlayerModol

    #region 玩家输入
    private MyInputSystem input;//输入系统

    public Vector2 moveInput;//移动输入
    public bool isRunning;//冲刺输入
    public bool isJumping;//跳跃输入
    #endregion

    #region Player attack hit windows
    [Header("攻击判定窗口（多段）")]
    public AttackWindow[] hitWindows = new[] { new AttackWindow(0.12f, 0.30f) };
    #endregion

    private int priorityX; // 水平方向先按下的方向：-1 左，1 右
    private int priorityY; // 垂直方向先按下的方向：-1 下，1 上

    protected override void Awake()
    {
        base.Awake();
        input = new MyInputSystem();
        if (hitWindows == null || hitWindows.Length == 0)
        {
            hitWindows = new[] { new AttackWindow(0.12f, 0.30f) };
        }
    }

    void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null) return;

        ReadMoveInput(keyboard);
        isJumping = input.Player.IsJumping.IsPressed();
        if (keyboard.leftShiftKey.wasPressedThisFrame)
        {
            isRunning = true;
        }
        if (keyboard.ctrlKey.wasPressedThisFrame)
        {
            isRunning = false;
        }
        if (moveInput.magnitude < 0.1f)
        {
            isRunning = false;
        }
    }

    /// <summary>
    /// 读取移动输入：相反方向同时按下时，以先按下的方向为准
    /// </summary>
    private void ReadMoveInput(Keyboard keyboard)
    {
        bool left = keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed;
        bool right = keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed;
        bool up = keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed;
        bool down = keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed;

        if (left && !right) priorityX = -1;
        if (right && !left) priorityX = 1;
        if (up && !down) priorityY = 1;
        if (down && !up) priorityY = -1;

        float x = 0f;
        if (left && right) x = priorityX; // 左右同按 → 用先按下的
        else if (left) x = -1f;
        else if (right) x = 1f;

        float y = 0f;
        if (up && down) y = priorityY;    // 上下同按 → 用先按下的
        else if (up) y = 1f;
        else if (down) y = -1f;

        moveInput = new Vector2(x, y);
    }

    private void OnEnable()
    {
        input.Enable();
    }

    private void OnDisable()
    {
        input.Disable();
    }
}