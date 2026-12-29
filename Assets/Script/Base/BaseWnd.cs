using UnityEngine;

/// <summary>
/// 窗口基类。每个窗口是一个**普通 C# 类**（不是 MonoBehaviour），
/// 由 WndManager 用 new() 创建，自己负责从 Resources 里实例化一个预制体。
///
/// 为什么不把窗口做成 MonoBehaviour：
/// 做成组件就要在场景里预先摆好，然后靠 SetActive 开关；
/// 做成普通类可以让「谁什么时候被创建」完全由 WndManager 决定，
/// 场景里就不需要摆这些窗口。
///
/// 代价：预制体必须放在 Resources 下，而且名字必须和类名一致。
/// </summary>
public abstract class BaseWnd
{
    /// <summary>这个窗口的根节点。CreateWnd 之后才有值，之前是 null。</summary>
    public Transform SelfTransform { get; private set; }

    /// <summary>
    /// 从 Resources/Prefabs/&lt;窗口类名&gt; 实例化窗口，挂到 canvas 下。
    /// 约定：预制体名 == 类名（BagWnd → Resources/Prefabs/BagWnd.prefab）。
    /// </summary>
    public void CreateWnd(string wndName, Transform canvas)
    {
        GameObject prefab = Resources.Load<GameObject>("Prefabs/" + wndName);

        // 原来这里没有判空：预制体找不到时 Instantiate(null) 会抛异常，
        // 而且报的是「实例化失败」，看不出真正原因是「名字写错了」。
        if (prefab == null)
        {
            Debug.LogError("[窗口] 找不到预制体 Resources/Prefabs/" + wndName + "，预制体名必须和窗口类名一致");
            return;
        }

        GameObject clone = Object.Instantiate(prefab);
        SelfTransform = clone.transform;
        SelfTransform.SetParent(canvas, false);
    }

    /// <summary>子类在这里拿自己身上的引用、绑按钮。CreateWnd 之后调，一辈子只调一次。</summary>
    public abstract void Initial();

    public void OpenWnd()
    {
        if (SelfTransform == null) return;
        SelfTransform.gameObject.SetActive(true);
        UIManager.Instance.OpenUI();
    }

    public void CloseWnd()
    {
        if (SelfTransform == null) return;
        SelfTransform.gameObject.SetActive(false);
        UIManager.Instance.CloseUI();
    }
}
