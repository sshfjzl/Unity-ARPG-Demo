using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using System.Collections.Generic;

public class PlayerAttackStates : PlayerStateBase
{
    private int attackBlendHash;
    private float attackDuration = 0.6f;
    private float heavyDuration = 0.8f;
    private float enterTime;
    private bool isHeavyAttack;
    private float mouseHoldTimer;
    private bool pendingHeavyAttack;
    // 每段判定窗口独立的命中记录，防止一次攻击对同一个敌人重复扣血
    private readonly List<HashSet<EnemyBase>> segmentHitTargets = new List<HashSet<EnemyBase>>();

    public override void Initial(IStateMachineOwner owner)
    {
        base.Initial(owner);
        attackBlendHash = Animator.StringToHash("Blend");
    }

    public override void Enter()
    {
        base.Enter();
        InitHitSegments(); // 为每个判定窗口建立独立命中记录

        int combo = playerModol.currentCombo;
        PlayAttackVfx(combo, false);   // 普通攻击：按「第几段」取对应的刀光特效

        float blendValue = (combo - 1) * 0.25f;
        playerModol.animator.SetFloat(attackBlendHash, blendValue);
        isHeavyAttack = false;
        playerModol.isHeavyAttack = false;
        pendingHeavyAttack = false;
        mouseHoldTimer = 0f;
        // 有目标时，连击的第一击会瞬移至目标身前；若没有目标，则原地挥砍
        if (playerModol.attackTarget != null && playerModol.currentCombo == 1)
        {
            Transform currentTarget = playerModol.attackTarget.transform;
            bool targetChanged = (playerModol.lastTeleportTarget != currentTarget);
            float distanceToTarget = Vector3.Distance(playerModol.transform.position, currentTarget.position);
            bool distanceExceeded = distanceToTarget > playerModol.teleportCooldownDistance;

            if (targetChanged || distanceExceeded)
            {
                Transform enemy = playerModol.attackTarget.transform;
                //从玩家指向敌人的方向
                Vector3 direction = (playerModol.transform.position - enemy.position).normalized;
                //目标位置：敌人位置 + 方向 * 攻击距离（玩家落在敌人前方）
                Vector3 targetPos = enemy.position + direction * playerModol.AttackRange;
                targetPos.y = playerModol.transform.position.y;

                if (NavMesh.SamplePosition(targetPos, out NavMeshHit hit, 2f, NavMesh.AllAreas))
                {
                    targetPos = hit.position;
                }
                // 执行瞬移
                playerModol.transform.position = targetPos;
                // 面向敌人（只水平旋转）
                Vector3 lookPos = enemy.position;
                lookPos.y = playerModol.transform.position.y;
                playerModol.transform.LookAt(lookPos);
                // 清除物理干扰
                Rigidbody rb = playerModol.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.linearVelocity = Vector3.zero;//清零速度
                    rb.angularVelocity = Vector3.zero;
                    rb.Sleep();//让物理引擎重置状态
                }
                //清空输入
                playerControl.moveInput = Vector2.zero;
                playerControl.isRunning = false;
                //记录目标
                playerModol.lastTeleportTarget = currentTarget;
                playerModol.PlayStateAnimation("Attack");
            }
        }
        playerModol.PlayStateAnimation("Attack");
        enterTime = Time.time;
    }

    public override void Update()
    {
        base.Update();

        // 攻击时禁止移动
        playerControl.moveInput = Vector2.zero;
        playerControl.isRunning = false;

        //持续面向敌人
        if (playerModol.attackTarget != null)
        {
            Vector3 lookPos = playerModol.attackTarget.transform.position;
            lookPos.y = playerModol.transform.position.y;
            playerModol.transform.LookAt(lookPos);
        }

        float attackTime = Time.time - enterTime;
        CheckAttackWindows(attackTime);

        Mouse mouse = Mouse.current;

        if (mouse != null)
        {
            if (mouse.leftButton.isPressed)
            {
                mouseHoldTimer += Time.deltaTime;
            }

            if (mouse.leftButton.wasReleasedThisFrame)
            {
                mouseHoldTimer = 0f;
            }

            // 长按检测：标记本次攻击结束后执行重击
            if (mouse.leftButton.isPressed && mouseHoldTimer >= 0.5f && !pendingHeavyAttack)
            {
                pendingHeavyAttack = true;
            }
        }

        // 攻击动画播放完毕
        if (Time.time - enterTime > attackDuration)
        {
            if (pendingHeavyAttack)
            {
                // 执行重击
                playerModol.ResetCombo();
                playerModol.isHeavyAttack = true;
                isHeavyAttack = true;
                playerModol.animator.SetFloat(attackBlendHash, 1f);
                attackDuration = heavyDuration;
                pendingHeavyAttack = false;
                enterTime = Time.time;

                PlayAttackVfx(0, true);   // 重击：取勾了 Heavy 的那条特效

                //重新播放Attack
                playerModol.PlayStateAnimation("Attack");

                return;
            }

            // 没有重击 → 回到 Idle
            playerModol.lastAttackTime = Time.time;
            playerModol.SwitchState(PlayerState.Idle);
        }
    }

    /// <summary>
    /// 单个片段的命中检测。不依赖攻击目标：
    /// 挥砍始终生效，并命中范围内所有敌人。
    /// 伤害/判定范围等参数来自当前角色的 CharacterStats（playerModol 只读属性）。
    /// </summary>
    private void CheckAttackHit(int segmentIndex)
    {
        Vector3 center = playerModol.transform.position
                         + playerModol.transform.forward * playerModol.HitForward
                         + Vector3.up * playerModol.HitHeight;

        float attack = isHeavyAttack ? playerModol.HeavyDamage : playerModol.NormalDamage;

        Collider[] hits = Physics.OverlapSphere(center, playerModol.HitRadius, LayerMask.GetMask("Enemy"));
        foreach (Collider c in hits)
        {
            EnemyBase enemy = c.GetComponentInParent<EnemyBase>();
            if (enemy == null || !segmentHitTargets[segmentIndex].Add(enemy)) continue;

            Vector3 hitPoint = c.ClosestPoint(center);
            Vector3 hitDir = (enemy.transform.position - playerModol.transform.position).normalized;
            enemy.TakeDamage(CalcDamage(attack, enemy), hitPoint, hitDir);
        }
    }

    /// <summary>
    /// 玩家造成的伤害：
    ///   普通   = 攻击力 - 敌人防御
    ///   暴击   = 攻击力 × 暴击伤害(%) - 敌人防御
    /// 最低 1 点，避免防御力太高时出现 0 伤害。
    /// （攻击力来自 CharacterStats.TotalNormalDamage / TotalHeavyDamage，已经含装备加成）
    /// </summary>
    private float CalcDamage(float attack, EnemyBase enemy)
    {
        CharacterStats st = playerModol.currentStats;

        float mul = 1f;
        if (st != null)
        {
            float critChance = Mathf.Clamp(st.TotalCrit, 0f, 100f);
            if (Random.value * 100f < critChance)
                mul = Mathf.Max(0.01f, st.TotalCritDamage / 100f);   // 100 = 1 倍
        }

        // 敌人防御不是固定值：它等于当前登场角色攻击力的 defenseRatio 倍（默认 1/5），
        // 所以换人 / 换装备后敌人的防御会自动跟着变。
        float def = (enemy != null) ? Mathf.Max(0f, enemy.Defense) : 0f;
        return Mathf.Max(1f, attack * mul - def);
    }

    /// <summary>
    /// 遍历当前角色的每个判定窗口段执行检测（支持多段命中）
    /// </summary>
    private void CheckAttackWindows(float attackTime)
    {
        AttackWindow[] windows = playerModol.HitWindows;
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
    /// 每次攻击开始时调用：为每个命中窗口独立创建一组命中记录
    /// </summary>
    private void InitHitSegments()
    {
        segmentHitTargets.Clear();
        AttackWindow[] windows = playerModol.HitWindows;
        if (windows == null) return;
        for (int i = 0; i < windows.Length; i++)
        {
            segmentHitTargets.Add(new HashSet<EnemyBase>());
        }
    }

    /// <summary>
    /// 放攻击特效。特效配置在角色自己身上（CharacterVfx）：
    ///   普攻第一段 → 段数 1 那条；第二段 → 段数 2 那条；重击 → 勾了 Heavy 的那条。
    /// 没挂 CharacterVfx、或者没配这条，就什么都不做。
    /// </summary>
    private void PlayAttackVfx(int combo, bool heavy)
    {
        if (playerModol == null) return;

        CharacterVfx vfx = playerModol.GetComponent<CharacterVfx>();
        if (vfx == null) return;

        vfx.PlayAttackEffect(combo, heavy);
    }

    public override void Exit()
    {
        base.Exit();
        playerModol.lastAttackTime = Time.time;
        playerModol.animator.speed = 1f;
        playerModol.isAttackCooldown = true;
        playerModol.attackCooldownTimer = 0.2f;  // 后摇时间
    }
}
