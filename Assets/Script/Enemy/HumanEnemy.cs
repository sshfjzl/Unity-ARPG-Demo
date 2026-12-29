using UnityEngine;

public class HumanEnemy : EnemyBase
{

    public override void SwitchState(EnemyState state)
    {
        switch(state)
        {
            case EnemyState.Idle:
                stateMachine.EnterState<HumanIdleState>();
                break;
            case EnemyState.Walk:
                stateMachine.EnterState<HumanWalkState>();
                break;
            case EnemyState.Attack:
                stateMachine.EnterState<HumanAttackState>();
                break;
            case EnemyState.Hit:
                stateMachine.EnterState<HumanHitState>();
                break;
            case EnemyState.Ready:
                stateMachine.EnterState<HumanReadyState>();
                break;
        }
    }
}
