using UnityEngine;

/// <summary>
/// 消耗品的使用逻辑：把物品效果作用在**全队角色**（包括没登场的后台角色）身上，然后从背包扣掉 1 个。
///
/// bag.json 里支持的消耗品效果：
///   hp        立即回复全队这么多血量（不超过各自上限）
///   buffatk   临时提升全队攻击力（配合 bufftime 使用）
///   bufftime  上面那个加成持续多少秒
/// </summary>
public static class ConsumableUse
{
    /// <summary>使用一个消耗品（作用全队）。返回是否真的生效了。</summary>
    public static bool UseOnTeam(int itemId)
    {
        return ApplyToTeam(itemId, true);
    }

    /// <summary>
    /// 只把效果作用在全队身上，**不扣背包**。
    /// 背包窗口用这个：它知道玩家点的是哪一堆（uid），自己按 uid 扣，才不会扣错格子。
    /// </summary>
    public static bool ApplyToTeam(int itemId)
    {
        return ApplyToTeam(itemId, false);
    }

    private static bool ApplyToTeam(int itemId, bool consume)
    {
        ItemInfo info = DateManager.Instance.GetItme(itemId);
        if (info == null || !info.IsConsumable) return false;

        bool hasEffect = info.hp != 0 || (info.buffatk != 0 && info.bufftime > 0f);
        if (!hasEffect)
        {
            Debug.LogWarning("[消耗品] " + info.itemname + " 没有配置任何效果（hp / buffatk + bufftime 都是 0）");
            return false;
        }

        // 场景里的真角色（Game 场景）—— 跳开角色面板的展示克隆（名字带 _Preview）
        CharacterStats[] all = Object.FindObjectsByType<CharacterStats>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        int live = 0;
        for (int i = 0; i < all.Length; i++)
        {
            CharacterStats s = all[i];
            if (s == null) continue;
            if (s.gameObject.name.EndsWith("_Preview")) continue;

            live++;

            if (info.hp != 0)
                s.currentHp = Mathf.Min(s.TotalMaxHp, s.currentHp + info.hp);

            if (info.buffatk != 0 && info.bufftime > 0f)
                s.ApplyAtkBuff(info.buffatk, info.bufftime);
        }

        // 场景里一个角色实例都没有 → 说明是在主菜单（GameStart）用的，
        // 那就把效果作用在**存档里的角色**身上，这样两个场景点「使用」的结果一致。
        if (live == 0 && !ApplyToSavedTeam(info))
        {
            Debug.LogWarning("[消耗品] " + info.itemname + " 在主菜单用不了（存档里没有角色，"
                             + "或者这件东西只有临时增益 —— 临时增益必须进游戏里用）");
            return false;   // 没生效就不扣，免得白扔一个
        }

        if (consume) BagModel.Instance.RemoveItem(itemId, 1);

        Debug.Log("[消耗品] 全队使用了「" + info.itemname + "」"
                  + (info.hp != 0 ? "  回复血量 +" + info.hp : "")
                  + (info.buffatk != 0 ? "  攻击力 +" + info.buffatk + "（" + info.bufftime + " 秒）" : ""));
        return true;
    }

    /// <summary>
    /// 主菜单专用：作用在存档里的角色身上（回血 + 存回文件）。
    /// 临时增益（buffatk）是运行时效果，存档里没有地方放，所以只处理回血。
    /// 返回是否真的生效了。
    /// </summary>
    private static bool ApplyToSavedTeam(ItemInfo info)
    {
        if (info == null || info.hp == 0) return false;

        SaveManager sm = SaveManager.Instance;
        if (sm == null) return false;

        SaveData data = sm.CachedData;
        if (data == null) data = sm.ReadSaveDataFromFile();
        if (data == null || data.characters == null || data.characters.Count == 0) return false;

        for (int i = 0; i < data.characters.Count; i++)
        {
            CharacterSaveData c = data.characters[i];
            if (c == null) continue;

            float max = Mathf.Max(1f, c.totalMaxHp);
            c.currentHp = Mathf.Min(max, c.currentHp + info.hp);
        }

        sm.SaveCachedData();
        return true;
    }
}
