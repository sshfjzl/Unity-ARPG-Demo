using UnityEngine;


/// <summary>
/// 悬空状态
/// </summary>

public class PlayerHoverStates : PlayerStateBase
{
    

    public override void Enter()
    {
        base.Enter();
        playerModol.PlayStateAnimation("Hover");
    }

    public override void Update()
    {
        base.Update();
        if (movement != null && movement.isGrounded)
        {
            if (playerControl.moveInput.magnitude == 0)
            {
                playerModol.SwitchState(PlayerState.Idle);
                return;
            }else if (playerControl.moveInput.magnitude != 0)
            {
                playerModol.SwitchState(PlayerState.Move);
            }
        }
    }
}
