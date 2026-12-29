using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UIElements;

public class HumanReadyState : EnemyStateBase
{
    private float moveTimer;
    private Vector3 randomTarget;
    private float moveInterval = 0.5f;
    private Vector3 randomDirection;
    public override void Enter()
    {
        base.Enter();
        enemyModol.PlayStateAnimation("Ready");
        enterTime = Time.time;
        moveTimer = 0f;
        GenerateRandomDirection();
        // 确保寻路代理可用：可能刚从 Idle 状态切换过来，代理被禁用了
        if (!enemyModol.navMeshAgent.enabled)
        {
            enemyModol.navMeshAgent.enabled = true;
        }
        if (enemyModol.navMeshAgent.isOnNavMesh)
        {
        }
    }

    public override void Update()
    {
        base.Update();

        if (enemyModol.attackTarget != null)
        {
            Vector3 lookPos = enemyModol.attackTarget.transform.position;
            lookPos.y = enemyModol.attackTarget.transform.position.y;//锁定 Y 轴，只水平旋转
            enemyModol.transform.LookAt(lookPos);
        }

        moveTimer += Time.deltaTime;
        if (moveTimer >= 0.5f || randomTarget == Vector3.zero)
        {
            Vector2 randomDir = Random.insideUnitCircle.normalized;
            float moveDistance = Random.Range(1f, 2.5f);
            randomTarget = enemyModol.transform.position + new Vector3(randomDir.x, 0f, randomDir.y) * moveDistance;
            moveTimer = 0f;
        }

        //平滑移动到目标点
        enemyModol.transform.position = Vector3.MoveTowards(
            enemyModol.transform.position,
            randomTarget,
            Time.deltaTime * 2f//移动速度
        );

        if (Time.time - enterTime >= 2f)
        {
            if (!enemyModol.IsTargetInAttackRange())
            {
                enemyModol.SwitchState(EnemyState.Walk);
            }
            enemyModol.SwitchState(EnemyState.Attack);
        }
    }

    private void GenerateRandomDirection()
    {
        float angle = Random.Range(0f, 360f);
        randomDirection = new Vector3(Mathf.Cos(angle * Mathf.Deg2Rad), 0f, Mathf.Sin(angle * Mathf.Deg2Rad));
    }
}