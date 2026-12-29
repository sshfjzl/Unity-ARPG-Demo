using UnityEngine;

public class HumanWalkState : EnemyStateBase
{
    
    private float targetLostTime;
    private bool hasArrived;
    private Vector3 startPosition;
    private float arriveHomeDistance = 0.9f;

    public override void Enter()
    {
        base.Enter();
        chaseTargetTime = 4f;
        enterTime = Time.time;
        startPosition = enemyModol.transform.position;
        enemyModol.PlayStateAnimation("Walk");
        enemyModol.navMeshAgent.enabled = true;
        hasArrived = false;
    }

    public override void Update()
    {
        base.Update();

        //玩家进入攻击范围
        if (enemyModol.IsTargetInAttackRange())
        {
            enemyModol.SwitchState(EnemyState.Attack);
            return;
        }

        //脱战
        if (!enemyModol.HasAttackTarget() || enemyModol.IsOutMaxRange())
        {
            float distanceToHome = Vector3.Distance(enemyModol.transform.position, enemyModol.originalTrans);

            if (distanceToHome <= arriveHomeDistance)
            {
                if (!hasArrived)
                {
                    hasArrived = true;
                    enemyModol.navMeshAgent.ResetPath(); //清空寻路路径
                    enemyModol.SwitchState(EnemyState.Idle);
                    return;
                }
                if (Time.time - enterTime >= chaseTargetTime)
                {
                    enemyModol.navMeshAgent.ResetPath();
                    enemyModol.navMeshAgent.isStopped = true;
                    enemyModol.SwitchState(EnemyState.Idle);
                    return;
                }
            }
        }

        enemyModol.ChaseTarget();
    }
}
