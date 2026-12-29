using UnityEngine;

public enum PlayerState
{
    Idle,
    Move,
    Hover,
    Attack,
    Hit
}

/// <summary>
/// 玩家角色（挂在 Player 父物体上）：
/// 状态机、运行时连击/冷却状态、以及从 currentStats 读取的当前角色属性。
/// 血量、伤害、判定参数等每角色独有数据全部存在 CharacterStats 里（唯一数据源），
/// 切换角色由 PlayerSwitchManager 只换 currentStats 引用。
/// </summary>
public class PlayerModol : MonoBehaviour, IStateMachineOwner, IDamageable
{
    [HideInInspector]
    public Animator animator;            // 切换角色时由管理器指向当前模型的 Animator
    public EnemyBase attackTarget;
    private StateMachine stateMachine;
    public PlayerState currentState;

    #region 当前登场角色（唯一数据源）
    [Tooltip("当前登场角色的 CharacterStats（由 PlayerSwitchManager 维护）")]
    public CharacterStats currentStats;
    #endregion

    #region 运行时攻击状态（不是每角色配置，切换不需要重置给外部读）
    public int currentCombo = 0;         // 当前连击段数
    public bool isHeavyAttack = false;   // 是否重击
    public float comboWindow = 1f;       // 连击窗口时间
    public float lastAttackTime;         // 上次攻击时间
    public Transform lastTeleportTarget; // 上次突进目标
    public bool isAttackCooldown = false;// 攻击后摇标志
    public float teleportCooldownDistance = 6f;
    public float attackCooldownTime = 0.2f;
    public float attackCooldownTimer = 0f;
    #endregion

    #region 全局配置
    public float detectRange = 20f;      // 索敌范围（全局，若想每角色不同就放进 CharacterStats）
    private float findTargetTimer = 0f;
    private float findTargetInterval = 0.5f;
    #endregion

    #region 每角色独有参数：从 currentStats 只读（不做镜像字段）
    // 伤害读“加上装备加成后”的值
    public float NormalDamage => currentStats != null ? currentStats.TotalNormalDamage : 25f;
    public float HeavyDamage => currentStats != null ? currentStats.TotalHeavyDamage : 60f;
    public float HitRadius => currentStats != null ? currentStats.hitRadius : 1.8f;
    public float HitForward => currentStats != null ? currentStats.hitForward : 1.2f;
    public float HitHeight => currentStats != null ? currentStats.hitHeight : 0.9f;
    public float AttackRange => currentStats != null ? currentStats.attackRange : 1.7f;

    /// <summary>
    /// 根节点到脚底（最低碰撞体底部）的高度，从碰撞体参数直接计算，不依赖物理同步
    /// </summary>
    public float FeetOffset { get; private set; }

    /// <summary>
    /// 当前角色的多段判定窗口（未配置时用默认一段）
    /// </summary>
    public AttackWindow[] HitWindows =>
        currentStats != null && currentStats.hitWindows != null && currentStats.hitWindows.Length > 0
            ? currentStats.hitWindows
            : DefaultWindows;

    private static readonly AttackWindow[] DefaultWindows =
        new[] { new AttackWindow(0.12f, 0.30f) };

    /// <summary>
    /// 当前登场角色的血量比例（0~1），供血条使用
    /// </summary>
    public float HealthRatio =>
        currentStats != null && currentStats.TotalMaxHp > 0f
            ? Mathf.Clamp01(currentStats.currentHp / currentStats.TotalMaxHp)
            : 0f;

    /// <summary>
    /// 当前登场角色是否已阵亡（供敌人判断）
    /// </summary>
    public bool IsDead()
    {
        return currentStats != null && currentStats.isDead;
    }
    #endregion

    void Awake()
    {
        currentStats = GetComponent<CharacterStats>(); // 绑定自己的血量/攻击参数
        stateMachine = new StateMachine(this);
        animator = GetComponent<Animator>();           // 自己的 Animator
        UpdateFeetOffset();
    }

    void Start()
    {
        SwitchState(PlayerState.Idle);
    }

    private void OnDestroy()
    {
        try { stateMachine?.Stop(); } catch { }
    }

    void Update()
    {
        if (currentCombo > 0 && !IsComboValid())
        {
            ResetCombo();
        }

        if (isAttackCooldown)
        {
            attackCooldownTimer -= Time.deltaTime;
            if (attackCooldownTimer <= 0f)
            {
                isAttackCooldown = false;
            }
        }

        findTargetTimer += Time.deltaTime;
        if (findTargetTimer >= findTargetInterval)
        {
            FindAttackTarget();
            findTargetTimer = 0f;
        }
    }

    public void StartCombo()
    {
        if (currentState == PlayerState.Attack) return;
        if (currentCombo == 3)
        {
            currentCombo++;
            lastAttackTime = Time.time;
            SwitchState(PlayerState.Attack);
            currentCombo = -1;
        }
        currentCombo = Mathf.Min(currentCombo + 1, 3);
        lastAttackTime = Time.time;
        SwitchState(PlayerState.Attack);
    }

    public void ResetCombo()
    {
        currentCombo = 0;
        lastAttackTime = 0f;
    }

    public bool IsComboValid()
    {
        return currentCombo > 0 && Time.time - lastAttackTime <= comboWindow;
    }

    /// <summary>
    /// 寻找最近的敌人（索敌范围用 detectRange；若想每角色不同，把 detectRange 放进 CharacterStats）
    /// </summary>
    protected virtual void FindAttackTarget()
    {
        Collider[] hitColliders = Physics.OverlapSphere(transform.position, detectRange, LayerMask.GetMask("Enemy"));

        float minDistance = float.MaxValue;
        EnemyBase nearestEnemy = null;
        foreach (Collider hit in hitColliders)
        {
            EnemyBase enemy = hit.GetComponentInParent<EnemyBase>();
            if (enemy != null)
            {
                float distance = Vector3.Distance(transform.position, enemy.transform.position);
                if (distance < minDistance)
                {
                    minDistance = distance;
                    nearestEnemy = enemy;
                }
            }
        }
        attackTarget = nearestEnemy;
    }

    /// <summary>
    /// 切换状态
    /// </summary>
    public void SwitchState(PlayerState state)
    {
        switch (state)
        {
            case PlayerState.Idle:
                stateMachine.EnterState<PlayerIdleStates>();
                break;
            case PlayerState.Move:
                stateMachine.EnterState<PlayerMoveStates>();
                break;
            case PlayerState.Hover:
                stateMachine.EnterState<PlayerHoverStates>();
                break;
            case PlayerState.Attack:
                stateMachine.EnterState<PlayerAttackStates>();
                break;
            case PlayerState.Hit:
                stateMachine.EnterState<PlayerHitStates>();
                break;
        }
        currentState = GetCurrentPlayerState();// 以状态机实际状态为准，防止嵌套切换错乱
    }

    private PlayerState GetCurrentPlayerState()
    {
        StateBase s = stateMachine.CurrentState;
        if (s is PlayerIdleStates) return PlayerState.Idle;
        if (s is PlayerMoveStates) return PlayerState.Move;
        if (s is PlayerHoverStates) return PlayerState.Hover;
        if (s is PlayerAttackStates) return PlayerState.Attack;
        if (s is PlayerHitStates) return PlayerState.Hit;
        return currentState;
    }

    /// <summary>
    /// 强制重播当前状态（切换角色模型后 Animator 已更换，必须重播一次）
    /// </summary>
    public void RestartCurrentState()
    {
        if (stateMachine != null)
        {
            stateMachine.RestartCurrentState();
        }
    }

    /// <summary>
    /// 受到伤害：直接扣当前登场角色（CharacterStats）的血量
    /// </summary>
    public virtual void TakeDamage(float damage, Vector3 hitPoint, Vector3 hitDirection)
    {
        if (currentStats == null || currentStats.isDead) return;

        currentStats.currentHp = Mathf.Max(0f, currentStats.currentHp - damage);
        SwitchState(PlayerState.Hit);
        if (currentStats.currentHp <= 0f)
        {
            currentStats.isDead = true;
        }
        Debug.Log($"玩家受击，剩余血量：{currentStats.currentHp}");

        if (currentStats.isDead)
        {
            Die();
        }
    }

    /// <summary>
    /// 激活该角色：启用物体并重新进入待机
    /// </summary>
    public void ActivateCharacter()
    {
        gameObject.SetActive(true);
        if (stateMachine == null) stateMachine = new StateMachine(this);

        Physics.SyncTransforms(); // 碰撞体已停在正确位置，同步后落地检测才准

        SimplePlayerMovement mv = GetComponent<SimplePlayerMovement>();
        if (mv != null) mv.ForceGroundedRefresh();

        SwitchState(PlayerState.Idle);
    }

    /// <summary>
    /// 失活该角色：停止状态机并隐藏物体
    /// </summary>
    public void DeactivateCharacter()
    {
        stateMachine?.Stop();
        gameObject.SetActive(false);
    }

    protected virtual void Die()
    {
        // 死亡后的切换由 PlayerSwitchManager 负责
        Debug.Log("当前角色阵亡，等待切换…");
    }

    /// <summary>
    /// 用碰撞体参数计算脚底偏移（兼容不同模型根节点高度，且不依赖碰撞体是否激活）
    /// </summary>
    void UpdateFeetOffset()
    {
        FeetOffset = 0f;
        foreach (Collider col in GetComponentsInChildren<Collider>(true))
        {
            if (col == null || col.isTrigger) continue;

            Vector3 ctr = Vector3.zero;
            float halfH = 0f;
            if (col is CapsuleCollider cc) { ctr = cc.center; halfH = cc.height * 0.5f; }
            else if (col is BoxCollider bc) { ctr = bc.center; halfH = bc.size.y * 0.5f; }
            else if (col is SphereCollider sc) { ctr = sc.center; halfH = sc.radius; }
            else continue;

            // 碰撞体底部（世界 Y）→ 与角色根的差值
            Vector3 bottom = col.transform.TransformPoint(new Vector3(ctr.x, ctr.y - halfH, ctr.z));
            float off = transform.position.y - bottom.y;
            if (off > FeetOffset) FeetOffset = off;
        }
    }

    /// <summary>
    /// 播放动画（animator 由切换管理器指向当前模型的 Animator）
    /// </summary>
    public void PlayStateAnimation(string animationName, float transition = 0.25f, int layer = 0)
    {
        if (animator == null)
        {
            Debug.LogWarning(name + " 没有可用的 Animator（请确认 PlayerSwitchManager 已指向当前模型）");
            return;
        }
        if (!animator.HasState(layer, Animator.StringToHash(animationName)))
        {
            Debug.LogWarning(name + " 的 Animator 控制器里没有状态：" + animationName);
            return;
        }
        animator.CrossFadeInFixedTime(animationName, transition, layer);
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Vector3 center = transform.position + transform.forward * HitForward + Vector3.up * HitHeight;
        Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.7f);
        Gizmos.DrawWireSphere(center, HitRadius);
    }
#endif
}
