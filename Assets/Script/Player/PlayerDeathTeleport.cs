using UnityEngine;

/// <summary>
/// 玩家控制的角色**全部阵亡**时：
///   ① 把角色复活（默认全体复活并回满血）
///   ② 在全局找出离玩家最近的 <see cref="TeleportPoint"/>
///   ③ 激活一个角色并把它传送到那个传送点
///      （落点 = 传送点位置 + 它自己的 Offset，默认 z-2，和地图传送用同一套规则）
///
/// 挂在常驻物体上（推荐 Player 父物体，或 Bootstrap），整个场景只挂一个。
/// </summary>
[DisallowMultipleComponent]
public class PlayerDeathTeleport : MonoBehaviour
{
    [Header("检测")]
    [Tooltip("多久检查一次「是不是全员阵亡」（秒）")]
    public float checkInterval = 0.2f;

    [Header("复活")]
    [Tooltip("勾上：全体角色一起复活。不勾只复活要上场的那个角色")]
    public bool reviveAll = true;

    [Tooltip("复活时把血回满")]
    public bool healToFull = true;

    [Header("传送")]
    [Tooltip("勾上：复活后把角色传送到离他最近的传送点。不勾就只复活")]
    public bool teleportToNearestPoint = true;

    [Header("调试")]
    public bool logEnabled = true;

    //---------------------------------------------------------

    private float timer;
    private float cooldown;

    void Update()
    {
        if (cooldown > 0f)
        {
            cooldown -= Time.deltaTime;
            return;
        }

        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = Mathf.Max(0.05f, checkInterval);

        PlayerModol[] players = FindObjectsByType<PlayerModol>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (players == null || players.Length == 0) return;

        // 还有活着的角色 → 什么都不做
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i] != null && !players[i].IsDead()) return;
        }

        HandleAllDead(players);
    }

    void HandleAllDead(PlayerModol[] players)
    {
        cooldown = 1f;          // 处理完冷却 1 秒，避免连续触发

        // ---------- ① 决定让谁上场 ----------
        PlayerSwitchManager mgr = FindAnyObjectByType<PlayerSwitchManager>(FindObjectsInactive.Include);
        PlayerModol hero = null;
        int heroIndex = -1;

        if (mgr != null && mgr.slots != null)
        {
            for (int i = 0; i < mgr.slots.Count; i++)
            {
                if (mgr.slots[i] == null) continue;
                hero = mgr.slots[i];
                heroIndex = i;
                break;
            }
        }

        if (hero == null && players.Length > 0) hero = players[0];
        if (hero == null) return;

        // ---------- ② 复活 ----------
        if (reviveAll)
        {
            for (int i = 0; i < players.Length; i++) ReviveOne(players[i]);
        }
        else
        {
            ReviveOne(hero);
        }

        // ---------- ③ 让切换管理器把角色激活起来（相机、状态机、动画都跟着切过去）----------
        if (heroIndex >= 0 && mgr != null)
        {
            mgr.SwitchTo(heroIndex);
        }
        else
        {
            hero.ActivateCharacter();
        }

        // ---------- ④ 传送到最近的传送点 ----------
        if (teleportToNearestPoint)
        {
            TeleportPoint nearest = FindNearestPoint(hero.transform.position);

            if (nearest != null)
            {
                Vector3 dest = nearest.Destination;
                Teleport(hero, dest);

                if (logEnabled)
                    Debug.Log("[死亡处理] 所有角色阵亡 → 已复活，并传送到最近的传送点「"
                              + nearest.title + "」→ " + dest);
            }
            else if (logEnabled)
            {
                Debug.LogWarning("[死亡处理] 所有角色阵亡 → 已复活，但场景里没有 TeleportPoint，没法传送。");
            }
        }
        else if (logEnabled)
        {
            Debug.Log("[死亡处理] 所有角色阵亡 → 已复活（没开传送）。");
        }
    }

    //=========================================================

    void ReviveOne(PlayerModol p)
    {
        if (p == null) return;

        CharacterStats s = p.currentStats != null ? p.currentStats : p.GetComponent<CharacterStats>();
        if (s == null) return;

        s.isDead = false;
        if (healToFull) s.currentHp = s.TotalMaxHp;
    }

    TeleportPoint FindNearestPoint(Vector3 from)
    {
        TeleportPoint[] pts = FindObjectsByType<TeleportPoint>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        TeleportPoint best = null;
        float bestDist = float.MaxValue;

        for (int i = 0; i < pts.Length; i++)
        {
            if (pts[i] == null) continue;

            float d = Vector3.Distance(from, pts[i].transform.position);
            if (d < bestDist)
            {
                bestDist = d;
                best = pts[i];
            }
        }
        return best;
    }

    void Teleport(PlayerModol hero, Vector3 dest)
    {
        if (hero == null) return;

        // 有刚体：先清速度再改位置，否则物理解算会把它拽回去
        Rigidbody rb = hero.GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.position = dest;
        }
        hero.transform.position = dest;

        SimplePlayerMovement mv = hero.GetComponent<SimplePlayerMovement>();
        if (mv != null) mv.ForceGroundedRefresh();
    }
}
