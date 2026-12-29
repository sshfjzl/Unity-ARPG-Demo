using UnityEngine;

public class HumanHitState : EnemyStateBase
{
    private float hitDuration = 0.5f; // 按 Hit 动画长度调整

    public override void Enter()
    {
        base.Enter();
        enemyModol.PlayStateAnimation("Hit");
        enterTime = Time.time;
    }

    public override void Update()
    {
        base.Update();
        if (Time.time - enterTime >= hitDuration)
        {
            // 回到 Ready 继续原有战斗循环（想回巡逻就换成 Idle）
            enemyModol.SwitchState(EnemyState.Ready);
        }
    }
}