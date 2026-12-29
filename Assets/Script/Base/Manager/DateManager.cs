using Newtonsoft.Json;
using UnityEngine;
using System.Collections.Generic;
using System.IO;



public enum ItemSortEnum
{
    equip,
    consumable
}
public class ItemInfo
{
    public string itemname;
    public int itemid;
    public int itemsortIndex;
    public string itemdesc;
    public string itemspname;
    public int itemcount;
    public int hp;                 // 消耗品：回血量（留 0 = 不回血）

    [Tooltip("物品分类：0 装备 / 1 消耗品")]
    public int itemkind = 1;

    [Tooltip("消耗品：使用后临时提升全队攻击力（留 0 = 没有这个效果）")]
    public int buffatk;
    [Tooltip("消耗品：上面的攻击力加成持续多少秒")]
    public float bufftime;

    /// <summary>是不是装备（bag.json 里 itemkind = 0，或者填了 equipslot）</summary>
    public bool IsEquip { get { return itemkind == 0 || equipslot >= 0; } }
    public bool IsConsumable { get { return !IsEquip; } }

    // ---------- 数值加成（直接相加）----------
    public int maxhp;
    public int defense;
    public int atk;
    public int crit;
    public int critdamage;

    // ---------- 百分比加成（名字后缀 pre，计算时先 ÷100）----------
    public int maxhppre;
    public int defensepre;
    public int atkpre;
    public int critpre;
    public int critdamagepre;

    // ---------- 特殊直白加成（并进初始值，一起参与百分比）----------
    public int maxhpspecial;
    public int defensespecial;
    public int atkspecial;
    public int critspecial;
    public int critdamagespecial;

    // 兼容另一种写法：specialXxx（等价于上面的 xxxspecial；两种都填会相加）
    public int specialMaxHp;
    public int specialDefense;
    public int specialAtk;
    public int specialCrit;
    public int specialCritDamage;

    // 脚本实际读取用这几个（把两种写法合起来）
    public int SPAtk { get { return atkspecial + specialAtk; } }
    public int SPDefense { get { return defensespecial + specialDefense; } }
    public int SPMaxHp { get { return maxhpspecial + specialMaxHp; } }
    public int SPCrit { get { return critspecial + specialCrit; } }
    public int SPCritDamage { get { return critdamagespecial + specialCritDamage; } }

    [Tooltip("装备部位：0 护甲 / 1 武器 / 2 头盔 / 3 饰品；-1 = 不是装备")]
    public int equipslot = -1;

    public ItemInfo() { }

    public ItemInfo(ItemInfo itme)
    {
        itemcount = 1;
        this.itemname = itme.itemname;
        this.itemid = itme.itemid;
        this.itemsortIndex = itme.itemsortIndex;
        this.itemdesc = itme.itemdesc;
        this.itemspname = itme.itemspname;
        this.equipslot = itme.equipslot;

        // ⚠ 新加的字段也要一起复制！
        //    背包格子用的是这个复制出来的对象，漏掉的话会出现
        //    「itemkind 全是默认值 → 分类显示错乱」「属性全是 0 → 简介没内容」
        this.itemkind = itme.itemkind;
        this.hp = itme.hp;
        this.buffatk = itme.buffatk;
        this.bufftime = itme.bufftime;

        this.maxhp = itme.maxhp;
        this.defense = itme.defense;
        this.atk = itme.atk;
        this.crit = itme.crit;
        this.critdamage = itme.critdamage;

        this.maxhppre = itme.maxhppre;
        this.defensepre = itme.defensepre;
        this.atkpre = itme.atkpre;
        this.critpre = itme.critpre;
        this.critdamagepre = itme.critdamagepre;

        this.maxhpspecial = itme.maxhpspecial;
        this.defensespecial = itme.defensespecial;
        this.atkspecial = itme.atkspecial;
        this.critspecial = itme.critspecial;
        this.critdamagespecial = itme.critdamagespecial;

        this.specialMaxHp = itme.specialMaxHp;
        this.specialDefense = itme.specialDefense;
        this.specialAtk = itme.specialAtk;
        this.specialCrit = itme.specialCrit;
        this.specialCritDamage = itme.specialCritDamage;
    }
    public ItemSortEnum itmesortenum
    {
        get
        {
            return (ItemSortEnum)itemsortIndex;
        }
    }
}


public class DateManager : SingleTon<DateManager>
{
    List<ItemInfo> itemInfoList;

    public void Initial()
    {
        string filepath = Application.streamingAssetsPath + "/bag.json";
        try
        {
            //读取json数据并反序列化
            string jsondate = File.ReadAllText(filepath);
            itemInfoList = JsonConvert.DeserializeObject<List<ItemInfo>>(jsondate);
            Debug.Log("物品表读取完成，共 " + (itemInfoList != null ? itemInfoList.Count : 0) + " 件：" + filepath);
        }
        catch (System.Exception e)
        {
            itemInfoList = new List<ItemInfo>();
            Debug.LogError("读取物品表失败（" + filepath + "）：" + e.Message);
        }
    }

    /// <summary>整张物品表（只读，方便调试/做掉落下拉）</summary>
    public List<ItemInfo> AllItems { get { return itemInfoList; } }

    public ItemInfo GetItme(int id)
    {
        if (itemInfoList == null) return null;

        for(int i = 0;i < itemInfoList.Count; i++)
        {
            if (itemInfoList[i].itemid == id)
            {
                return itemInfoList[i];
            }
        }

        return null;
    }
    public ItemInfo GetNewItem(int id)
    {
        ItemInfo originItmeInfoList = GetItme(id);
        if (originItmeInfoList == null)
        {
            Debug.LogWarning("物品表里没有 itemid = " + id + " 的物品");
            return null;
        }
        ItemInfo newItmeInfoList = new ItemInfo(originItmeInfoList);
        return newItmeInfoList;
    }
}
