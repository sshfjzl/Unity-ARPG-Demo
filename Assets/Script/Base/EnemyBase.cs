using UnityEngine;
using UnityEngine.AI;


public enum EnemyState
{
    Idle,
    Walk,
    Attack,
    Hit,
    Ready
}
/// <summary>
/// 敌人基类
/// </summary>
public abstract class EnemyBase : MonoBehaviour, IStateMachineOwner, IDamageable
{
    public Animator animator;
    protected StateMachine stateMachine;
    public NavMeshAgent navMeshAgent;
    public float rotationSpeed = 300f;
    #region 血量相关
    [Tooltip("生命值")]
    public float health = 100f;

    [Header("防御（不是固定值，按登场角色攻击力算）")]
    [Tooltip("防御力 = 当前登场角色的攻击力 × 这个比例。0.2 = 1/5（默认）。\n" +
             "角色切换 / 换装备后角色攻击力变了，防御力会自动跟着变")]
    public float defenseRatio = 0.2f;

    /// <summary>
    /// 当前防御力 = 登场角色的攻击力（含装备加成算完的最终值）× defenseRatio（默认 1/5）。
    /// 取的是「当前登场角色」，所以角色切换、换装备后会自动变化，不用手动刷新。
    /// </summary>
    public virtual float Defense
    {
        get
        {
            PlayerModol player = (GameManager.Instance != null) ? GameManager.Instance.playerModol : null;
            if (player == null || player.currentStats == null) return 0f;

            return Mathf.Max(0f, player.currentStats.TotalNormalDamage * Mathf.Max(0f, defenseRatio));
        }
    }

    private float currentHealth;
    private bool isDead = false;
    [Tooltip("血条预制体")]
    public GameObject healthBarPrefab;
    [Tooltip("血条位置")]
    public Transform healthBarPos;
    [HideInInspector]
    public GameObject healthBar;
    [Tooltip("血条显示时间")]
    public float healthBarShowTime = 4f;
    public float healthBarShow_timer;

    [Header("脱战回血")]
    [Tooltip("丢失目标脱战后，每秒回复最大生命的比例。1/6 = 每秒回 1/6 血（约 6 秒回满）")]
    public float outOfCombatRegenPerSecond = 1f / 6f;
    [Tooltip("关掉就完全不会脱战回血")]
    public bool enableOutOfCombatRegen = true;
    #endregion

    #region 攻击相关
    public float minAttackDistance = 3f;
    public float detectRange = 15f;
    public float maxChaseRange = 60f;
    public Vector3 originalTrans;
    public PlayerModol attackTarget;
    public float attackDamage = 15f;// 敌人攻击伤害
    public float hitRadius = 1.2f;// 判定半径
    public float hitForward = 1.3f;// 判定中心离敌人的距离
    public float hitHeight = 0.8f;// 判定中心高度
    public AttackData[] attacks; // 攻击级别的配置项；若该项留空，则使用默认的命中窗口
    #endregion

    #region 击杀掉落（直接进背包）
    /// <summary>一条掉落配置</summary>
    [System.Serializable]
    public struct DropEntry
    {
        [Tooltip("物品 id，对应 Assets/StreamingAssets/bag.json 里的 itemid")]
        public int itemId;

        [Tooltip("掉落概率 0~1（1 = 必掉）")]
        [Range(0f, 1f)] public float chance;

        [Tooltip("掉落数量范围（含两端）")]
        public int minCount;
        public int maxCount;
    }

    [Header("击杀掉落（直接进背包）")]
    [Tooltip("填 itemId / 概率 / 数量范围；数组留空 = 不掉东西")]
    public DropEntry[] drops;

    [Tooltip("掉落时在 Console 打日志")]
    public bool logDrops = true;
    #endregion

    #region 刷新（击杀后按真实时间复活 / F1 手动刷新）
    [Header("刷新设置")]
    [Tooltip("唯一 ID：留空会自动用「场景名 + 层级路径」生成")]
    public string enemyId;
    // ★ 建议（不是必须）：给每个敌人手填一个 ID，比如 enemy_01；
    //   这样以后改物体名字或挪层级，刷新记录也不会丢

    [Tooltip("死亡后隐藏等待刷新（关掉 = 恢复成原来的直接销毁）")]
    public bool hideOnDeath = true;

    private string cachedId;
    private Quaternion spawnRotation;
    private bool isHiddenByRespawn;

    /// <summary>本敌人的唯一 ID（存档里的 key）</summary>
    public string Id
    {
        get
        {
            if (string.IsNullOrEmpty(cachedId)) CacheId();
            return cachedId;
        }
    }

    /// <summary>现在是不是“已被击杀、正在等刷新”的状态</summary>
    public bool IsHiddenByRespawn { get { return isHiddenByRespawn; } }

    private void CacheId()
    {
        if (!string.IsNullOrEmpty(enemyId)) { cachedId = enemyId; return; }

        // 用「场景名 / 父物体... / 自己的名字」兜底：同一个场景里稳定不变
        string path = name;
        Transform t = transform.parent;
        while (t != null) { path = t.name + "/" + path; t = t.parent; }

        string sceneName = gameObject.scene.IsValid() ? gameObject.scene.name : "Unknown";
        cachedId = sceneName + "/" + path;
    }
    #endregion
 
    protected virtual void Awake()
    {
        currentHealth = health;
        stateMachine = new StateMachine(this);
        animator = GetComponent<Animator>();
        navMeshAgent = GetComponent<NavMeshAgent>();
        navMeshAgent.stoppingDistance = minAttackDistance;
        navMeshAgent.angularSpeed = rotationSpeed;
        healthBarShow_timer = healthBarShowTime;
        spawnRotation = transform.rotation;
        if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 2f, NavMesh.AllAreas))
        {
            originalTrans = hit.position;
        }
        else
        {
            originalTrans = transform.position;
        }

        // 注册到敌人刷新管理器（击杀后按真实时间刷新，或按 F1 手动刷新）
        EnemyRespawnManager.Instance.Register(this);
    }
    protected virtual void Start()
    {
        SwitchState(EnemyState.Idle);
        FindAttackTarget();
        #region 实例化血条框
        EnsureHealthBar();
        #endregion
    }

    public virtual void Update()
    {
        if (isDead) return;

        // 玩家换人后（GameManager.playerModol 变成了另一个角色），重新索敌。
        // 不做这一步的话，敌人会一直盯着已经失活/死亡的上一个角色：
        // 既不追新角色、也不算“目标丢失”，表现就是换人后敌人不动了。
        PlayerModol newTarget = GameManager.Instance != null ? GameManager.Instance.playerModol : null;
        if (newTarget != null && attackTarget != newTarget) OnPlayerSwitched();

        // 丢失目标脱战后慢慢回血（默认每秒回最大生命的 1/6）
        UpdateOutOfCombatRegen();

        if(healthBarShow_timer < healthBarShowTime)
        {
            healthBar.SetActive(true);
            healthBar.transform.position = healthBarPos.position;
            healthBarShow_timer += Time.deltaTime;
        }
        else
        {
            healthBar.SetActive(false);
        }
    }

    /// <summary>
    /// 寻找最近的目标
    /// </summary>
    protected virtual void FindAttackTarget()
    {
        PlayerModol playerModol = GameManager.Instance.playerModol;
        if (playerModol != null)
        {
            PlayerModol targetPlayer = null;
            float minDistance = float.MaxValue;
            if (playerModol != null)
            {
                float distance = Vector3.Distance(this.transform.position, playerModol.transform.position);
                if (distance < minDistance)
                {
                    minDistance = distance;
                    targetPlayer = playerModol;
                }
            }
            attackTarget = targetPlayer;
        }
    }

    /// <summary>
    /// 是否有攻击目标
    /// </summary>
    /// <returns></returns>
    public virtual bool HasAttackTarget()
    {
        // 目标失活/死亡时，重新指向当前登场角色（支持角色切换）
        if (attackTarget == null || !attackTarget.gameObject.activeSelf || attackTarget.IsDead())
        {
            attackTarget = GameManager.Instance != null ? GameManager.Instance.playerModol : null;
        }
        if (attackTarget == null)
        {
            return false;
        }
        return IsInDetectRange();
    }

    public virtual bool IsInDetectRange()
    {
        // 优先按“当前目标”的距离判断：
        // 1) 换角色后立刻生效；
        // 2) 不会因为角色的 Layer 设置不一致而失效
        //    （之前 kfk 在 Default 层、canhong 在 Player 层，敌人换人后就检测不到新角色了）。
        if (attackTarget != null && attackTarget.gameObject.activeSelf && !attackTarget.IsDead())
        {
            return Vector3.Distance(transform.position, attackTarget.transform.position) <= detectRange;
        }

        return Physics.CheckSphere(this.transform.position, detectRange, LayerMask.GetMask("Player"));
    }

    /// <summary>
    /// 玩家切换角色时重新索敌（PlayerSwitchManager 会主动调用，Update 里也会自动检测到目标变化）。
    /// 换掉旧目标并让状态机按新目标重新决策一次。
    /// </summary>
    public void OnPlayerSwitched()
    {
        if (isDead || isHiddenByRespawn) return;

        PlayerModol newTarget = GameManager.Instance != null ? GameManager.Instance.playerModol : null;
        if (newTarget == null) return;

        attackTarget = newTarget;

        // 进 Walk 状态重新决策：它会自己判断“在攻击范围内就攻击、不在就追过去”。
        // （不要进 Idle —— Idle 只有在“不在攻击范围”时才会切 Walk，玩家站在面前时它会一直站着不动）
        if (stateMachine != null) SwitchState(EnemyState.Walk);
    }

    /// <summary>
    /// 是否在攻击范围内
    /// </summary>
    /// <returns></returns>
    public virtual bool IsTargetInAttackRange()
    {
        if (HasAttackTarget())
        {
            return Vector3.Distance(this.transform.position, attackTarget.transform.position) < minAttackDistance;
        }
        return false;
    }

    /// <summary>
    /// 追击目标
    /// </summary>
    public virtual void ChaseTarget()
    {
        if (navMeshAgent == null || !navMeshAgent.isActiveAndEnabled || !navMeshAgent.isOnNavMesh)
        {
            return;
        }

        if (HasAttackTarget() && !IsOutMaxRange())
        {
            navMeshAgent.SetDestination(attackTarget.transform.position);
        }
        else
        {
            if (NavMesh.SamplePosition(originalTrans, out NavMeshHit homeHit, 2f, NavMesh.AllAreas))
            {
                navMeshAgent.SetDestination(homeHit.position);
            }
            else
            {
                navMeshAgent.ResetPath();
            }
        }
    }

    public virtual bool IsOutMaxRange()
    {
        if(Vector3.Distance(attackTarget.transform.position, originalTrans) > maxChaseRange)
        {
            return true;
        }
        return false;
    }

    //=========================================================
    // 脱战回血
    //=========================================================

    /// <summary>
    /// 是否已经脱战：没有目标 / 目标失活或阵亡 / 目标超出索敌范围。
    /// </summary>
    public virtual bool IsOutOfCombat()
    {
        if (attackTarget == null || attackTarget.gameObject == null) return true;
        if (!attackTarget.gameObject.activeSelf) return true;
        if (attackTarget.IsDead()) return true;

        return Vector3.Distance(transform.position, attackTarget.transform.position) > detectRange;
    }

    /// <summary>
    /// 脱战后慢慢回血：每秒回复最大生命的 outOfCombatRegenPerSecond（默认 1/6）。
    /// 回血期间让血条保持显示，能看见血在涨。
    /// </summary>
    protected virtual void UpdateOutOfCombatRegen()
    {
        if (!enableOutOfCombatRegen) return;
        if (outOfCombatRegenPerSecond <= 0f) return;
        if (currentHealth >= health) return;
        if (!IsOutOfCombat()) return;

        currentHealth = Mathf.Min(health, currentHealth + health * outOfCombatRegenPerSecond * Time.deltaTime);

        healthBarShow_timer = 0f;
        if (healthBar != null)
        {
            HealthBarUI bar = healthBar.GetComponent<HealthBarUI>();
            if (bar != null) bar.UpdateHealthBar(currentHealth / health);
        }
    }

    /// <summary>
    /// 选取本次要执行的攻击,默认行为为从攻击列表中按权重随机抽取。
    /// 子类可重写此方法以实现条件选择逻辑
    /// </summary>
    public virtual AttackData PickAttack()
    {
        if (attacks == null || attacks.Length == 0)
        {
            return null;
        }

        // 有效攻击的总权重（跳过空槽位或名称缺失的项）
        float total = 0f;
        foreach (AttackData a in attacks)
        {
            if (a != null && !string.IsNullOrEmpty(a.attackName))
            {
                total += a.weight > 0f ? a.weight : 1f;
            }
        }
        if (total <= 0f)
        {
            return null;
        }

        float roll = Random.Range(0f, total);
        foreach (AttackData a in attacks)
        {
            if (a == null || string.IsNullOrEmpty(a.attackName))
            {
                continue;
            }
            roll -= a.weight > 0f ? a.weight : 1f;
            if (roll <= 0f)
            {
                return a;
            }
        }
        return null;
    }

    /// <summary>
    /// 切换动画
    /// </summary>
    /// <param name="state"></param>
    public abstract void SwitchState(EnemyState state);

    /// <summary>
    ///  受到伤害（玩家攻击敌人时被调用）
    /// </summary>
    public virtual void TakeDamage(float damage, Vector3 hitPoint, Vector3 hitDirection)
    {
        if(isDead)  return; // 已死亡不再受击
        if (currentHealth > 0f)
        {
            currentHealth = Mathf.Max(0f, currentHealth - damage);
            healthBarShow_timer = 0f;
            SwitchState(EnemyState.Hit); // 进入受击状态，播放 Hit 动画
            if (currentHealth <= 0f)
            {
                isDead = true;
            }
        }
        else
        {
            currentHealth = 0f;
            isDead = true;
        }
        // 伤害数字：在命中点上方弹具体数值
        // ⚠ 放在血条更新之前，免得血条那边出问题（比如 healthBar 没配）把数字挡住
        DamageNumberSpawner.Show(damage, hitPoint);

        // 更新血条
        if (healthBar != null)
        {
            HealthBarUI bar = healthBar.GetComponent<HealthBarUI>();
            if (bar != null) bar.UpdateHealthBar(currentHealth / health);
        }

        if (isDead)
        {
            Die();
        }
    }

    protected virtual void Die()
    {
        GiveDrops();   // 先结算掉落

        if (hideOnDeath)
        {
            // 不销毁：记录刷新时间并隐藏，等下一个刷新点（默认每天凌晨 5 点）或按 F1 手动刷新
            EnemyRespawnManager.Instance.OnEnemyKilled(this);
            HideByRespawn();
            return;
        }

        stateMachine.Stop();
        if (healthBar != null)
        {
            Destroy(healthBar);
        }
        Destroy(gameObject);
    }

    /// <summary>
    /// 击杀掉落：按 drops 配置随机把物品加进背包（子类可以重写，比如改成掉到地上）
    /// </summary>
    protected virtual void GiveDrops()
    {
        if (drops == null || drops.Length == 0) return;

        for (int i = 0; i < drops.Length; i++)
        {
            DropEntry d = drops[i];
            if (d.chance < 1f && Random.value > d.chance) continue;

            int min = Mathf.Max(1, d.minCount);
            int max = Mathf.Max(min, d.maxCount);
            int count = Random.Range(min, max + 1);

            bool ok = BagModel.Instance.AddItem(d.itemId, count);
            if (logDrops)
            {
                Debug.Log("击杀 " + name + " 掉落 itemId=" + d.itemId + " x" + count
                          + (ok ? "（已进背包）" : "（失败：检查 bag.json 的 itemid 或背包是否已满）"));
            }
        }
    }

    /// <summary>血条按需创建（复活后也要有血条）</summary>
    private void EnsureHealthBar()
    {
        if (healthBar != null) return;
        if (healthBarPrefab == null || healthBarPos == null) return;
        if (UIManager.Instance == null || UIManager.Instance.WorldSpaceCanvas == null) return;

        healthBar = Instantiate(healthBarPrefab, healthBarPos.position, Quaternion.identity);
        healthBar.transform.SetParent(UIManager.Instance.WorldSpaceCanvas.transform);
    }

    /// <summary>
    /// 被击杀：隐藏等待刷新（由 EnemyRespawnManager 调用）
    /// </summary>
    public void HideByRespawn()
    {
        isHiddenByRespawn = true;

        stateMachine?.Stop();

        // 玩家如果正锁着这个敌人，清掉引用，免得对着看不见的尸体继续突进
        if (GameManager.Instance != null && GameManager.Instance.playerModol != null
            && GameManager.Instance.playerModol.attackTarget == this)
        {
            GameManager.Instance.playerModol.attackTarget = null;
        }

        if (navMeshAgent != null && navMeshAgent.isActiveAndEnabled && navMeshAgent.isOnNavMesh)
        {
            navMeshAgent.ResetPath();
            navMeshAgent.isStopped = true;
        }

        if (healthBar != null) healthBar.SetActive(false);

        gameObject.SetActive(false);
    }

    /// <summary>
    /// 复活：回满血、回出生点、重新进待机（由 EnemyRespawnManager 调用）
    /// </summary>
    public void RespawnByManager()
    {
        gameObject.SetActive(true);
        isHiddenByRespawn = false;

        transform.position = originalTrans;
        transform.rotation = spawnRotation;

        currentHealth = health;
        isDead = false;
        healthBarShow_timer = healthBarShowTime;

        if (stateMachine == null) stateMachine = new StateMachine(this);
        SwitchState(EnemyState.Idle);
        FindAttackTarget();   // 复活后重新锁定玩家

        if (navMeshAgent != null && navMeshAgent.isActiveAndEnabled && navMeshAgent.isOnNavMesh)
        {
            navMeshAgent.Warp(originalTrans);
            navMeshAgent.isStopped = false;
            navMeshAgent.ResetPath();
        }

        EnsureHealthBar();
        if (healthBar != null)
        {
            healthBar.SetActive(true);
            if (healthBarPos != null) healthBar.transform.position = healthBarPos.position;

            HealthBarUI bar = healthBar.GetComponent<HealthBarUI>();
            if (bar != null) bar.UpdateHealthBar(1f);
        }
    }

    /// <summary>
    /// 兜底保护：不管这个对象是怎么销毁的，都要确保状态机停止。
    /// </summary>
    protected virtual void OnDestroy()
    {
        try
        {
            stateMachine?.Stop();
        }
        catch
        {
            // 场景卸载或管理器销毁后，忽略此操作/忽略该对象
        }
    }

#if UNITY_EDITOR
    // 选中敌人时在 Scene 视图画出判定范围，方便调参
    private void OnDrawGizmosSelected()
    {
        Vector3 center = transform.position + transform.forward * hitForward + Vector3.up * hitHeight;
        Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.7f);
        Gizmos.DrawWireSphere(center, hitRadius);
    }
#endif

    /// <summary>
    /// 播放动画
    /// </summary>
    /// <param name="animationName">动画名称</param>
    /// <param name="transition">过渡时间</param>
    /// <param name="layer">动画层级</param>
    public void PlayStateAnimation(string animationName, float transition = 0.25f, int layer = 0)
    {
        animator.CrossFadeInFixedTime(animationName, transition, layer);//方法体实现
    }
}
