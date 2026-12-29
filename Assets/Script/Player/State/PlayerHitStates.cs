using UnityEngine;

public class PlayerHitStates : PlayerStateBase
{
    private float enterTime;
    private float hitDuration = 0.5f; // 按 Hit 动画长度调整

    public override void Enter()
    {
        base.Enter();
        playerModol.PlayStateAnimation("Hit");
        enterTime = Time.time;
    }

    public override void Update()
    {
        base.Update();
        if (Time.time - enterTime >= hitDuration)
        {
            playerModol.SwitchState(PlayerState.Idle);
        }
    }
}