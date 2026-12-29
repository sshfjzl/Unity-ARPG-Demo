using UnityEngine;

/// <summary>
/// 可受伤接口：玩家、敌人、可破坏物都可以实现
/// </summary>
public interface IDamageable
{
    /// <param name="damage">伤害量</param>
    /// <param name="hitPoint">命中点（以后做特效用）</param>
    /// <param name="hitDirection">伤害方向（以后做击退用）</param>
    void TakeDamage(float damage, Vector3 hitPoint, Vector3 hitDirection);
}