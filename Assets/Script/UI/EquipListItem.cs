using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 装备列表里的一条（预创建好，默认失活）。
/// 只负责把一件物品显示出来，点击后把「itemid + uid」报给 CharacterPanelUI。
///
/// ★ 为什么要带 uid：背包里可能有两把一模一样（同 itemid）的剑。
///   只看 itemid 分不出是哪一把，就没法各自穿在不同角色身上。uid 才是"这一把"。
/// </summary>
public class EquipListItem : MonoBehaviour
{
    public Button button;
    public Image icon;
    public TMP_Text nameText;
    public TMP_Text countText;

    private int itemId = -1;
    private int uid = -1;
    private CharacterPanelUI owner;
    private bool bound;

    void Awake()
    {
        EnsureBind();
        if (owner == null) owner = GetComponentInParent<CharacterPanelUI>(true);
    }

    /// <summary>
    /// 绑定点击。
    /// ⚠ 列表条目也是默认失活的，失活时 Awake 不执行，所以填数据前也要确保绑上。
    /// </summary>
    private void EnsureBind()
    {
        if (bound) return;

        if (button == null) button = GetComponent<Button>();
        if (button == null) button = GetComponentInChildren<Button>(true);

        if (button != null)
        {
            button.onClick.RemoveListener(OnClick);
            button.onClick.AddListener(OnClick);
            bound = true;
        }
    }

    public void SetOwner(CharacterPanelUI panel)
    {
        owner = panel;
        EnsureBind();
    }

    /// <summary>填数据（itemId &lt; 0 表示这条隐藏）</summary>
    public void SetItem(int id, int uidValue = -1)
    {
        EnsureBind();
        if (owner == null) owner = GetComponentInParent<CharacterPanelUI>(true);

        itemId = id;
        uid = uidValue;

        if (id < 0)
        {
            gameObject.SetActive(false);
            return;
        }

        ItemInfo info = DateManager.Instance.GetItme(id);
        if (info == null)
        {
            gameObject.SetActive(false);
            return;
        }

        gameObject.SetActive(true);

        if (nameText != null) nameText.text = info.itemname;

        if (icon != null)
        {
            Sprite sp = Resources.Load<Sprite>("Icon/" + info.itemspname);
            if (sp != null)
            {
                icon.sprite = sp;
                icon.color = Color.white;
            }
            else
            {
                icon.color = Color.clear;
            }
        }

        if (countText != null)
        {
            // 装备是一件一格：这一条就是「这一件」，数量按 uid 算（永远是 1，所以不显示数字）
            int count = 0;
            BagModel model = BagModel.Instance;
            for (int i = 0; i < model.Items.Count; i++)
            {
                BagItem it = model.Items[i];
                if (uid >= 0)
                {
                    if (it.uid == uid) { count = it.count; break; }
                }
                else if (it.itemid == id) { count = it.count; break; }
            }

            countText.text = count > 1 ? ("x" + count) : "";
        }
    }

    private void OnClick()
    {
        if (owner != null && itemId >= 0) owner.OnEquipItemClicked(itemId, uid);
    }
}
