using UnityEngine;

public class HumanIdleState : EnemyStateBase
{
    public override void Enter()
    {
        base.Enter();
        enemyModol.PlayStateAnimation("Idle");
        enemyModol.navMeshAgent.enabled = false;    
    }

    public override void Update()
    {
        base.Update();
        if (enemyModol.HasAttackTarget() )
        {
            if (!enemyModol.IsTargetInAttackRange())
            {
                //如果不在范围内切换到移动状态
                enemyModol.SwitchState(EnemyState.Walk);
            }
        }
    }
}
