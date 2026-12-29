using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 背包里的一堆物品（存档用的最小结构：只需要 id 和数量）
///
/// ★ uid：这一堆东西在背包里的唯一编号。
///   itemid 只是「这是什么东西」（比如「铁剑」），两把铁剑的 itemid 是一样的；
///   uid 才是「这一件」（第一把铁剑 / 第二把铁剑）。
///   装备穿戴记录存的就是 uid，所以同 id 的两把剑可以分别穿在两个人身上。
/// </summary>
[System.Serializable]
public class BagItem
{
    public int itemid;
    public int count;
    public int uid;

    public BagItem() { }
    public BagItem(int id, int c) { itemid = id; count = c; }
    public BagItem(int id, int c, int u) { itemid = id; count = c; uid = u; }
}

/// <summary>
/// 背包数据（纯数据，不依赖 UI）。
///
/// 为什么单独做一份：
///   击杀掉落、拾取都往这里加，背包窗口只是"把这里的数据显示出来"。
///   这样背包没打开过也能正常收货，存档也只需要存这一份数据。
/// </summary>
public class BagModel : SingleTon<BagModel>
{
    private readonly List<BagItem> items = new List<BagItem>();

    /// <summary>
    /// uid 从这个数开始往上发。
    /// 旧存档里装备栏存的是 itemid（数值都很小），用这个基数就能一眼分清"旧格式"和"uid"。
    /// </summary>
    public const int UidBase = 100000;

    private int nextUid = UidBase;

    /// <summary>背包格子数上限（BagWnd 创建时按预制体里的格子数写入）</summary>
    public int Capacity { get; set; } = 60;

    /// <summary>当前背包里的物品（顺序 = 格子顺序）</summary>
    public List<BagItem> Items { get { return items; } }

    //=========================================================
    // uid 工具（静态，别的脚本不用拿 Instance 也能查）
    //=========================================================

    /// <summary>按 uid 找背包里的那一件（找不到返回 null）</summary>
    public static BagItem FindByUid(int uid)
    {
        if (uid < 0) return null;

        BagModel m = Instance;
        if (m == null) return null;

        for (int i = 0; i < m.items.Count; i++)
            if (m.items[i].uid == uid) return m.items[i];

        return null;
    }

    /// <summary>uid → itemid（找不到返回 -1）</summary>
    public static int ItemIdOfUid(int uid)
    {
        BagItem it = FindByUid(uid);
        return (it != null) ? it.itemid : -1;
    }

    /// <summary>
    /// 「装备栏里存的那个数」→ itemid。
    /// 新存档存的是 uid，老存档存的是 itemid，这里两种都认。
    /// 找不到就返回 -1。
    /// </summary>
    public static int ResolveEquippedItemId(int stored)
    {
        if (stored < 0) return -1;

        // 1) 先当 uid 查（新存档）
        int id = ItemIdOfUid(stored);
        if (id >= 0) return id;

        // 2) 老存档：这里存的本来就是 itemid，物品表里能查到就是它
        if (stored < UidBase
            && DateManager.Instance != null
            && DateManager.Instance.GetItme(stored) != null)
        {
            return stored;
        }

        return -1;
    }

    /// <summary>
    /// 按 itemid 找一件「还没被别人占用的」背包物品，返回它的 uid（找不到返回 -1）。
    /// 旧存档迁移时用：老存档只记了 itemid，得挑一件具体的出来。
    /// </summary>
    public static int FindFreeUidByItemId(int itemId, System.Collections.Generic.HashSet<int> used)
    {
        BagModel m = Instance;
        if (m == null) return -1;

        for (int i = 0; i < m.items.Count; i++)
        {
            BagItem it = m.items[i];
            if (it.itemid != itemId) continue;
            if (used != null && used.Contains(it.uid)) continue;
            return it.uid;
        }
        return -1;
    }

    /// <summary>发一个新的 uid（保证不和背包里已有的重复）</summary>
    private int NextUid()
    {
        if (nextUid < UidBase) nextUid = UidBase;

        while (true)
        {
            int candidate = nextUid++;
            if (FindByUid(candidate) == null) return candidate;
        }
    }

    /// <summary>读档 / 手动塞数据后，把 nextUid 顶到所有已有 uid 之上，避免发重号</summary>
    private void SyncNextUid()
    {
        int max = UidBase - 1;
        for (int i = 0; i < items.Count; i++)
            if (items[i].uid > max) max = items[i].uid;

        nextUid = max + 1;
    }

    /// <summary>
    /// 加物品（击杀掉落 / 拾取都走这里）。返回是否加成功。
    /// </summary>
    public bool AddItem(int itemId, int count = 1)
    {
        if (count <= 0) return false;

        ItemInfo template = DateManager.Instance.GetItme(itemId);
        if (template == null)
        {
            Debug.LogWarning("[背包] 没有 itemid = " + itemId + " 的物品，检查 Assets/StreamingAssets/bag.json");
            return false;
        }

        // 可叠加的（消耗品）先找同 id 的格子累加；装备不叠加（一件占一格）
        if (template.IsConsumable)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].itemid == itemId)
                {
                    items[i].count += count;
                    if (items[i].uid < UidBase) items[i].uid = NextUid();   // 兜底：老数据没 uid
                    NotifyChanged();
                    return true;
                }
            }
        }
        else
        {
            // 装备：每件单独占一格（不找同类格子），所以每一件都会拿到自己的 uid
        }

        if (items.Count >= Capacity)
        {
            Debug.LogWarning("[背包] 已满（" + Capacity + " 格），" + template.itemname + " 没能放进去");
            return false;
        }

        items.Add(new BagItem(itemId, count, NextUid()));
        NotifyChanged();
        return true;
    }

    /// <summary>
    /// 按 uid 扣掉一件东西（消耗品使用后调用，保证扣的是「点开的那一堆」）。
    /// 返回实际扣掉的数量。
    /// </summary>
    public int RemoveByUid(int uid, int count = 1)
    {
        if (uid < 0 || count <= 0) return 0;

        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].uid != uid) continue;

            int take = Mathf.Min(count, items[i].count);
            items[i].count -= take;
            if (items[i].count <= 0) items.RemoveAt(i);

            NotifyChanged();
            return take;
        }
        return 0;
    }

    /// <summary>从背包里扣掉指定数量的物品（消耗品使用后调用）。返回实际扣掉的数量。</summary>
    public int RemoveItem(int itemId, int count = 1)
    {
        if (count <= 0) return 0;

        int removed = 0;
        for (int i = items.Count - 1; i >= 0 && removed < count; i--)
        {
            if (items[i].itemid != itemId) continue;

            int take = Mathf.Min(count - removed, items[i].count);
            items[i].count -= take;
            removed += take;
            if (items[i].count <= 0) items.RemoveAt(i);
        }

        if (removed > 0) NotifyChanged();
        return removed;
    }

    /// <summary>读档用：直接替换整份背包数据</summary>
    public void LoadFrom(List<BagItem> data)
    {
        items.Clear();
        nextUid = UidBase;

        if (data != null)
        {
            for (int i = 0; i < data.Count; i++)
            {
                BagItem it = data[i];
                if (it == null || it.count <= 0) continue;

                // 老存档没有 uid → 现在补一个，并且写回传进来的那份数据，
                // 这样 CharacterSaveData.equipped 里的 uid 和存档里的 uid 永远对得上
                if (it.uid < UidBase) it.uid = NextUid();

                items.Add(new BagItem(it.itemid, it.count, it.uid));
            }
        }
        SyncNextUid();
        NotifyChanged(false);   // 读档时不要再回写存档，避免把刚读出来的数据覆盖掉
    }

    /// <summary>存档用：导出一份可序列化的副本</summary>
    public List<BagItem> ToSaveList()
    {
        List<BagItem> copy = new List<BagItem>();
        for (int i = 0; i < items.Count; i++)
            copy.Add(new BagItem(items[i].itemid, items[i].count, items[i].uid));
        return copy;
    }

    public void Clear()
    {
        items.Clear();
        NotifyChanged();
    }

    /// <summary>背包数据变了：刷新已经打开的背包窗口，并顺手存一次档</summary>
    private void NotifyChanged(bool save = true)
    {
        WndManager wnd = WndManager.Instance;
        if (wnd != null && wnd.IsInitialized)
        {
            BagWnd bag = wnd.GetWnd<BagWnd>();
            if (bag != null) bag.RefreshSlots();
        }

        if (save && SaveManager.Instance != null) SaveManager.Instance.SaveGame();
    }
}
