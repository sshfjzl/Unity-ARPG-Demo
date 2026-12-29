using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class BagWnd : BaseWnd
{
    private List<BagSlots> allSlots;

    private Text detailName;
    private Text detailDesc;
    private Text detailFiction;
    private Image detailIcon;

    [Header("物品分类（左侧按钮控制）")]
    [Tooltip("当前显示的分类：0 装备 / 1 消耗品（打开背包默认显示消耗品）")]
    public int currentKind = 1;

    [Header("简介面板（预先做好后拖进来）")]
    [Tooltip("属性文本：放在可滚动区域里（ScrollRect + Content Size Fitter）就能滚轮滚动")]
    public Text detailStats;

    [Tooltip("下部操作区：消耗品显示「使用」按钮，装备显示穿戴状态 —— 固定在原位，不参与滚动")]
    public GameObject detailActionRoot;
    public Button detailActionButton;
    public Text detailActionLabel;
    public Text detailStatus;

    [Header("简介滚动（想自己摆位置时用）")]
    [Tooltip("简介的 Content（滚动内容的父物体）。留空自动取 Fiction 的父物体")]
    public RectTransform detailContent;
    [Tooltip("属性文本 Fiction 的 RectTransform（留空自动取）")]
    public RectTransform detailFictionRect;
    [Tooltip("属性文本下面留多少余量")]
    public float detailBottomPadding = 20f;

    private int detailItemId = -1;     // 当前简介显示的物品 id（查表用）
    private int detailUid = -1;        // 当前简介对应的是背包里的哪一件（装备穿戴判定 / 消耗品扣数量用它）

    public static bool IsOpen { get; set; }
    public bool IsActive { get; private set; }
    public override void Initial()
    {
        // 兼容两种结构：直接挂在根节点下，或挂在 Content（等比缩放容器）下
        Transform contentRoot = SelfTransform.Find("Content");
        Transform root = contentRoot != null ? contentRoot : SelfTransform;

        allSlots = new List<BagSlots>();
        Transform slotRoot = root.Find("Slots/Viewport/Content");
        if (slotRoot != null)
        {
            for (int i = 0; i < slotRoot.childCount; i++)
            {
                GameObject tmpSlot = slotRoot.GetChild(i).gameObject;
                BagSlots bagSlots = tmpSlot.GetComponent<BagSlots>();
                if (bagSlots == null) bagSlots = tmpSlot.AddComponent<BagSlots>();
                bagSlots.Initial(i);
                allSlots.Add(bagSlots);
            }
        }
        else
        {
            Debug.LogWarning("BagWnd：没找到 Slots 节点");
        }
        IsActive = false;

        // 把格子数告诉背包数据模型，再把已有的数据渲染出来
        // （背包数据存在 BagModel 里，这样背包没打开过也能正常收货）
        if (allSlots.Count > 0) BagModel.Instance.Capacity = allSlots.Count;
        RefreshSlots();

        if (detailActionButton != null)
        {
            detailActionButton.onClick.RemoveAllListeners();
            detailActionButton.onClick.AddListener(UseDetailItem);
        }

        // 简介面板：工程里实际命名为 Info（同时兼容 DetailPanel）
        Transform detailRoot = root.Find("DetailPanel");
        if (detailRoot == null) detailRoot = root.Find("Info");
        if (detailRoot != null)
        {
            // 名称/描述/说明/图标：递归按名字找，并兼容几种常见命名
            // （放进 ScrollArea 的 Content 之后就不是直接子物体了，所以必须递归找）
            detailName = FindDeepText(detailRoot, "Name");
            if (detailName == null) detailName = FindDeepText(detailRoot, "Title");

            detailDesc = FindDeepText(detailRoot, "Desc");
            detailFiction = FindDeepText(detailRoot, "Fiction");

            Transform iconT = FindDeep(detailRoot, "Icon");
            if (iconT == null) iconT = FindDeep(detailRoot, "workImage");
            detailIcon = (iconT != null) ? iconT.GetComponent<Image>() : null;

            // 新增部件：Inspector 里拖了就用拖的，没拖就按名字自动找
            // （Stats / Status / BottomArea(或 ActionArea、UseArea) + 里面的 Button）
            if (detailStats == null) detailStats = FindDeepText(detailRoot, "Stats");
            if (detailStatus == null) detailStatus = FindDeepText(detailRoot, "Status");

            // 找不到就在「整个背包」范围里再找一次（BottomArea 不一定挂在 Info 下面）
            if (detailStats == null) detailStats = FindDeepText(root, "Stats");
            if (detailStatus == null) detailStatus = FindDeepText(root, "Status");

            if (detailActionRoot == null)
            {
                Transform t = FindDeep(detailRoot, "BottomArea");
                if (t == null) t = FindDeep(detailRoot, "ActionArea");
                if (t == null) t = FindDeep(detailRoot, "UseArea");
                if (t == null) t = FindDeep(root, "BottomArea");
                if (t == null) t = FindDeep(root, "ActionArea");
                if (t == null) t = FindDeep(root, "UseArea");
                if (t != null) detailActionRoot = t.gameObject;
            }

            if (detailActionRoot != null)
            {
                if (detailActionButton == null)
                    detailActionButton = detailActionRoot.GetComponentInChildren<Button>(true);
                if (detailActionLabel == null && detailActionButton != null)
                    detailActionLabel = detailActionButton.GetComponentInChildren<Text>(true);
            }

            // ⚠ 放在这里（简介字段都找好之后）才有效：
            //   Initial() 上面那句 RefreshSlots() 执行时，简介字段还是 null，
            //   所以「首次打开默认显示第一个物品简介」必须在找完简介面板之后再执行一次。
            SetKind(1);
        }

    }

    public void Open()
    {
        base.OpenWnd();   // SetActive(true) + UIManager.OpenUI()

        // 打开时按当前窗口尺寸重算一次内容缩放
        UIWindowScaler scaler = SelfTransform.GetComponent<UIWindowScaler>();
        if (scaler != null) scaler.Apply();

        RefreshSlots();   // 打开时同步一次（期间可能捡到/掉落了东西）
        SetKind(1);       // 打开背包默认显示「消耗品」
        IsActive = true;
        Debug.Log("背包打开");
    }

    public void Close()
    {
        base.CloseWnd();  // SetActive(false) + UIManager.CloseUI()
        IsActive = false;
        IsOpen = false;   // 同步静态标记（HeadAimTarget 等地方会读它）
        Debug.Log("背包关闭");
    }

    public void PickUp(ItemInfo itemInfo)
    {
        if (itemInfo == null) return;

        // 统一走数据模型：加完会自动刷新界面 + 存一次档
        BagModel.Instance.AddItem(itemInfo.itemid, Mathf.Max(1, itemInfo.itemcount));
    }

    /// <summary>
    /// 按背包数据模型刷新所有格子（数据变了 / 打开背包时调用）
    /// </summary>
    /// <param name="autoSelectFirst">
    /// true = 刷完把「当前分类的第一个物品」的简介显示出来（打开背包 / 切换分类时用）；
    /// false = 只刷格子，不动右侧简介（捡到东西、使用物品时用，免得选中项被抢走）
    /// </param>
    public void RefreshSlots(bool autoSelectFirst = false)
    {
        if (allSlots == null) return;

        for (int i = 0; i < allSlots.Count; i++)
        {
            if (allSlots[i] != null) allSlots[i].Clear();
        }

        // 排序：先按 itemsortIndex 从小到大，再按 itemid 从小到大
        List<BagItem> items = new List<BagItem>(BagModel.Instance.Items);
        items.Sort((a, b) =>
        {
            ItemInfo ia = DateManager.Instance.GetItme(a.itemid);
            ItemInfo ib = DateManager.Instance.GetItme(b.itemid);

            int sa = (ia != null) ? ia.itemsortIndex : int.MaxValue;
            int sb = (ib != null) ? ib.itemsortIndex : int.MaxValue;
            if (sa != sb) return sa.CompareTo(sb);

            if (a.itemid != b.itemid) return a.itemid.CompareTo(b.itemid);

            // 同 id 的（比如两把一样的剑）再按 uid 排，顺序才稳定
            return a.uid.CompareTo(b.uid);
        });

        int slot = 0;
        for (int i = 0; i < items.Count && slot < allSlots.Count; i++)
        {
            // ⚠ 分类判断要用「模板」（GetItme），不能用复制出来的对象：
            //    复制对象是为了往格子里显示，字段少了会判错分类
            ItemInfo tpl = DateManager.Instance.GetItme(items[i].itemid);
            if (tpl == null) continue;
            if (tpl.itemkind != currentKind) continue;     // 只显示当前分类

            ItemInfo info = DateManager.Instance.GetNewItem(items[i].itemid) ?? tpl;
            info.itemcount = items[i].count;
            allSlots[slot].SetItem(info, items[i].uid);
            slot++;
        }

        // 默认显示当前分类第一个物品的简介；没有物品就只留简介背景
        if (autoSelectFirst)
        {
            if (slot > 0 && allSlots[0] != null && allSlots[0].HasItem())
                ShowDetail(allSlots[0].selfItem, allSlots[0].selfUid);
            else
                ClearDetail();
        }
    }

    /// <summary>切换显示的分类（左侧按钮调用）：0 装备 / 1 消耗品</summary>
    public void SetKind(int kind)
    {
        currentKind = kind;
        ClearDetail();
        RefreshSlots(true);      // 切到哪个分类，就默认显示那个分类的第一个物品
    }

    //=========================================================
    // 简介面板
    //=========================================================

    /// <param name="uid">这一件在背包里的唯一编号（不传就按 itemid 找第一件）</param>
    public void ShowDetail(ItemInfo item, int uid = -1)
    {
        if (item == null)
        {
            ClearDetail();
            return;
        }

        // ⚠ 统一用「模板」显示：格子里传进来的是复制对象，属性可能不全
        ItemInfo tpl = DateManager.Instance.GetItme(item.itemid);
        if (tpl != null) item = tpl;

        // 兜底：只给了 itemid 的情况，从背包里找一件对应的
        if (uid < 0) uid = FindFirstUidOfItem(item.itemid);
        detailUid = uid;

        if (detailName != null) detailName.text = item.itemname;
        if (detailDesc != null) detailDesc.text = item.itemdesc;

        if (detailIcon != null && !string.IsNullOrEmpty(item.itemspname))
        {
            Sprite sp = Resources.Load<Sprite>("Icon/" + item.itemspname);
            if (sp != null)
            {
                detailIcon.sprite = sp;
                detailIcon.color = Color.white;
            }
        }

        detailItemId = item.itemid;

        // 属性文本：工程里叫 Fiction 的那个节点就是属性文本（没有它才退回 Stats）
        string stats = BuildStatsText(item);
        if (detailFiction != null) detailFiction.text = stats;
        else if (detailStats != null) detailStats.text = stats;

        bool isEquip = item.IsEquip;

        // 下部区域：容器本身保持显示（它同时装着「状态文字」和「使用按钮」），
        // 由下面按类型分别开关具体控件。
        // ⚠ 之前是直接关掉整个容器，结果装备连状态文字也一起被关掉了。
        if (detailActionRoot != null) detailActionRoot.SetActive(true);

        // 装备 → 显示「是否穿戴」状态；消耗品 → 隐藏状态
        if (detailStatus != null)
        {
            if (isEquip)
            {
                // ★ 按「这一件」（uid）判断，不是按 itemid ——
                //   不然背包里两把同 id 的剑会一起显示「已被 XXX 穿戴」
                CharacterEquipment owner = (detailUid >= 0) ? CharacterEquipment.FindOwner(detailUid) : null;

                string ownerName = (owner != null) ? owner.gameObject.name : null;

                // 主菜单里没有角色实例，退回存档里查 —— 这样两个场景看到的状态一样
                if (ownerName == null) ownerName = CharacterEquipment.FindSaveOwnerName(detailUid);

                detailStatus.text = (ownerName != null) ? ("已被 " + ownerName + " 穿戴") : "未被穿戴";
            }
            else
            {
                detailStatus.text = "";
            }

            detailStatus.gameObject.SetActive(isEquip);
        }

        // 消耗品 → 显示「使用」按钮；装备 → 隐藏按钮
        if (detailActionButton != null)
        {
            detailActionButton.gameObject.SetActive(!isEquip);

            // 每次显示都重新绑一遍：Initial() 执行时按钮可能还没被找到
            detailActionButton.onClick.RemoveListener(UseDetailItem);
            detailActionButton.onClick.AddListener(UseDetailItem);
        }
        if (detailActionLabel != null) detailActionLabel.text = "使用";

        // 属性文字撑高 + 滚动内容撑高（自己摆位置时靠它才能滚）
        RefreshDetailContentHeight();
    }

    /// <summary>下部「使用」按钮：消耗品效果作用在全队角色上</summary>
    public void UseDetailItem()
    {
        Debug.Log("[背包] 点击「使用」，当前选中的物品 id = " + detailItemId);

        if (detailItemId < 0)
        {
            Debug.LogWarning("[背包] 还没有选中物品（先在格子里点一下要用的东西）");
            return;
        }

        ItemInfo info = DateManager.Instance.GetItme(detailItemId);
        if (info == null || !info.IsConsumable)
        {
            Debug.LogWarning("[背包] 这件物品不是消耗品，不能使用（itemkind 要填 1）");
            return;
        }

        // 先施加效果；没生效（没配效果 / 主菜单里用的是纯增益药）就不扣，免得白扔一个
        if (!ConsumableUse.ApplyToTeam(detailItemId)) return;

        // 再按 uid 扣掉玩家点开的那一堆
        if (detailUid >= 0) BagModel.Instance.RemoveByUid(detailUid, 1);
        else BagModel.Instance.RemoveItem(detailItemId, 1);

        RefreshSlots();

        // 用完之后：还有就继续显示（数量已减 1），没了就清空简介
        int left = 0;
        List<BagItem> items = BagModel.Instance.Items;
        for (int i = 0; i < items.Count; i++)
        {
            if (detailUid >= 0)
            {
                if (items[i].uid == detailUid) { left = items[i].count; break; }
                continue;
            }
            if (items[i].itemid == detailItemId) { left = items[i].count; break; }
        }

        if (left > 0)
        {
            ItemInfo again = DateManager.Instance.GetNewItem(detailItemId);
            if (again != null)
            {
                again.itemcount = left;
                ShowDetail(again, detailUid);
            }
        }
        else
        {
            ClearDetail();
        }
    }

    /// <summary>
    /// 让属性文本按内容自己撑高，并把 Content 撑到刚好放得下 ——
    /// 这样你自己摆位置（不挂 Vertical Layout Group）也能正常滚轮滚动。
    /// </summary>
    private void RefreshDetailContentHeight()
    {
        if (detailFictionRect == null && detailFiction != null)
            detailFictionRect = detailFiction.rectTransform;

        if (detailContent == null && detailFictionRect != null)
            detailContent = detailFictionRect.parent as RectTransform;

        if (detailFictionRect == null || detailContent == null) return;

        float textH = Mathf.Max(40f, detailFiction.preferredHeight);
        detailFictionRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, textH);
        Canvas.ForceUpdateCanvases();

        float lowest = 0f;
        for (int i = 0; i < detailContent.childCount; i++)
        {
            RectTransform c = detailContent.GetChild(i) as RectTransform;
            if (c == null || !c.gameObject.activeSelf) continue;

            float bottom = c.anchoredPosition.y - c.rect.height * c.pivot.y;
            if (bottom < lowest) lowest = bottom;
        }

        float need = -lowest + detailBottomPadding;
        detailContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(need, 1f));
    }

    /// <summary>把物品的属性拼成一段文字（装备的数值/百分比/特殊直白 + 消耗品效果）</summary>
    private string BuildStatsText(ItemInfo item)
    {
        if (item == null) return "";

        string s = "";

        if (item.atk != 0) s += "攻击      +" + item.atk + "\n";
        if (item.atkpre != 0) s += "攻击      +" + item.atkpre + "%\n";
        if (item.SPAtk != 0) s += "攻击      +" + item.SPAtk + "（直白）\n";

        if (item.defense != 0) s += "防御      +" + item.defense + "\n";
        if (item.defensepre != 0) s += "防御      +" + item.defensepre + "%\n";
        if (item.SPDefense != 0) s += "防御      +" + item.SPDefense + "（直白）\n";

        if (item.maxhp != 0) s += "生命      +" + item.maxhp + "\n";
        if (item.maxhppre != 0) s += "生命      +" + item.maxhppre + "%\n";
        if (item.SPMaxHp != 0) s += "生命      +" + item.SPMaxHp + "（直白）\n";

        if (item.crit != 0) s += "暴击率    +" + item.crit + "%\n";
        if (item.critpre != 0) s += "暴击率    +" + item.critpre + "%\n";
        if (item.critdamage != 0) s += "暴击伤害  +" + item.critdamage + "%\n";
        if (item.critdamagepre != 0) s += "暴击伤害  +" + item.critdamagepre + "%\n";

        if (item.hp != 0) s += "回复血量  +" + item.hp + "（全队）\n";
        if (item.buffatk != 0) s += "攻击力    +" + item.buffatk + "（全队 " + item.bufftime + " 秒）\n";

        if (string.IsNullOrEmpty(s)) s = "（这件物品没有属性）";
        return s;
    }

    /// <summary>按名字在子物体里递归找（返回第一个匹配的）</summary>
    private static Transform FindDeep(Transform root, string name)
    {
        if (root == null) return null;
        if (root.name == name) return root;

        for (int i = 0; i < root.childCount; i++)
        {
            Transform found = FindDeep(root.GetChild(i), name);
            if (found != null) return found;
        }
        return null;
    }

    private static Text FindDeepText(Transform root, string name)
    {
        Transform t = FindDeep(root, name);
        return (t != null) ? t.GetComponent<Text>() : null;
    }

    public void ClearDetail()
    {
        if (detailName != null) detailName.text = "";
        if (detailDesc != null) detailDesc.text = "";
        if (detailFiction != null) detailFiction.text = "";
        if (detailStats != null) detailStats.text = "";
        if (detailStatus != null) { detailStatus.text = ""; detailStatus.gameObject.SetActive(false); }
        if (detailActionRoot != null) detailActionRoot.SetActive(false);
        detailItemId = -1;
        detailUid = -1;
        if (detailIcon != null)
        {
            detailIcon.sprite = null;
            detailIcon.color = Color.clear;
        }
    }

    /// <summary>按 itemid 在背包里找第一件的 uid（找不到返回 -1）</summary>
    private static int FindFirstUidOfItem(int itemId)
    {
        List<BagItem> items = BagModel.Instance.Items;
        for (int i = 0; i < items.Count; i++)
            if (items[i].itemid == itemId) return items[i].uid;

        return -1;
    }
}
