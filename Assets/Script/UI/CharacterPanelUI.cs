using System.Collections.Generic;
using UnityEngine.InputSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 角色面板控制器。
///
/// UI 全部在场景里预先创建好（菜单 Tools/角色面板/在 Game 场景创建角色面板），
/// 这个脚本只做：显示 / 隐藏、填数据、切角色、选装备、确认装备、刷新属性。
/// 运行时不会创建任何 UI 组件。
///
/// 两种数据来源：
///   · Game 场景：直接读场景里的角色（CharacterStats / CharacterEquipment），装备是实时的；
///   · 没有角色的场景（比如 GameStart）：读存档里缓存的角色数据展示，换装备会写回存档。
/// </summary>
[DisallowMultipleComponent]
public class CharacterPanelUI : MonoBehaviour
{
    private static CharacterPanelUI instance;

    /// <summary>
    /// 单例。⚠ 面板默认失活，失活对象的 Awake 不会执行 —— 拿不到就现场找一次（含失活对象）。
    /// </summary>
    public static CharacterPanelUI Instance
    {
        get
        {
            if (instance == null)
                instance = FindAnyObjectByType<CharacterPanelUI>(FindObjectsInactive.Include);
            return instance;
        }
    }

    [Header("面板根（默认失活；留空 = 自己）")]
    public GameObject panelRoot;

    [Header("左侧角色按钮（顺序对应角色 1、2…，可以自己再加）")]
    public List<Button> characterButtons = new List<Button>();
    public List<TMP_Text> characterButtonLabels = new List<TMP_Text>();

    [Header("右上角属性面板")]
    public TMP_Text smallAttrText;
    public Button expandButton;
    [Tooltip("整个右上角属性面板（打开装备栏时临时隐藏）")]
    public GameObject attrSmallPanel;

    [Header("全屏属性面板（可滚动）")]
    public GameObject fullAttrPanel;
    public TMP_Text fullAttrText;
    public Button collapseButton;

    [Header("中间角色展示")]
    public Transform previewPoint;
    public CharacterPreview preview;
    [Tooltip("没有角色实例的场景（比如 GameStart）用它显示模型：\n" +
             "把角色模型预制体拖进来，按名字匹配（预制体名字里含 canhong / kfk 就能对上）")]
    public GameObject[] previewPrefabs = new GameObject[0];

    [Header("4 个装备按钮（0武器 / 1头盔 / 2护甲 / 3饰品）")]
    public List<Button> equipButtons = new List<Button>();
    public List<Image> equipButtonIcons = new List<Image>();

    [Header("右侧装备列表")]
    public GameObject equipListPanel;
    public TMP_Text equipListTitle;
    public Transform equipListContent;
    public Button equipListCloseButton;

    [Header("装备信息面板")]
    public GameObject equipInfoPanel;
    public Image equipInfoIcon;
    public TMP_Text equipInfoName;
    public TMP_Text equipInfoDesc;
    public TMP_Text equipInfoStats;
    public Button equipConfirmButton;
    public Button equipInfoCloseButton;

    [Tooltip("确认按钮上方那行状态文字：显示「已装备」或「已被 XXX 穿戴」")]
    public TMP_Text equipInfoStatus;

    [Header("面板退出按钮（主面板右上角的“退出”）")]
    public Button panelCloseButton;

    [Header("当前场景没有角色实例时（比如 GameStart），用存档数据展示")]
    public bool useSaveDataWhenNoCharacter = true;

    private readonly List<EquipListItem> listItems = new List<EquipListItem>();
    private readonly List<GameObject> characterButtonObjects = new List<GameObject>();

    private int currentIndex;          // 当前查看的角色序号
    private EquipSlot currentSlot = EquipSlot.Weapon;
    private int pendingItemId = -1;    // 信息面板里待确认的装备（itemid，用来显示名字/属性）
    private int pendingUid = -1;       // 上面那件装备在背包里的 uid（真正穿/脱用的是它）

    private bool usingSaveData;        // true = 正在看存档里的角色（不是场景里的真角色）
    private CharacterSaveData saveView;
    private bool wired;

    public bool IsOpen { get { return panelRoot != null && panelRoot.activeSelf; } }

    private static int lastEscapeFrame = -1;

    /// <summary>这一帧 ESC 是不是已经被角色面板用掉了（给 GameMenuController 防重复处理用）</summary>
    public static bool EscapeConsumedThisFrame
    {
        get { return lastEscapeFrame == Time.frameCount; }
    }

    void Update()
    {
        // 面板自己处理 ESC —— 这样在没有 GameMenuController 的场景（比如 GameStart）也能退出
        if (!IsOpen) return;
        if (Keyboard.current == null) return;

        if (Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            lastEscapeFrame = Time.frameCount;
            HandleEscapeBack();
        }
    }

    void Awake()
    {
        instance = this;
        EnsureWired();
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    private void EnsureWired()
    {
        if (wired) return;
        wired = true;

        if (panelRoot == null) panelRoot = gameObject;
        AutoWire();
    }

    //=========================================================
    // 打开 / 关闭
    //=========================================================

    public void Open()
    {
        EnsureWired();
        if (panelRoot == null) return;

        panelRoot.SetActive(true);

        // ⚠ 不要动 UIManager 的计数：面板是在菜单里打开的，菜单已经处理好了光标和输入屏蔽。
        //    这里再调 OpenUI/CloseUI 会把计数弄乱（关面板时光标被锁上，菜单就点不了了）。
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (fullAttrPanel != null) fullAttrPanel.SetActive(false);
        if (equipListPanel != null) equipListPanel.SetActive(false);
        if (equipInfoPanel != null) equipInfoPanel.SetActive(false);
        SetAttrSmallVisible(true);

        BuildCharacterButtons();

        PlayerSwitchManager psm = FindSwitchManager();
        int start = 0;
        if (psm != null)
        {
            start = (psm.currentIndex >= 0) ? psm.currentIndex : 0;
        }
        SelectCharacter(start);
    }

    public void Close()
    {
        if (panelRoot == null) return;

        panelRoot.SetActive(false);
        if (preview != null) preview.Clear();
        ClearPending();
    }

    public void Toggle()
    {
        if (IsOpen) Close(); else Open();
    }

    /// <summary>
    /// ESC 的分层返回：装备信息 → 装备列表 → 全屏属性 → 关闭面板。
    /// 返回 true 表示这次 ESC 被面板消费了。
    /// </summary>
    public bool HandleEscapeBack()
    {
        if (!IsOpen) return false;

        EnsureWired();
        lastEscapeFrame = Time.frameCount;

        if (equipInfoPanel != null && equipInfoPanel.activeSelf)
        {
            equipInfoPanel.SetActive(false);
            ClearPending();
            return true;
        }

        if (equipListPanel != null && equipListPanel.activeSelf)
        {
            equipListPanel.SetActive(false);
            SetAttrSmallVisible(true);      // 关掉装备栏，属性面板恢复显示
            return true;
        }

        if (fullAttrPanel != null && fullAttrPanel.activeSelf)
        {
            fullAttrPanel.SetActive(false);
            return true;
        }

        Close();
        return true;
    }

    //=========================================================
    // 角色列表 / 切换
    //=========================================================

    private void BuildCharacterButtons()
    {
        characterButtonObjects.Clear();

        PlayerSwitchManager psm = FindSwitchManager();

        // 1) 场景里有角色：用场景里的角色
        if (psm != null && psm.slots.Count > 0)
        {
            for (int i = 0; i < characterButtons.Count; i++)
            {
                Button btn = characterButtons[i];
                if (btn == null) continue;
                characterButtonObjects.Add(btn.gameObject);

                bool usable = i < psm.slots.Count && psm.slots[i] != null;
                btn.gameObject.SetActive(usable);
                if (!usable) continue;

                int index = i;
                btn.onClick.RemoveAllListeners();
                btn.onClick.AddListener(() => SelectCharacter(index));

                if (i < characterButtonLabels.Count && characterButtonLabels[i] != null)
                    characterButtonLabels[i].text = psm.slots[i].gameObject.name;
            }
            return;
        }

        // 2) 场景里没有角色（比如 GameStart）：用存档里的角色数据
        SaveData data = GetSaveData();
        List<CharacterSaveData> chars = (data != null) ? data.characters : null;

        for (int i = 0; i < characterButtons.Count; i++)
        {
            Button btn = characterButtons[i];
            if (btn == null) continue;
            characterButtonObjects.Add(btn.gameObject);

            bool usable = useSaveDataWhenNoCharacter && chars != null && i < chars.Count;
            btn.gameObject.SetActive(usable);
            if (!usable) continue;

            int index = i;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => SelectCharacter(index));

            if (i < characterButtonLabels.Count && characterButtonLabels[i] != null)
                characterButtonLabels[i].text = chars[i].name;
        }
    }

    /// <summary>切到第 index 个角色的面板</summary>
    public void SelectCharacter(int index)
    {
        PlayerSwitchManager psm = FindSwitchManager();

        if (psm != null && psm.slots.Count > 0)
        {
            if (index < 0 || index >= psm.slots.Count) return;
            usingSaveData = false;
            saveView = null;
        }
        else
        {
            SaveData data = GetSaveData();
            List<CharacterSaveData> chars = (data != null) ? data.characters : null;
            if (chars == null || index < 0 || index >= chars.Count) return;

            usingSaveData = true;
            saveView = chars[index];
        }

        currentIndex = index;

        // 高亮当前查看的角色按钮
        for (int i = 0; i < characterButtonObjects.Count; i++)
        {
            if (characterButtonObjects[i] == null) continue;
            Image img = characterButtonObjects[i].GetComponent<Image>();
            if (img == null) continue;

            Color c = img.color;
            c.a = (i == currentIndex) ? 1f : 0.55f;
            img.color = c;
        }

        if (equipListPanel != null) equipListPanel.SetActive(false);
        if (equipInfoPanel != null) equipInfoPanel.SetActive(false);
        SetAttrSmallVisible(true);

        RefreshAll();
    }

    //=========================================================
    // 刷新：属性 / 装备按钮 / 模型
    //=========================================================

    public void RefreshAll()
    {
        RefreshAttributeTexts();
        RefreshEquipButtons();
        RefreshPreview();
    }

    private void RefreshAttributeTexts()
    {
        CharacterStats stats = usingSaveData ? null : GetCurrentStats();

        // 数值统一取出来（两种来源各算一套）
        float curHp, maxHp, normal, heavy;
        float defTotal, critVal, cdVal;      // 最终防御 / 暴击率 / 暴击伤害
        int atkBonus, defBonus, hpBonus;
        bool dead;
        string name;

        if (usingSaveData)
        {
            if (saveView == null)
            {
                if (smallAttrText != null) smallAttrText.text = "（没有角色数据）";
                if (fullAttrText != null) fullAttrText.text = "（没有角色数据）";
                return;
            }

            name = saveView.name;
            atkBonus = saveView.bonusAtk;
            defBonus = saveView.bonusDefense;
            hpBonus = saveView.bonusMaxHp;

            // 用和游戏里一样的公式把最终值算出来（旧存档也能算）
            RecalcSaveBonuses(saveView);

            maxHp = saveView.totalMaxHp;
            curHp = Mathf.Clamp(saveView.currentHp, 0f, maxHp);
            normal = saveView.totalAttack;
            heavy = saveView.totalHeavy;
            defTotal = saveView.totalDefense;
            critVal = saveView.totalCrit;
            cdVal = saveView.totalCritDamage;
            dead = saveView.isDead;
        }
        else
        {
            if (stats == null)
            {
                if (smallAttrText != null) smallAttrText.text = "（当前场景里没有角色数据）";
                if (fullAttrText != null) fullAttrText.text = "（当前场景里没有角色数据）";
                return;
            }

            name = stats.gameObject.name;
            atkBonus = stats.BonusAtk;
            defBonus = stats.BonusDefense;
            hpBonus = stats.BonusMaxHp;
            maxHp = stats.TotalMaxHp;
            curHp = stats.currentHp;
            normal = stats.TotalNormalDamage;
            heavy = stats.TotalHeavyDamage;
            defTotal = stats.TotalDefense;
            critVal = stats.TotalCrit;
            cdVal = stats.TotalCritDamage;
            dead = stats.isDead;
        }

        if (smallAttrText != null)
        {
            smallAttrText.text =
                "生命    " + Mathf.CeilToInt(curHp) + " / " + Mathf.CeilToInt(maxHp) + "\n" +
                "攻击    " + Mathf.RoundToInt(normal) + "（重击 " + Mathf.RoundToInt(heavy) + "）\n" +
                "防御    " + Mathf.RoundToInt(defTotal);
        }

        if (fullAttrText != null)
        {
            string s = "【" + name + "】\n\n";
            s += "【基础属性】\n";
            s += "生命            " + Mathf.CeilToInt(curHp) + " / " + Mathf.CeilToInt(maxHp) + "\n";
            s += "普攻伤害        " + Mathf.RoundToInt(normal) + "\n";
            s += "重击伤害        " + Mathf.RoundToInt(heavy) + "\n";
            s += "防御            " + Mathf.RoundToInt(defTotal) + "\n";
            s += "暴击率          " + critVal.ToString("0.#") + "%\n";
            s += "暴击伤害        " + cdVal.ToString("0.#") + "%\n";

            if (!usingSaveData && stats != null)
            {
                s += "攻击范围        " + stats.attackRange.ToString("0.0") + "\n";
                s += "判定半径        " + stats.hitRadius.ToString("0.0") + "\n";
            }

            s += "\n【装备加成】\n";
            s += "攻击加成        +" + atkBonus + "\n";
            s += "防御加成        +" + defBonus + "\n";
            s += "生命加成        +" + hpBonus + "\n";

            s += "\n【当前装备】\n";
            for (int i = 0; i < CharacterEquipment.SlotCount; i++)
            {
                int id = GetEquippedItemId(i);
                ItemInfo info = (id >= 0) ? DateManager.Instance.GetItme(id) : null;
                s += ((EquipSlot)i).ToString().PadRight(12) + (info != null ? info.itemname : "（空）") + "\n";
            }

            s += "\n【状态】\n";
            s += "是否阵亡        " + (dead ? "是" : "否") + "\n";
            if (usingSaveData) s += "\n（当前是主菜单，显示的是存档数据）\n";

            fullAttrText.text = s;
        }
    }

    private void RefreshEquipButtons()
    {
        for (int i = 0; i < equipButtons.Count; i++)
        {
            Button btn = equipButtons[i];
            if (btn == null) continue;

            int index = i;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => OnEquipButtonClicked((EquipSlot)index));

            if (i >= equipButtonIcons.Count) continue;
            Image icon = equipButtonIcons[i];
            if (icon == null) continue;

            int id = GetEquippedItemId(i);
            ItemInfo info = (id >= 0) ? DateManager.Instance.GetItme(id) : null;

            if (info != null)
            {
                Sprite sp = Resources.Load<Sprite>("Icon/" + info.itemspname);
                if (sp != null)
                {
                    icon.sprite = sp;
                    icon.color = Color.white;
                }
            }
            else
            {
                icon.sprite = null;
                icon.color = new Color(1f, 1f, 1f, 0.15f);   // 空槽：淡淡的高亮
            }
        }
    }

    private void RefreshPreview()
    {
        if (preview == null) return;

        // 1) 先按名字找「展示用预制体」—— 两个场景都用它，显示出来才一致。
        //    想显示不带武器的模型，就把那个预制体拖到 Preview Prefabs 里。
        GameObject prefab = FindPreviewPrefab(CurrentCharacterName());
        if (prefab != null)
        {
            // 预制体列表里如果拖的是「模型的一段」，自动改用整个模型根物体（不然会缺头发之类的部件）
            preview.Show(prefab, true);
            return;
        }

        // 2) 没配预制体 → 用场景里的角色（Game 场景）
        PlayerSwitchManager psm = FindSwitchManager();
        if (psm != null && currentIndex >= 0 && currentIndex < psm.slots.Count && psm.slots[currentIndex] != null)
        {
            preview.Show(psm.slots[currentIndex].gameObject);
            return;
        }

        preview.Clear();   // 主菜单里又没配预制体 → 中间先空着
    }

    /// <summary>当前正在看哪个角色（主菜单看的是存档数据，Game 场景看的是场景里的角色）</summary>
    private string CurrentCharacterName()
    {
        if (usingSaveData && saveView != null) return saveView.name;

        PlayerSwitchManager psm = FindSwitchManager();
        if (psm != null && currentIndex >= 0 && currentIndex < psm.slots.Count && psm.slots[currentIndex] != null)
            return psm.slots[currentIndex].gameObject.name;

        return null;
    }

    /// <summary>
    /// 按名字在 previewPrefabs 里挑模型预制体。
    /// 名字对不上就返回 null（宁可中间空着，也不要显示成别的角色）。
    /// </summary>
    private GameObject FindPreviewPrefab(string characterName)
    {
        if (previewPrefabs == null || previewPrefabs.Length == 0) return null;

        string want = NormalizeName(characterName);
        if (want.Length == 0) return null;

        for (int i = 0; i < previewPrefabs.Length; i++)
        {
            GameObject p = previewPrefabs[i];
            if (p == null) continue;

            string have = NormalizeName(p.name);
            if (have.Length == 0) continue;

            // 两个方向都认：预制体叫 "canhong_unarmed" 或角色叫 "canhong(Clone)" 都能对上
            if (have.Contains(want) || want.Contains(have)) return p;
        }
        return null;
    }

    /// <summary>名字比较前先去掉空格、下划线、横杠并统一小写，少踩命名的坑</summary>
    private static string NormalizeName(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Replace(" ", "").Replace("_", "").Replace("-", "").ToLower();
    }

    private int GetEquippedItemId(int slot)
    {
        if (usingSaveData)
        {
            if (saveView == null || saveView.equipped == null) return -1;
            if (slot < 0 || slot >= saveView.equipped.Length) return -1;
            // 存档里存的是 uid，显示名字 / 查图标要用 itemid
            return BagModel.ResolveEquippedItemId(saveView.equipped[slot]);
        }

        CharacterEquipment eq = GetCurrentEquipment();
        return (eq != null) ? eq.GetItemId(slot) : -1;
    }

    //=========================================================
    // 装备栏（数据来自背包，只显示对应部位）
    //=========================================================

    /// <summary>
    /// 点装备按钮：
    ///   · 已经开着同一个部位 → 关掉装备栏，右上角属性面板恢复显示；
    ///   · 其它情况 → 打开装备栏，并暂时隐藏右上角属性面板。
    /// </summary>
    public void OnEquipButtonClicked(EquipSlot slot)
    {
        bool sameSlotOpen = equipListPanel != null && equipListPanel.activeSelf && currentSlot == slot;

        if (sameSlotOpen)
        {
            equipListPanel.SetActive(false);
            if (equipInfoPanel != null) equipInfoPanel.SetActive(false);
            SetAttrSmallVisible(true);
            return;
        }

        currentSlot = slot;

        if (equipInfoPanel != null) equipInfoPanel.SetActive(false);
        if (equipListPanel != null) equipListPanel.SetActive(true);
        SetAttrSmallVisible(false);     // 打开装备栏时先隐藏属性面板

        if (equipListTitle != null) equipListTitle.text = slot.ToString();

        RefreshEquipList();
    }

    private void RefreshEquipList()
    {
        if (equipListContent == null) return;

        CollectListItems();

        // 背包里所有「符合当前部位」的装备（数据就是背包数据）
        // ★ 这里不按 itemid 去重：两把一模一样的剑就是两条，
        //   这样才能一把穿给 canhong、另一把穿给 kfk。
        List<BagItem> found = new List<BagItem>();
        BagModel model = BagModel.Instance;
        for (int i = 0; i < model.Items.Count; i++)
        {
            BagItem it = model.Items[i];
            if (it == null || it.count <= 0) continue;

            ItemInfo info = DateManager.Instance.GetItme(it.itemid);
            if (info == null) continue;
            if (info.equipslot != (int)currentSlot) continue;

            found.Add(it);
        }

        for (int i = 0; i < listItems.Count; i++)
        {
            if (listItems[i] == null) continue;
            listItems[i].SetOwner(this);

            if (i < found.Count) listItems[i].SetItem(found[i].itemid, found[i].uid);
            else listItems[i].SetItem(-1);
        }
    }

    private void CollectListItems()
    {
        if (listItems.Count > 0) return;
        if (equipListContent == null) return;

        EquipListItem[] found = equipListContent.GetComponentsInChildren<EquipListItem>(true);
        for (int i = 0; i < found.Length; i++)
        {
            if (found[i] == null) continue;
            found[i].SetOwner(this);
            listItems.Add(found[i]);
        }
    }

    //=========================================================
    // 装备信息 + 确认装备
    //=========================================================

    /// <param name="uid">这一件装备在背包里的唯一编号（不传就按 itemid 自动挑一件）</param>
    public void OnEquipItemClicked(int itemId, int uid = -1)
    {
        ItemInfo info = DateManager.Instance.GetItme(itemId);
        if (info == null) return;

        pendingItemId = itemId;
        pendingUid = uid;

        if (equipInfoPanel != null) equipInfoPanel.SetActive(true);

        if (equipInfoName != null)
        {
            equipInfoName.text = info.itemname;
            // 名称不换行：框太窄时也不会变成「一个字一行」的竖排
            equipInfoName.enableWordWrapping = false;
            equipInfoName.overflowMode = TextOverflowModes.Overflow;
        }
        if (equipInfoDesc != null) equipInfoDesc.text = info.itemdesc;

        if (equipInfoStats != null)
        {
            string s = "";
            if (info.atk != 0) s += "攻击  +" + info.atk + "\n";
            if (info.defense != 0) s += "防御  +" + info.defense + "\n";
            if (info.maxhp != 0) s += "生命  +" + info.maxhp + "\n";
            if (info.hp != 0) s += "回复  +" + info.hp + "\n";
            if (string.IsNullOrEmpty(s)) s = "（这件装备没有属性加成）";
            equipInfoStats.text = s;
        }

        if (equipInfoIcon != null)
        {
            Sprite sp = Resources.Load<Sprite>("Icon/" + info.itemspname);
            if (sp != null)
            {
                equipInfoIcon.sprite = sp;
                equipInfoIcon.color = Color.white;
            }
            else
            {
                equipInfoIcon.color = Color.clear;
            }
        }

        RefreshEquipStatus(info, uid);
    }

    // 确认按钮的原始文字（没被别人穿时用它）
    private string confirmLabelDefault;

    /// <summary>
    /// 刷新「是否穿戴」状态：
    ///   · 自己穿着        → 状态「已装备」，按钮「拆卸」
    ///   · 别人穿着        → 状态「已被 XXX 穿戴」，按钮「拆卸并装备」
    ///   · 没人穿          → 状态留空，按钮用原始文字（一般是「装备」）
    /// </summary>
    private void RefreshEquipStatus(ItemInfo info, int uid)
    {
        if (info == null) return;

        if (uid < 0) uid = ResolvePendingUid();

        if (string.IsNullOrEmpty(confirmLabelDefault) && equipConfirmButton != null)
        {
            TMP_Text lb = equipConfirmButton.GetComponentInChildren<TMP_Text>(true);
            if (lb != null) confirmLabelDefault = lb.text;
        }

        CharacterEquipment mine = usingSaveData ? null : GetCurrentEquipment();
        bool wornByMe = (mine != null && uid >= 0 && mine.IsWearing(uid));

        string ownerName = null;
        if (usingSaveData)
        {
            ownerName = FindSaveOwnerName(uid);
        }
        else
        {
            CharacterEquipment owner = (uid >= 0) ? CharacterEquipment.FindOwner(uid) : null;
            if (owner != null && owner != mine) ownerName = owner.gameObject.name;
        }

        if (equipInfoStatus != null)
            equipInfoStatus.text = wornByMe ? "已装备" : (ownerName != null ? "已被 " + ownerName + " 穿戴" : "");

        if (equipConfirmButton != null)
        {
            TMP_Text label = equipConfirmButton.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
                label.text = wornByMe ? "拆卸" : (ownerName != null ? "拆卸并装备" : confirmLabelDefault);
        }
    }

    /// <summary>存档视图（GameStart）：找出存档里谁穿着这一件装备（参数是 uid）</summary>
    private bool IsSaveWearing(CharacterSaveData d, int uid)
    {
        if (d == null || d.equipped == null || uid < 0) return false;
        for (int i = 0; i < d.equipped.Length; i++) if (d.equipped[i] == uid) return true;
        return false;
    }

    private void UnequipInSave(CharacterSaveData d, int uid)
    {
        if (d == null || d.equipped == null || uid < 0) return;
        for (int i = 0; i < d.equipped.Length; i++) if (d.equipped[i] == uid) d.equipped[i] = -1;
    }

    /// <summary>把存档里别的角色身上的这**一件**装备拆下来（一件装备只能一个人穿）</summary>
    private void RemoveFromOtherSaves(int uid, CharacterSaveData keep)
    {
        if (SaveManager.Instance == null || SaveManager.Instance.CachedData == null) return;

        List<CharacterSaveData> list = SaveManager.Instance.CachedData.characters;
        if (list == null) return;

        for (int i = 0; i < list.Count; i++)
        {
            CharacterSaveData d = list[i];
            if (d == null || d == keep) continue;
            if (!IsSaveWearing(d, uid)) continue;

            UnequipInSave(d, uid);
            RecalcSaveBonuses(d);
        }
    }

    private string FindSaveOwnerName(int uid)
    {
        if (uid < 0) return null;
        if (SaveManager.Instance == null || SaveManager.Instance.CachedData == null) return null;

        List<CharacterSaveData> list = SaveManager.Instance.CachedData.characters;
        if (list == null) return null;

        for (int i = 0; i < list.Count; i++)
        {
            CharacterSaveData d = list[i];
            if (d == null || d.equipped == null) continue;

            for (int k = 0; k < d.equipped.Length; k++)
            {
                if (d.equipped[k] == uid) return d.name;
            }
        }
        return null;
    }

    /// <summary>
    /// 拿到「现在要看/要穿的那一件」的 uid。
    /// 正常情况点列表时已经带上 uid 了；这里兜底处理只给了 itemid 的老调用方式 ——
    /// 优先挑一件「没人穿」的，没有再退回第一件。
    /// </summary>
    private int ResolvePendingUid()
    {
        if (pendingUid >= 0) return pendingUid;
        if (pendingItemId < 0) return -1;

        List<BagItem> bag = BagModel.Instance.Items;
        int firstMatch = -1;

        for (int i = 0; i < bag.Count; i++)
        {
            BagItem it = bag[i];
            if (it == null || it.itemid != pendingItemId) continue;

            if (firstMatch < 0) firstMatch = it.uid;

            bool worn = (usingSaveData && IsSaveWearingAny(it.uid))
                        || (!usingSaveData && CharacterEquipment.FindOwner(it.uid) != null);

            if (!worn)
            {
                pendingUid = it.uid;
                return pendingUid;
            }
        }

        pendingUid = firstMatch;
        return pendingUid;
    }

    /// <summary>存档里有没有任何一个角色穿着 uid 这一件</summary>
    private bool IsSaveWearingAny(int uid)
    {
        if (SaveManager.Instance == null || SaveManager.Instance.CachedData == null) return false;

        List<CharacterSaveData> list = SaveManager.Instance.CachedData.characters;
        if (list == null) return false;

        for (int i = 0; i < list.Count; i++)
            if (IsSaveWearing(list[i], uid)) return true;

        return false;
    }

    /// <summary>点“确认装备”：换上 + 属性实时刷新（主菜单里则写回存档）</summary>
    public void ConfirmEquip()
    {
        if (pendingItemId < 0) return;

        ItemInfo info = DateManager.Instance.GetItme(pendingItemId);
        if (info == null || info.equipslot < 0 || info.equipslot >= CharacterEquipment.SlotCount)
        {
            Debug.LogWarning("[角色面板] 这件物品不是装备（bag.json 里没填 equipslot）");
            return;
        }

        // 真正穿 / 脱的是「背包里的那一件」（uid），不是 itemid
        int uid = ResolvePendingUid();
        if (uid < 0)
        {
            Debug.LogWarning("[角色面板] 背包里找不到「" + info.itemname + "」了，穿不上");
            return;
        }

        if (usingSaveData)
        {
            if (saveView == null) return;

            if (saveView.equipped == null || saveView.equipped.Length != CharacterEquipment.SlotCount)
                saveView.equipped = new int[CharacterEquipment.SlotCount] { -1, -1, -1, -1 };

            // 本来穿着这一件 → 拆下来（变成未被穿戴）
            if (IsSaveWearing(saveView, uid))
            {
                UnequipInSave(saveView, uid);
                RecalcSaveBonuses(saveView);
                if (SaveManager.Instance != null) SaveManager.Instance.SaveCachedData();
                RefreshEquipStatus(info, uid);
                RefreshAll();
                return;
            }

            // 别人穿着 → 先从别人身上拆下来（一件装备只能一个人穿）
            RemoveFromOtherSaves(uid, saveView);

            saveView.equipped[info.equipslot] = uid;
            RecalcSaveBonuses(saveView);

            if (SaveManager.Instance != null) SaveManager.Instance.SaveCachedData();
            RefreshEquipStatus(info, uid);
        }
        else
        {
            CharacterEquipment equipment = GetCurrentEquipment();
            CharacterStats stats = GetCurrentStats();

            if (equipment == null)
            {
                Debug.LogWarning("[角色面板] 当前角色身上没有 CharacterEquipment");
                return;
            }

            // 自己穿着 → 拆卸
            if (equipment.IsWearing(uid))
            {
                equipment.UnequipSlotOf(uid);
                if (stats != null) stats.RefreshEquipmentBonus();
                if (SaveManager.Instance != null) SaveManager.Instance.SaveGame();
                RefreshEquipStatus(info, uid);
                RefreshAll();
                return;
            }

            // 别人穿着 → 先拆别人的（Equip 内部也会兜底）
            CharacterEquipment owner = CharacterEquipment.FindOwner(uid);
            if (owner != null && owner != equipment)
            {
                owner.UnequipSlotOf(uid);
                CharacterStats os = owner.GetComponent<CharacterStats>();
                if (os != null) os.RefreshEquipmentBonus();
            }

            if (equipment.Equip(uid))
            {
                if (stats != null) stats.RefreshEquipmentBonus();   // 属性实时更新
                if (SaveManager.Instance != null) SaveManager.Instance.SaveGame();
                RefreshEquipStatus(info, uid);
            }
        }

        ClearPending();
        if (equipInfoPanel != null) equipInfoPanel.SetActive(false);

        RefreshAll();
    }

    /// <summary>清掉「当前在信息面板里看的那一件装备」</summary>
    private void ClearPending()
    {
        pendingItemId = -1;
        pendingUid = -1;
    }

    /// <summary>按当前装备重算存档里的加成数值（主菜单换装备时用）</summary>
    private void RecalcSaveBonuses(CharacterSaveData data)
    {
        if (data == null) return;

        // 和游戏里用的是同一个函数、同一个公式：最终值 = 基础值 + 数值加成 + 基础值 × 百分比
        CharacterStats.EquipBonus b = CharacterStats.SumEquipment(data.equipped);

        data.bonusAtk = Mathf.RoundToInt(b.atk);
        data.bonusDefense = Mathf.RoundToInt(b.defense);
        data.bonusMaxHp = Mathf.RoundToInt(b.hp);

        // 基础值 = 角色初始值 + 装备的特殊直白加成（特殊直白只有装备提供）
        float baseAtk = data.normalDamage + b.atkSp;
        float baseHeavy = data.heavyDamage + b.atkSp;
        float baseHp = data.maxHp + b.hpSp;
        float baseDef = data.baseDefense + b.defSp;
        float baseCrit = data.baseCrit;
        float baseCd = data.baseCritDamage;

        data.totalAttack = CharacterStats.CalcTotal(baseAtk, b.atk, b.atkPre);
        data.totalHeavy = CharacterStats.CalcTotal(baseHeavy, b.atk, b.atkPre);
        data.totalMaxHp = Mathf.Max(1f, CharacterStats.CalcTotal(baseHp, b.hp, b.hpPre));
        data.totalDefense = Mathf.Max(0f, CharacterStats.CalcTotal(baseDef, b.defense, b.defPre));
        // 暴击率 / 暴击伤害：各项直接相加（不含特殊直白），和游戏里同一个函数
        data.totalCrit = Mathf.Max(0f, CharacterStats.CalcPercentStat(baseCrit, b.crit, b.critPre));
        data.totalCritDamage = Mathf.Max(0f, CharacterStats.CalcPercentStat(baseCd, b.critDamage, b.critDmgPre));
    }

    //=========================================================
    // 工具
    //=========================================================

    private void SetAttrSmallVisible(bool visible)
    {
        if (attrSmallPanel != null) attrSmallPanel.SetActive(visible);
    }

    private PlayerSwitchManager FindSwitchManager()
    {
        return FindAnyObjectByType<PlayerSwitchManager>();
    }

    /// <summary>拿存档数据（没有缓存过就读一次文件）</summary>
    private SaveData GetSaveData()
    {
        if (SaveManager.Instance == null) return null;

        SaveData data = SaveManager.Instance.CachedData;
        if (data == null) data = SaveManager.Instance.ReadSaveDataFromFile();

        // ★ 必备：装备栏里存的是背包里的 uid，
        //   面板要靠背包才能把它换成 itemid（显示名字 / 查图标 / 算属性）。
        //   主菜单这种没有角色实例的场景，背包内存还是空的，这里顺手读一次；
        //   顺便把老存档「存 itemid」的记录迁移成 uid。
        if (data != null) SaveManager.Instance.PrepareForPanel(data);

        return data;
    }

    private CharacterStats GetCurrentStats()
    {
        PlayerSwitchManager psm = FindSwitchManager();
        if (psm == null || currentIndex < 0 || currentIndex >= psm.slots.Count) return null;

        PlayerModol pm = psm.slots[currentIndex];
        return pm != null ? pm.GetComponent<CharacterStats>() : null;
    }

    private CharacterEquipment GetCurrentEquipment()
    {
        PlayerSwitchManager psm = FindSwitchManager();
        if (psm == null || currentIndex < 0 || currentIndex >= psm.slots.Count) return null;

        PlayerModol pm = psm.slots[currentIndex];
        return pm != null ? pm.GetComponent<CharacterEquipment>() : null;
    }

    private void OnExpandClicked()
    {
        if (fullAttrPanel == null) return;

        bool show = !fullAttrPanel.activeSelf;
        fullAttrPanel.SetActive(show);
        if (show) RefreshAll();
    }

    private void OnCollapseClicked()
    {
        if (fullAttrPanel != null) fullAttrPanel.SetActive(false);
    }

    //=========================================================
    // 给「拖动旋转模型」用的：指针是不是落在功能区域上
    //=========================================================

    /// <summary>
    /// 鼠标现在是不是压在「功能区域」上（按钮 / 右上角属性 / 点开的子页面）。
    ///
    /// 角色展示用它来判断：只有压在空白处（也就是模型画面上）按住左键拖动，才旋转模型；
    /// 压在按钮、属性面板、装备列表这些地方就正常点它们，不会顺手把模型转了。
    /// 这里用的是各控件自己的矩形范围来判断，不依赖 UI 的 Raycast Target 设置。
    /// </summary>
    public bool IsPointerOnFunctionalUI()
    {
        if (panelRoot == null || !panelRoot.activeInHierarchy) return true;

        Mouse mouse = Mouse.current;
        if (mouse == null) return true;                  // 没有鼠标设备 → 一律当功能区域

        Vector2 pos = mouse.position.ReadValue();

        // 指针压根不在面板范围内 → 不旋转
        RectTransform panelRect = panelRoot.transform as RectTransform;
        if (panelRect != null && !ContainsScreenPoint(panelRect, pos)) return true;

        // 各种按钮
        if (IsActiveAndContains(panelCloseButton, pos)) return true;
        if (IsActiveAndContains(expandButton, pos)) return true;
        if (IsActiveAndContains(collapseButton, pos)) return true;
        if (IsActiveAndContains(equipListCloseButton, pos)) return true;
        if (IsActiveAndContains(equipInfoCloseButton, pos)) return true;
        if (IsActiveAndContains(equipConfirmButton, pos)) return true;

        for (int i = 0; i < characterButtons.Count; i++)
            if (IsActiveAndContains(characterButtons[i], pos)) return true;

        for (int i = 0; i < equipButtons.Count; i++)
            if (IsActiveAndContains(equipButtons[i], pos)) return true;

        // 属性面板 / 点按钮打开的子页面：整块都算功能区域
        if (IsActiveAndContains(attrSmallPanel, pos)) return true;
        if (IsActiveAndContains(equipListPanel, pos)) return true;
        if (IsActiveAndContains(equipInfoPanel, pos)) return true;
        if (IsActiveAndContains(fullAttrPanel, pos)) return true;

        return false;      // 空白处 —— 可以拖模型
    }

    private static bool IsActiveAndContains(Component c, Vector2 screenPos)
    {
        if (c == null || !c.gameObject.activeInHierarchy) return false;
        return ContainsScreenPoint(c.transform as RectTransform, screenPos);
    }

    private static bool IsActiveAndContains(GameObject go, Vector2 screenPos)
    {
        if (go == null || !go.activeInHierarchy) return false;
        return ContainsScreenPoint(go.transform as RectTransform, screenPos);
    }

    private static bool ContainsScreenPoint(RectTransform rt, Vector2 screenPos)
    {
        if (rt == null) return false;

        // Overlay 的 Canvas 传 null，其它渲染模式要用它自己的相机
        Canvas canvas = rt.GetComponentInParent<Canvas>();
        Camera cam = (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
            ? canvas.worldCamera : null;

        return RectTransformUtility.RectangleContainsScreenPoint(rt, screenPos, cam);
    }
    private void OnListCloseClicked()
    {
        if (equipListPanel != null) equipListPanel.SetActive(false);
        if (equipInfoPanel != null) equipInfoPanel.SetActive(false);
        SetAttrSmallVisible(true);
    }

    private void OnInfoCloseClicked()
    {
        if (equipInfoPanel != null) equipInfoPanel.SetActive(false);
        ClearPending();
    }

    /// <summary>按生成工具的结构自动找各控件（找不到也可以自己在 Inspector 里拖）</summary>
    private void AutoWire()
    {
        if (panelRoot == null) panelRoot = gameObject;
        Transform root = panelRoot.transform;

        // 左侧角色按钮
        if (characterButtons.Count == 0)
        {
            Transform left = root.Find("LeftColumn");
            if (left != null)
            {
                for (int i = 1; i <= 8; i++)
                {
                    Transform t = left.Find("BtnChar" + i);
                    if (t == null) continue;

                    Button b = t.GetComponent<Button>();
                    if (b == null) continue;

                    characterButtons.Add(b);

                    Transform labelT = t.Find("Label");
                    characterButtonLabels.Add(labelT != null ? labelT.GetComponent<TMP_Text>() : null);
                }
            }
        }

        if (attrSmallPanel == null)
        {
            Transform t = root.Find("AttrSmall");
            if (t != null) attrSmallPanel = t.gameObject;
        }
        if (smallAttrText == null)
        {
            Transform t = root.Find("AttrSmall/Values");
            if (t != null) smallAttrText = t.GetComponent<TMP_Text>();
        }
        if (expandButton == null)
        {
            Transform t = root.Find("AttrSmall/ExpandBtn");
            if (t != null) expandButton = t.GetComponent<Button>();
        }

        if (fullAttrPanel == null)
        {
            Transform t = root.Find("AttrFull");
            if (t != null) fullAttrPanel = t.gameObject;
        }
        if (fullAttrText == null)
        {
            Transform t = root.Find("AttrFull/Scroll/Viewport/Content/Values");
            if (t != null) fullAttrText = t.GetComponent<TMP_Text>();
        }
        if (collapseButton == null)
        {
            Transform t = root.Find("AttrFull/CollapseBtn");
            if (t == null) t = root.Find("AttrFull/CloseBtn");   // 生成工具建的那个叫 CloseBtn
            if (t != null) collapseButton = t.GetComponent<Button>();
        }

        if (previewPoint == null)
        {
            Transform t = root.Find("CenterStage/PreviewPoint");
            if (t != null) previewPoint = t;
        }
        if (preview == null)
        {
            preview = GetComponent<CharacterPreview>();
            if (preview == null) preview = gameObject.AddComponent<CharacterPreview>();
        }
        if (preview != null && preview.stage == null) preview.stage = previewPoint;

        if (equipButtons.Count == 0)
        {
            Transform stage = root.Find("CenterStage");
            if (stage != null)
            {
                for (int i = 0; i < CharacterEquipment.SlotCount; i++)
                {
                    Transform t = stage.Find("EquipBtn_" + i);
                    if (t == null) continue;

                    Button b = t.GetComponent<Button>();
                    if (b == null) continue;

                    equipButtons.Add(b);

                    Transform iconT = t.Find("Icon");
                    equipButtonIcons.Add(iconT != null ? iconT.GetComponent<Image>() : null);
                }
            }
        }

        if (equipListPanel == null)
        {
            Transform t = root.Find("RightPanel");
            if (t != null) equipListPanel = t.gameObject;
        }
        if (equipListTitle == null)
        {
            Transform t = root.Find("RightPanel/Title");
            if (t != null) equipListTitle = t.GetComponent<TMP_Text>();
        }
        if (equipListContent == null)
        {
            Transform t = root.Find("RightPanel/Scroll/Viewport/Content");
            if (t != null) equipListContent = t;
        }
        if (equipListCloseButton == null)
        {
            Transform t = root.Find("RightPanel/CloseBtn");
            if (t != null) equipListCloseButton = t.GetComponent<Button>();
        }

        if (equipInfoPanel == null)
        {
            Transform t = root.Find("InfoPanel");
            if (t != null) equipInfoPanel = t.gameObject;
        }
        if (equipInfoIcon == null)
        {
            Transform t = root.Find("InfoPanel/Icon");
            if (t != null) equipInfoIcon = t.GetComponent<Image>();
        }
        if (equipInfoName == null)
        {
            Transform t = root.Find("InfoPanel/Name");
            if (t != null) equipInfoName = t.GetComponent<TMP_Text>();
        }
        if (equipInfoDesc == null)
        {
            Transform t = root.Find("InfoPanel/Desc");
            if (t != null) equipInfoDesc = t.GetComponent<TMP_Text>();
        }
        if (equipInfoStats == null)
        {
            Transform t = root.Find("InfoPanel/Stats");
            if (t != null) equipInfoStats = t.GetComponent<TMP_Text>();
        }
        if (equipConfirmButton == null)
        {
            Transform t = root.Find("InfoPanel/ConfirmBtn");
            if (t != null) equipConfirmButton = t.GetComponent<Button>();
        }
        if (equipInfoCloseButton == null)
        {
            Transform t = root.Find("InfoPanel/CloseBtn");
            if (t != null) equipInfoCloseButton = t.GetComponent<Button>();
        }

        if (panelCloseButton == null)
        {
            Transform t = root.Find("CloseBtn");
            if (t != null) panelCloseButton = t.GetComponent<Button>();
        }

        // 事件绑定
        if (expandButton != null)
        {
            expandButton.onClick.RemoveListener(OnExpandClicked);
            expandButton.onClick.AddListener(OnExpandClicked);
        }
        if (collapseButton != null)
        {
            collapseButton.onClick.RemoveListener(OnCollapseClicked);
            collapseButton.onClick.AddListener(OnCollapseClicked);
        }
        if (equipListCloseButton != null)
        {
            equipListCloseButton.onClick.RemoveListener(OnListCloseClicked);
            equipListCloseButton.onClick.AddListener(OnListCloseClicked);
        }
        if (equipConfirmButton != null)
        {
            equipConfirmButton.onClick.RemoveListener(ConfirmEquip);
            equipConfirmButton.onClick.AddListener(ConfirmEquip);
        }
        if (equipInfoCloseButton != null)
        {
            equipInfoCloseButton.onClick.RemoveListener(OnInfoCloseClicked);
            equipInfoCloseButton.onClick.AddListener(OnInfoCloseClicked);
        }
        if (panelCloseButton != null)
        {
            panelCloseButton.onClick.RemoveListener(Close);
            panelCloseButton.onClick.AddListener(Close);
        }
    }
}
