using UnityEngine;

/// <summary>
/// 装备部位（4 种，和环绕角色的 4 个装备按钮一一对应）。
/// 编号和 bag.json 里的 equipslot 一致：0 护甲 / 1 武器 / 2 头盔 / 3 饰品。
/// </summary>
public enum EquipSlot
{
    Armor = 0,      // 护甲
    Weapon = 1,     // 武器
    Helmet = 2,     // 头盔
    Accessory = 3   // 饰品
}

/// <summary>
/// 一个角色的装备（挂在每个角色身上，和 CharacterStats 放一起）。
///
/// ★ 4 个部位存的是**背包里那一件的 uid**（不是 itemid），-1 = 该部位空着。
///   为什么要用 uid：itemid 只能说明「这是铁剑」，说明不了「是哪一把铁剑」。
///   存 uid 之后，背包里两把同 id 的铁剑就是两件独立的东西，
///   第一把穿在 canhong 身上时，第二把照样显示「未被穿戴」，可以再穿给 kfk。
///
///   属性加成由 CharacterStats 读 uid → itemid → bag.json 算出来。
/// </summary>
[DisallowMultipleComponent]
public class CharacterEquipment : MonoBehaviour
{
    public const int SlotCount = 4;

    [Tooltip("4 个部位当前穿的装备 uid（-1 = 空）。看看就行，别手动填；穿装备走 Equip()")]
    public int[] equipped = new int[SlotCount] { -1, -1, -1, -1 };

    /// <summary>该部位穿的装备 uid（没有就是 -1）</summary>
    public int GetUid(EquipSlot slot) { return GetUid((int)slot); }

    public int GetUid(int slot)
    {
        if (equipped == null || slot < 0 || slot >= equipped.Length) return -1;
        return equipped[slot];
    }

    /// <summary>该部位穿的装备的 itemid（属性查表用；没有就是 -1）</summary>
    public int GetItemId(EquipSlot slot) { return GetItemId((int)slot); }

    public int GetItemId(int slot)
    {
        int stored = GetUid(slot);
        if (stored < 0) return -1;

        int id = BagModel.ResolveEquippedItemId(stored);
        if (id < 0)
        {
            // 背包里已经没有这一件了（数据被删过 / 旧存档对不上）→ 当空槽处理
            return -1;
        }
        return id;
    }

    /// <summary>该部位现在穿的物品（没有就返回 null）</summary>
    public ItemInfo GetItem(EquipSlot slot)
    {
        int id = GetItemId(slot);
        return id < 0 ? null : DateManager.Instance.GetItme(id);
    }

    /// <summary>
    /// 穿上背包里的某一件装备（参数是 uid，不是 itemid）。
    /// 会自动放进它对应的部位，并把别的角色身上「同一件」拆下来。返回是否成功。
    /// </summary>
    public bool Equip(int uid)
    {
        int itemId = BagModel.ResolveEquippedItemId(uid);
        if (itemId < 0)
        {
            Debug.LogWarning("[装备] 背包里找不到 uid = " + uid + " 的这一件，穿不上");
            return false;
        }

        ItemInfo info = DateManager.Instance.GetItme(itemId);
        if (info == null)
        {
            Debug.LogWarning("[装备] 物品表里没有 itemid = " + itemId);
            return false;
        }

        if (info.equipslot < 0 || info.equipslot >= SlotCount)
        {
            Debug.LogWarning("[装备] " + info.itemname + " 不是装备（bag.json 里没填 equipslot）");
            return false;
        }

        // ★ 一件装备只能被一个角色穿戴：先把别的地方穿的**这一件**卸下来
        CharacterEquipment owner = FindOwner(uid);
        if (owner != null && owner != this)
        {
            owner.UnequipSlotOf(uid);
        }

        EnsureArray();
        equipped[info.equipslot] = uid;
        return true;
    }

    /// <summary>把「身上穿着的这一件」卸下来（参数是 uid）</summary>
    public void UnequipSlotOf(int uid)
    {
        EnsureArray();
        for (int i = 0; i < equipped.Length; i++)
        {
            if (equipped[i] == uid) equipped[i] = -1;
        }
    }

    /// <summary>这一件装备（uid）是不是穿在自己身上</summary>
    public bool IsWearing(int uid)
    {
        if (equipped == null) return false;
        for (int i = 0; i < equipped.Length; i++)
        {
            if (equipped[i] == uid) return true;
        }
        return false;
    }

    /// <summary>
    /// 全场景找出「正在穿这一件装备」的角色（包括没登场的角色）。参数是 uid。
    /// 找不到就返回 null。角色面板用它判断"已被谁穿戴"。
    /// </summary>
    public static CharacterEquipment FindOwner(int uid)
    {
        if (uid < 0) return null;

        CharacterEquipment[] all = FindObjectsByType<CharacterEquipment>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            CharacterEquipment eq = all[i];
            if (eq == null) continue;

            // 跳过角色面板里的“展示用克隆”
            if (eq.gameObject.name.EndsWith("_Preview")) continue;

            if (eq.IsWearing(uid)) return eq;
        }
        return null;
    }

    /// <summary>
    /// 场景里找不到穿戴者时的兜底：去**存档数据**里找这一件装备穿在谁身上。
    ///
    /// 主菜单（GameStart）场景里没有角色实例，装备状态只能看存档；
    /// 有了它，两个场景的背包简介显示才是一样的（不然主菜单永远显示「未被穿戴」）。
    /// 找不到返回 null。
    /// </summary>
    public static string FindSaveOwnerName(int uid)
    {
        if (uid < 0) return null;
        if (SaveManager.Instance == null) return null;

        SaveData data = SaveManager.Instance.CachedData;
        if (data == null) data = SaveManager.Instance.ReadSaveDataFromFile();
        if (data == null || data.characters == null) return null;

        for (int i = 0; i < data.characters.Count; i++)
        {
            CharacterSaveData c = data.characters[i];
            if (c == null || c.equipped == null) continue;

            for (int k = 0; k < c.equipped.Length; k++)
                if (c.equipped[k] == uid) return c.name;
        }
        return null;
    }

    public void Unequip(EquipSlot slot)
    {
        EnsureArray();
        equipped[(int)slot] = -1;
    }

    public void Clear()
    {
        equipped = new int[SlotCount] { -1, -1, -1, -1 };
    }

    private void EnsureArray()
    {
        if (equipped != null && equipped.Length == SlotCount) return;

        int[] old = equipped;
        equipped = new int[SlotCount] { -1, -1, -1, -1 };
        if (old != null)
        {
            for (int i = 0; i < SlotCount && i < old.Length; i++) equipped[i] = old[i];
        }
    }
}
