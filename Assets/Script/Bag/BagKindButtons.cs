using UnityEngine;

/// <summary>
/// 背包左侧「分类按钮」的事件接收器。
///
/// 为什么需要它：BagWnd 是普通 C# 类（不是 MonoBehaviour），Inspector 里拖不进按钮的 OnClick，
/// 所以把本脚本挂在**背包窗口的根物体上**（也就是 BagWnd 预制体的根节点），
/// 然后让按钮的 OnClick 指向它就行。
/// </summary>
[DisallowMultipleComponent]
public class BagKindButtons : MonoBehaviour
{
    /// <summary>按分类显示：kind = 0 装备 / 1 消耗品（对应 bag.json 里的 itemkind）</summary>
    public void ShowKind(int kind)
    {
        BagWnd bag = GetBag();
        if (bag == null)
        {
            Debug.LogWarning("[背包] 分类按钮没生效：背包窗口还没被创建过（先打开一次背包）");
            return;
        }
        bag.SetKind(kind);
    }

    // 下面两个是给 Inspector 里直接选用的（带参数的 ShowKind 也能绑，填数字即可）
    public void ShowEquipments() { ShowKind(0); }     // 装备
    public void ShowConsumables() { ShowKind(1); }    // 消耗品

    private BagWnd GetBag()
    {
        WndManager wnd = WndManager.Instance;
        if (wnd == null || !wnd.IsInitialized) return null;
        return wnd.GetWnd<BagWnd>();
    }
}
