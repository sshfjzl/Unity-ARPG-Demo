using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 人型敌对攻击状态机
/// </summary>
public class HumanAttackState : EnemyStateBase
{
    private float attackTimer;
    private readonly List<HashSet<PlayerModol>> segmentHitTargets = new List<HashSet<PlayerModol>>();
    private AttackData currentAttack;
    // 未配置判定窗口时的默认窗口，保证攻击始终能造成伤害
    private static readonly AttackWindow[] DefaultWindows = new[] { new AttackWindow(0.3f, 0.8f) };

    public override void Enter()
    {
        base.Enter();
        currentAttack = enemyModol.PickAttack();
        string attackName = (currentAttack != null && !string.IsNullOrEmpty(currentAttack.attackName)) ? currentAttack.attackName : "Attack1";
        enemyModol.PlayStateAnimation(attackName);
        attackTimer = 0f;
        InitHitSegments();
    }

    public override void Update()
    {
        base.Update();
        attackTimer += Time.deltaTime;

        if (enemyModol.attackTarget != null)
        {
            Vector3 lookPos = enemyModol.attackTarget.transform.position;
            lookPos.y = enemyModol.attackTarget.transform.position.y;
            enemyModol.transform.LookAt(lookPos);
        }

        // ===== 攻击判定窗口 =====
        CheckAttackWindows(attackTimer);

        if (!enemyModol.IsTargetInAttackRange())
        {
            enemyModol.SwitchState(EnemyState.Walk);
            return;
        }

        float duration = currentAttack != null && currentAttack.duration > 0f ? currentAttack.duration : 2.5f;
        if (attackTimer >= duration)
        {
            enemyModol.SwitchState(EnemyState.Ready);
        }
    }

    /// <summary>
    /// 遍历当前招式的每个命中窗口段执行检测（支持多段命中）
    /// </summary>
    private void CheckAttackWindows(float attackTime)
    {
        AttackWindow[] windows = GetHitWindows();
        if (windows == null) return;
        for (int i = 0; i < windows.Length; i++)
        {
            if (attackTime >= windows[i].start && attackTime <= windows[i].end)
            {
                CheckAttackHit(i);
            }
        }
    }

    /// <summary>
    /// 对单个片段执行敌人命中检测
    /// </summary>
    private void CheckAttackHit(int segmentIndex)
    {
        Vector3 center = enemyModol.transform.position
                         + enemyModol.transform.forward * enemyModol.hitForward
                         + Vector3.up * enemyModol.hitHeight;

        Collider[] hits = Physics.OverlapSphere(center, enemyModol.hitRadius, LayerMask.GetMask("Player"));
        foreach (Collider c in hits)
        {
            PlayerModol player = c.GetComponentInParent<PlayerModol>();
            if (player == null || !segmentHitTargets[segmentIndex].Add(player)) continue;

            Vector3 hitPoint = c.ClosestPoint(center);
            Vector3 hitDir = (player.transform.position - enemyModol.transform.position).normalized;
            float damage = currentAttack != null && currentAttack.damage > 0f ? currentAttack.damage : enemyModol.attackDamage;

            // 敌人不会暴击：伤害 = 敌人攻击力 - 玩家防御（最低 1 点）
            float playerDef = (player.currentStats != null) ? player.currentStats.TotalDefense : 0f;
            damage = Mathf.Max(1f, damage - playerDef);

            player.TakeDamage(damage, hitPoint, hitDir);
        }
    }

    /// <summary>
    /// 当前招式的多段命中窗口；未配置则本招不造成伤害
    /// </summary>
    private AttackWindow[] GetHitWindows()
    {
        if (currentAttack != null && currentAttack.hitWindows != null && currentAttack.hitWindows.Length > 0)
        {
            return currentAttack.hitWindows;
        }
        // 未配置窗口时使用默认窗口，保证攻击能造成伤害
        return DefaultWindows;
    }

    /// <summary>
    /// 每次攻击开始时调用：为每个命中窗口独立创建一组命中记录
    /// </summary>
    private void InitHitSegments()
    {
        segmentHitTargets.Clear();
        AttackWindow[] windows = GetHitWindows();
        if (windows == null) return;
        for (int i = 0; i < windows.Length; i++)
        {
            segmentHitTargets.Add(new HashSet<PlayerModol>());
        }
    }
}
