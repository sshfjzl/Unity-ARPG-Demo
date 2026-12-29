using System;

/// <summary>
/// 敌人的一个攻击动作：包含动画状态机名称及其自身的多段命中窗口。
/// 在 Inspector 中配置敌人数组上的 Attacks 数组。
/// </summary>
[Serializable]
public class AttackData
{
    /// <summary>动画状态机名称，例如 "Attack1" / "Attack2"</summary>
    public string attackName = "Attack1";

    /// <summary>此动作的命中窗口数组；为空表示使用 EnemyBase.hitWindows</summary>
    public AttackWindow[] hitWindows;

    /// <summary>此动作保持攻击状态的持续时间；0 表示使用默认值 2.5 秒</summary>
    public float duration;

    /// <summary>此动作的伤害值；0 表示使用 EnemyBase.attackDamage</summary>
    public float damage;

    /// <summary>随机选择时的权重；0 或 1 表示等概率</summary>
    public float weight = 1f;
}