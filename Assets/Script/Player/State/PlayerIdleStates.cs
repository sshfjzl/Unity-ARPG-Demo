using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerIdleStates : PlayerStateBase
{
    public override void Enter()
    {
        base.Enter();
        playerModol.PlayStateAnimation("Idle");
    }

    public override void Update()
    {
        base.Update();
        if (IsBeControll())
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;

            //点击左键 → 进入攻击状态（由攻击状态自己判断是普攻还是重击）
            if (mouse.leftButton.wasPressedThisFrame)
            {
                // 如果在连击窗口内 → 下一段
                if (playerModol.currentCombo > 0 && playerModol.IsComboValid())
                {
                    playerModol.StartCombo();
                }
                else
                {
                    playerModol.ResetCombo();
                    playerModol.StartCombo();
                }
                return;
            }

            #region 移动状态监听
            if (playerControl.moveInput.magnitude != 0)
            {
                playerModol.SwitchState(PlayerState.Move);
            }
            #endregion

            #region 悬空状态监听
            if (playerControl.isJumping)
            {
                SwitchToHover();
            }
            #endregion
        }
    }
}
