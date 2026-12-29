using UnityEngine;

/// <summary>
/// 单个角色的独立属性：初始数值 + 装备加成 + 最终属性。
///
/// 计算规则（和你要的一致）：
///     基础值 = 初始值 + 特殊直白加成（角色自带的 + 装备上的）
///     最终值 = 基础值 + 数值加成 + 基础值 × Σ百分比加成
///
///   · 百分比之间互不影响：都是拿同一个「基础值」去乘，所以把百分比相加即可；
///   · 数值加成最后加上去，不参与百分比；
///   · 特殊直白加成并进基础值，所以它也会被百分比放大。
///
/// 装备数据来自 bag.json：
///   数值加成     atk / defense / maxhp / crit / critdamage
///   百分比加成   atkpre / defensepre / maxhppre / critpre / critdamagepre（读进来先 ÷100）
///   特殊直白加成 atkspecial / defensespecial / maxhpspecial / critspecial / critdamagespecial
/// </summary>
public class CharacterStats : MonoBehaviour
{
    [Header("初始血量")]
    public float maxHp = 100f;
    public float currentHp;
    public bool isDead;

    [Header("初始攻击（普通 / 重击）")]
    public float normalDamage = 25f;   // 普攻
    public float heavyDamage = 60f;    // 重击

    [Header("初始防御（受伤时从伤害里扣掉）")]
    public float defense = 0f;

    [Header("初始暴击：crit = 暴击率(%)；critdamage = 暴击伤害(%)，100 = 1 倍")]
    public float crit = 0f;
    public float critdamage = 100f;

    [Header("攻击判定参数（该角色独有）")]
    public float hitRadius = 1.8f;     // 攻击判定半径
    public float hitForward = 1.2f;    // 判定中心离玩家距离
    public float hitHeight = 0.9f;     // 判定中心高度
    public float attackRange = 1.7f;   // 突进贴脸距离
    public AttackWindow[] hitWindows;  // 该角色的多段判定窗口

    [Header("临时增益（消耗品用，运行时生效）")]
    [HideInInspector] public float buffAtk;        // 临时攻击力加成
    [HideInInspector] public float buffEndTime;    // 结束时间（Time.time）

    /// <summary>临时攻击力加成现在是否生效</summary>
    public float ActiveBuffAtk { get { return (buffAtk > 0f && Time.time < buffEndTime) ? buffAtk : 0f; } }

    /// <summary>使用消耗品时调用：临时提升攻击力（同名效果取更高值、时间取更晚）</summary>
    public void ApplyAtkBuff(float atk, float duration)
    {
        if (atk <= 0f || duration <= 0f) return;

        buffAtk = Mathf.Max(buffAtk, atk);
        buffEndTime = Mathf.Max(buffEndTime, Time.time + duration);
    }

    //=========================================================
    // 装备加成（自动读取同物体上的 CharacterEquipment）
    //=========================================================

    private CharacterEquipment equipment;

    /// <summary>装备提供的「数值加成」（直接相加）</summary>
    public int BonusAtk { get; private set; }
    public int BonusDefense { get; private set; }
    public int BonusMaxHp { get; private set; }
    public int BonusCrit { get; private set; }
    public int BonusCritDamage { get; private set; }

    /// <summary>装备提供的「百分比加成」（已经 ÷100：0.1 = 10%）</summary>
    public float PercentAtk { get; private set; }
    public float PercentDefense { get; private set; }
    public float PercentMaxHp { get; private set; }
    public float PercentCrit { get; private set; }
    public float PercentCritDamage { get; private set; }

    /// <summary>装备提供的「特殊直白加成」（并进基础值）</summary>
    public int EquipSpecialAtk { get; private set; }
    public int EquipSpecialDefense { get; private set; }
    public int EquipSpecialMaxHp { get; private set; }
    public int EquipSpecialCrit { get; private set; }
    public int EquipSpecialCritDamage { get; private set; }

    //=========================================================
    // 最终属性（伤害、血量、防御、暴击都读这些）
    //=========================================================

    // 基础值 = 角色的初始值 + 装备的「特殊直白加成」（特殊直白只有装备有）
    // 临时增益（消耗品）在最后以「数值加成」的形式加上去
    public float TotalNormalDamage { get { return CalcTotal(normalDamage + EquipSpecialAtk, BonusAtk, PercentAtk) + ActiveBuffAtk; } }
    public float TotalHeavyDamage { get { return CalcTotal(heavyDamage + EquipSpecialAtk, BonusAtk, PercentAtk) + ActiveBuffAtk; } }
    public float TotalMaxHp { get { return Mathf.Max(1f, CalcTotal(maxHp + EquipSpecialMaxHp, BonusMaxHp, PercentMaxHp)); } }
    public float TotalDefense { get { return Mathf.Max(0f, CalcTotal(defense + EquipSpecialDefense, BonusDefense, PercentDefense)); } }
    // 暴击率 / 暴击伤害：各项直接相加，且不含特殊直白加成（特殊直白只管攻击 / 生命 / 防御）
    public float TotalCrit { get { return Mathf.Max(0f, CalcPercentStat(crit, BonusCrit, PercentCrit)); } }
    public float TotalCritDamage { get { return Mathf.Max(0f, CalcPercentStat(critdamage, BonusCritDamage, PercentCritDamage)); } }

    /// <summary>攻击 / 防御 / 生命用这个：最终值 = 基础值 + 数值加成 + 基础值 × 百分比加成</summary>
    public static float CalcTotal(float baseWithSpecial, float flat, float percent)
    {
        return baseWithSpecial + flat + baseWithSpecial * percent;
    }

    /// <summary>
    /// 暴击率 / 暴击伤害用这个：它们**本身就是百分比**，所以各项直接相加 ——
    ///     初始值 + 装备的数值加成 + 装备的百分比字段（例：critpre = 10 → 直接 +10%）
    /// ⚠ 特殊直白加成**不参与**暴击率 / 暴击伤害，它只用于攻击 / 生命 / 防御。
    /// </summary>
    public static float CalcPercentStat(float baseValue, float flat, float percentFraction)
    {
        return baseValue + flat + percentFraction * 100f;
    }

    /// <summary>一件装备提供的三类加成汇总</summary>
    public struct EquipBonus
    {
        public float atk, defense, hp, crit, critDamage;           // 数值加成
        public float atkPre, defPre, hpPre, critPre, critDmgPre;   // 百分比加成（已经 ÷100）
        public float atkSp, defSp, hpSp, critSp, critDmgSp;        // 特殊直白加成
    }

    /// <summary>
    /// 按 4 个装备（存的是背包里那一件的 uid）汇总所有加成。
    /// 存档那边（GameStart 的角色面板）也用这一个函数，保证和游戏里公式完全一致。
    /// </summary>
    public static EquipBonus SumEquipment(int[] equipped)
    {
        EquipBonus b = new EquipBonus();
        if (equipped == null) return b;

        for (int i = 0; i < equipped.Length; i++)
        {
            int stored = equipped[i];
            if (stored < 0) continue;

            // 存的是 uid → 先换成 itemid 再查表（老存档里存的是 itemid，这里也认）
            int id = BagModel.ResolveEquippedItemId(stored);
            if (id < 0) continue;

            ItemInfo info = DateManager.Instance.GetItme(id);
            if (info == null) continue;

            b.atk += info.atk;
            b.defense += info.defense;
            b.hp += info.maxhp;
            b.crit += info.crit;
            b.critDamage += info.critdamage;

            b.atkPre += info.atkpre / 100f;
            b.defPre += info.defensepre / 100f;
            b.hpPre += info.maxhppre / 100f;
            b.critPre += info.critpre / 100f;
            b.critDmgPre += info.critdamagepre / 100f;

            // 特殊直白加成（同时兼容 atkspecial 和 specialAtk 两种写法）
            b.atkSp += info.SPAtk;
            b.defSp += info.SPDefense;
            b.hpSp += info.SPMaxHp;
            b.critSp += info.SPCrit;
            b.critDmgSp += info.SPCritDamage;
        }
        return b;
    }

    //=========================================================

    void Awake()
    {
        equipment = GetComponent<CharacterEquipment>();
        // 角色身上没挂 CharacterEquipment 就自动补一个（免得还要手动加组件）
        if (equipment == null) equipment = gameObject.AddComponent<CharacterEquipment>();

        currentHp = TotalMaxHp;
        RefreshEquipmentBonus();
    }

    /// <summary>重新计算装备加成（穿 / 脱装备后调用），并按新上限 clamp 当前血量</summary>
    public void RefreshEquipmentBonus()
    {
        if (equipment == null) equipment = GetComponent<CharacterEquipment>();
        if (equipment == null) equipment = gameObject.AddComponent<CharacterEquipment>();

        EquipBonus b = SumEquipment(equipment.equipped);

        BonusAtk = Mathf.RoundToInt(b.atk);
        BonusDefense = Mathf.RoundToInt(b.defense);
        BonusMaxHp = Mathf.RoundToInt(b.hp);
        BonusCrit = Mathf.RoundToInt(b.crit);
        BonusCritDamage = Mathf.RoundToInt(b.critDamage);

        PercentAtk = b.atkPre;
        PercentDefense = b.defPre;
        PercentMaxHp = b.hpPre;
        PercentCrit = b.critPre;
        PercentCritDamage = b.critDmgPre;

        EquipSpecialAtk = Mathf.RoundToInt(b.atkSp);
        EquipSpecialDefense = Mathf.RoundToInt(b.defSp);
        EquipSpecialMaxHp = Mathf.RoundToInt(b.hpSp);
        EquipSpecialCrit = Mathf.RoundToInt(b.critSp);
        EquipSpecialCritDamage = Mathf.RoundToInt(b.critDmgSp);

        if (currentHp > TotalMaxHp) currentHp = TotalMaxHp;
    }
}
