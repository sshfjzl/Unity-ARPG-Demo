using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public class BagSlots : MonoBehaviour, IPointerClickHandler
{
    private int selfIndex;
    public ItemInfo selfItem {  get; private set; }

    /// <summary>
    /// 这一格里那件东西在背包数据里的唯一编号（uid）。
    /// 装备要用它来判断“这一件”是不是被穿走了 —— 光看 itemid 分不出两件同 id 的装备。
    /// </summary>
    public int selfUid { get; private set; } = -1;

    private Image selfImge;
    private Text selfNum;

    public void OnPointerClick(PointerEventData eventData)
    {
        if (selfItem == null) return;

        // 找到 BagWnd 并通知显示详情
        BagWnd bagWnd = WndManager.Instance.GetWnd<BagWnd>();
        if (bagWnd != null)
        {
            bagWnd.ShowDetail(selfItem, selfUid);
        }
    }


    public bool HasItem()
    {
        if(selfItem == null)
        {
            return false;
        }else if(selfItem != null)
        {
            return true;
        }
        return false;
    }

    public bool ItemCanAdd()
    {
        if(selfItem.itmesortenum == ItemSortEnum.consumable)
        {
            return true;
        }
        else
        {
            return false;
        }
    }

    public void SetItem(ItemInfo itemInfo, int uid = -1)
    {
        selfItem = itemInfo;
        selfUid = uid;
        selfNum.gameObject.SetActive(true);
        Sprite sp = Resources.Load<Sprite>("Icon/" + itemInfo.itemspname);
        selfImge.sprite = sp;
        selfImge.color = Color.white;
        // 消耗品显示数量（同一物品堆叠在一起），装备不显示数量
        if (selfItem.IsConsumable)
        {
            selfNum.text = itemInfo.itemcount.ToString();
        }
        else
        {
            selfNum.text = "";
        }
    }

    public void AddItem(int count)
    {
        selfItem.itemcount += count;
        selfNum.text = selfItem.itemcount.ToString();
    }

    public void Initial(int index)
    {
        selfIndex = index;
        //gameobject优先从全局找，transform会优先从自己的子物体里找
        selfImge = transform.Find("Itme").GetComponent<Image>();
        selfNum = transform.Find("num").GetComponent<Text>();
        Clear();
    }

    public void Clear()
    {
        selfImge.color = Color.clear;
        selfNum.text = "";
        selfItem = null;
        selfUid = -1;
    }
}
