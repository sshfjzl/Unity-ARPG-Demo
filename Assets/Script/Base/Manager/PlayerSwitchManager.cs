using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 角色切换管理器：挂在 Player 父物体上（父物体只做管理与输入）。
/// 每个子角色 = 完整单位（PlayerModol + 移动 + 物理 + Animator + CharacterStats）。
/// 切换 = 激活/失活子角色 + 全局引用指向激活角色；
/// 未激活角色每帧镜像当前角色的站位，切换瞬间零位移、不闪白。
/// </summary>
public class PlayerSwitchManager : MonoBehaviour
{
    [Header("角色槽位（1~4；不填自动收集子物体上的 PlayerModol）")]
    public List<PlayerModol> slots = new List<PlayerModol>();

    public int currentIndex = 0;

    void Start()
    {
        if (slots.Count == 0 || slots[0] == null)
        {
            slots.Clear();
            foreach (PlayerModol pm in GetComponentsInChildren<PlayerModol>(true))
                slots.Add(pm);
        }

        int initial = FindActiveIndex();
        if (initial < 0) initial = FindFirstAliveIndex();
        if (initial < 0)
        {
            Debug.LogError("PlayerSwitchManager：没有可用角色！");
            return;
        }

        for (int i = 0; i < slots.Count; i++)
            if (slots[i] != null && i != initial)
                slots[i].DeactivateCharacter();

        SwitchTo(initial);
    }

    void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.digit1Key.wasPressedThisFrame) TrySwitch(0);
            else if (kb.digit2Key.wasPressedThisFrame) TrySwitch(1);
            else if (kb.digit3Key.wasPressedThisFrame) TrySwitch(2);
            else if (kb.digit4Key.wasPressedThisFrame) TrySwitch(3);
        }

        PlayerModol cur = GetCurrent();
        if (cur != null && cur.IsDead())
        {
            HandleCurrentDeath();
        }
        // 未激活角色平时就停靠在当前角色位置（不可见状态下摆位，切换零位移）
        ParkInactiveCharacters();
    }

    PlayerModol GetCurrent()
    {
        if (currentIndex < 0 || currentIndex >= slots.Count) return null;
        return slots[currentIndex];
    }

    void TrySwitch(int index)
    {
        if (index == currentIndex || index < 0 || index >= slots.Count) return;
        PlayerModol target = slots[index];
        if (target == null || target.IsDead()) return; // 空槽/死亡 → 保持当前
        SwitchTo(index);
    }

    /// <summary>切换到第 index 个角色（读档时也会调用，所以是 public）</summary>
    public void SwitchTo(int index)
    {
        PlayerModol prev = GetCurrent();
        if (prev != null) prev.DeactivateCharacter();

        currentIndex = index;
        PlayerModol next = slots[index];
        if (next == null)
        {
            Debug.LogError("PlayerSwitchManager：槽位 " + index + " 为空！");
            return;
        }

        // 新角色已被每帧 ParkInactiveCharacters 停靠在正确位置，这里只做激活
        next.ActivateCharacter();

        // 把上一个角色的奔跑状态和瞬时速度接过来，否则新角色会掉回走路速度
        // （奔跑状态存在每个角色自己的 SimplePlayerMovement 里，不接过来就丢了）
        SimplePlayerMovement prevMv = prev != null ? prev.GetComponent<SimplePlayerMovement>() : null;
        SimplePlayerMovement nextMv = next.GetComponent<SimplePlayerMovement>();
        if (nextMv != null) nextMv.InheritMoveState(prevMv);

        if (PlayerControl.Instance != null)
            PlayerControl.Instance.currentPlayerModol = next;
        if (GameManager.Instance != null)
            GameManager.Instance.playerModol = next;

        // 通知场上所有敌人：换人了，重新索敌（否则敌人可能还在盯着上一个角色）
        EnemyBase[] enemies = FindObjectsByType<EnemyBase>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < enemies.Length; i++)
        {
            if (enemies[i] != null) enemies[i].OnPlayerSwitched();
        }

        Debug.Log("切换到角色 " + (index + 1) + "：" + next.name);
    }

    /// <summary>
    /// 角色碰撞体的脚底高度（碰撞体须处于激活状态时调用）
    /// </summary>
    float GetColliderBottomY(PlayerModol ch)
    {
        Collider col = GetLowestCollider(ch);
        return col != null ? col.bounds.min.y : ch.transform.position.y;
    }

    Collider GetLowestCollider(PlayerModol ch)
    {
        Collider[] cols = ch.GetComponentsInChildren<Collider>(true);
        Collider lowest = null;
        float minY = float.MaxValue;
        foreach (Collider col in cols)
        {
            if (col != null && !col.isTrigger && col.bounds.min.y < minY)
            {
                minY = col.bounds.min.y;
                lowest = col;
            }
        }
        return lowest;
    }

    int FindActiveIndex()
    {
        for (int i = 0; i < slots.Count; i++)
            if (slots[i] != null && slots[i].gameObject.activeSelf && !slots[i].IsDead())
                return i;
        return -1;
    }

    int FindFirstAliveIndex()
    {
        for (int i = 0; i < slots.Count; i++)
            if (slots[i] != null && !slots[i].IsDead())
                return i;
        return -1;
    }

    void HandleCurrentDeath()
    {
        PlayerModol dead = GetCurrent();
        if (dead != null) dead.DeactivateCharacter();

        for (int step = 1; step <= slots.Count; step++)
        {
            int next = (currentIndex + step) % slots.Count;
            if (slots[next] != null && !slots[next].IsDead())
            {
                SwitchTo(next);
                return;
            }
        }
        Debug.Log("所有角色都已阵亡！");
    }

    /// <summary>
    /// 让未激活角色停靠在当前角色位置（脚底对齐）。
    /// 用缓存的 FeetOffset，不读失活碰撞体的 bounds，切换前就已就位。
    /// </summary>
    void ParkInactiveCharacters()
    {
        PlayerModol active = GetCurrent();
        if (active == null) return;

        float activeBottom = active.transform.position.y - active.FeetOffset;
        Vector3 ap = active.transform.position;
        foreach (PlayerModol c in slots)
        {
            if (c == null || c == active || c.gameObject.activeSelf) continue;
            c.transform.position = new Vector3(ap.x, activeBottom + c.FeetOffset, ap.z);
            c.transform.rotation = active.transform.rotation;
        }
    }
}
