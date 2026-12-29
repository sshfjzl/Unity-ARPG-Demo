using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerMoveStates : PlayerStateBase
{
    #region 动画器
    private int moveBlendHash;//属性
    private float moveBlend;
    private float walkBlend = 0;
    private float runBlend = 1;
    private float transitionSpeed = 5;
    #endregion

    public override void Initial(IStateMachineOwner owner)
    {
        base.Initial(owner);
        moveBlendHash = Animator.StringToHash("Blend");
    }

    public override void Enter()
    {
        base.Enter();

        playerModol.PlayStateAnimation("Move");
    }

    public override void Update()
    {
        base.Update();
        if (IsBeControll())
        {
            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                playerModol.StartCombo();
                return;
            }
            #region 悬空状态监听
            if (playerControl.isJumping)
            {
                SwitchToHover();
                return;
            }
            #endregion

            #region 监听待机状态
            if (playerControl.moveInput.magnitude == 0)
            {
                playerModol.SwitchState(PlayerState.Idle);
                return;
            }
            #endregion

            #region 处理移动速度
            if (playerControl.isRunning)
            {
                moveBlend = Mathf.Lerp(moveBlend, runBlend, transitionSpeed * Time.deltaTime);
            }
            else
            {
                moveBlend = Mathf.Lerp(moveBlend, walkBlend, transitionSpeed * Time.deltaTime);
            }
            playerModol.animator.SetFloat(moveBlendHash, moveBlend);
            #endregion
        }
    }
}
