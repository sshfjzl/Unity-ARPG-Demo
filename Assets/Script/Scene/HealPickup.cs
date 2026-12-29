using UnityEngine;

/// <summary>
/// 挂在场景里的「回血小物件」上：
///   玩家（Player 层）走进检测范围 → 把他和他的后台角色全部回满血。
///
/// 不需要你额外加 Collider —— 脚本自己按半径检测（Scene 视图里选中本物体会画出范围圈）。
/// </summary>
[DisallowMultipleComponent]
public class HealPickup : MonoBehaviour
{
    [Header("检测范围")]
    [Tooltip("半径：玩家进入这个范围就回血（选中本物件会在 Scene 视图画出范围圈）")]
    public float radius = 3f;

    [Tooltip("哪些层算玩家。留 0 会自动用 Player 层")]
    public LayerMask playerMask;

    [Tooltip("多久检测一次（秒）。0.2 足够，不需要每帧")]
    public float checkInterval = 0.2f;

    [Header("回血对象")]
    [Tooltip("勾上：连没登场的后台角色也一起回满（你要的行为）。不勾只回检测到的那一个")]
    public bool healAllCharacters = true;

    [Tooltip("勾上：已经阵亡的角色也会被复活成满血（默认不复活，只把没死的回满）")]
    public bool reviveDead = false;

    [Header("调试")]
    public bool logHeal = false;

    private float timer;
    private readonly Collider[] buffer = new Collider[16];

    void Start()
    {
        if (playerMask.value == 0) playerMask = LayerMask.GetMask("Player");
        timer = 0f;                       // 进场景先检测一次
    }

    void Update()
    {
        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = Mathf.Max(0.02f, checkInterval);

        if (!AnyPlayerInside()) return;
        Heal();
    }

    bool AnyPlayerInside()
    {
        int n = Physics.OverlapSphereNonAlloc(transform.position, radius, buffer,
                                              playerMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            if (buffer[i] != null) return true;
        }
        return false;
    }

    void Heal()
    {
        bool healedAny = false;

        if (healAllCharacters)
        {
            // 场景里所有角色（包括失活没登场的）
            CharacterStats[] all = FindObjectsByType<CharacterStats>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (HealOne(all[i])) healedAny = true;
            }
        }
        else
        {
            // 只回检测到的那几个
            for (int i = 0; i < buffer.Length; i++)
            {
                Collider c = buffer[i];
                if (c == null) continue;

                CharacterStats s = c.GetComponentInParent<CharacterStats>();
                if (HealOne(s)) healedAny = true;
            }
        }

        if (healedAny && logHeal)
            Debug.Log("[回血] 已把角色回满（" + name + "）");
    }

    bool HealOne(CharacterStats s)
    {
        if (s == null) return false;
        if (s.isDead && !reviveDead) return false;      // 阵亡的不复活

        bool changed = false;

        if (s.currentHp < s.TotalMaxHp)
        {
            s.currentHp = s.TotalMaxHp;
            changed = true;
        }

        if (s.isDead && reviveDead)
        {
            s.isDead = false;
            changed = true;
        }

        return changed;
    }

#if UNITY_EDITOR
    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.8f);
        Gizmos.DrawWireSphere(transform.position, radius);
    }
#endif
}
