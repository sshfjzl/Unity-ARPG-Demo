using UnityEngine;


/// <summary>
/// 玩家状态基类。
/// 子类里拿鼠标要用 Mouse.current（Input System 的写法），不要依赖这里的字段。
/// </summary>
public class PlayerStateBase : StateBase
{
    protected SimplePlayerMovement movement;
    protected PlayerControl playerControl;
    protected PlayerModol playerModol;

    public override void Initial(IStateMachineOwner owner)
    {
        playerControl = PlayerControl.Instance;
        playerModol = (PlayerModol)owner;
        movement = playerModol.GetComponent<SimplePlayerMovement>();
    }

    public override void Enter()
    {
        MonoManager.Instance.AddUpdateAction(Update);
    }

    public override void Exit()
    {
        MonoManager.Instance.RemoveUpdateAction(Update);
    }

    public override void Update()
    {
        if (!movement.isGrounded)
        {
            SwitchToHover();
        }
    }

    /// <summary>
    /// 当前模型是否被玩家控制
    /// </summary>
    /// <returns></returns>
    public bool IsBeControll()
    {
        // UI（背包、ESC 菜单）开着的时候不接受玩家操作。
        // 否则在 UI 里点一下左键会被“记”下来，等 UI 关掉后再补一个攻击出来。
        if (UIManager.Instance != null && UIManager.Instance.IsBlockingPlayerInput()) return false;

        return playerModol == playerControl.currentPlayerModol;
    }

    public void SwitchToHover()
    {
        playerModol.SwitchState(PlayerState.Hover);
    }
}
