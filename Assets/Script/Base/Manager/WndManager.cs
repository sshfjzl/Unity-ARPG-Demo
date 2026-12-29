using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 窗口管理器。全局只有一个，负责「按需创建 + 开关窗口」。
///
/// 和「场景里摆好一堆面板再 SetActive」的区别：
/// 窗口第一次被打开时才实例化，之后一直留着复用。
/// 好处是启动时不用加载全部 UI；坏处是第一次打开有一次性卡顿。
///
/// 加一个新窗口要动的地方：① 写一个继承 BaseWnd 的类 ② 预制体放进 Resources/Prefabs 且同名。
/// 这个类本身不用改。
/// </summary>
public class WndManager : SingleTon<WndManager>
{
    private Dictionary<string, BaseWnd> dic_allwnd;
    private Transform trans_canvas;
    private float wndScale = 1f;

    /// <summary>场景加载后由 GameManager 调一次，传进「窗口要挂到哪个 Canvas」。</summary>
    public void Initial(Transform canvas)
    {
        dic_allwnd = new Dictionary<string, BaseWnd>();
        trans_canvas = canvas;
    }

    /// <summary>
    /// 有没有 Initial 过。
    /// 没初始化就查窗口会空引用，所以每个公开方法第一句都先问这个。
    /// </summary>
    public bool IsInitialized
    {
        get { return dic_allwnd != null; }
    }

    public void SetWndScale(float scale)
    {
        wndScale = scale;
    }

    /// <summary>
    /// 打开 T 窗口。创建过就只 SetActive，没创建过才 new + 实例化预制体。
    /// key 用 typeof(T).Name，所以**类名就是预制体名**，改名要两边一起改。
    /// </summary>
    public void OpenWnd<T>() where T : BaseWnd, new()
    {
        if (!IsInitialized)
        {
            Debug.LogError("[窗口] WndManager 还没 Initial，先调 WndManager.Instance.Initial(canvas)");
            return;
        }

        string wndName = typeof(T).Name;

        if (dic_allwnd.TryGetValue(wndName, out BaseWnd exist))
        {
            if (exist.SelfTransform.gameObject.activeSelf) return;   // 已经开着，什么都不做
            exist.OpenWnd();
            return;
        }

        // 第一次打开：创建 → 初始化 → 设缩放 → 登记 → 打开。
        // 顺序不能换：Initial 里可能会用 localScale 算东西，登记要在打开之前（防止 Open 里又调 Open 死循环）
        T wnd = new T();
        wnd.CreateWnd(wndName, trans_canvas);
        if (wnd.SelfTransform == null) return;      // 预制体没找到，CreateWnd 已经报过错

        wnd.Initial();
        wnd.SelfTransform.localScale = Vector3.one * wndScale;
        dic_allwnd.Add(wndName, wnd);
        wnd.OpenWnd();
    }

    public void CloseWnd<T>() where T : BaseWnd, new()
    {
        if (!IsInitialized) return;

        if (dic_allwnd.TryGetValue(typeof(T).Name, out BaseWnd wnd)) wnd.CloseWnd();
    }

    /// <summary>取窗口实例，没有就返回 null——调用方必须判空，别直接点。</summary>
    public T GetWnd<T>() where T : BaseWnd
    {
        if (!IsInitialized) return null;

        if (dic_allwnd.TryGetValue(typeof(T).Name, out BaseWnd wnd)) return wnd as T;
        return null;
    }

    /// <summary>清空所有登记。切场景前调，避免旧场景的窗口引用残留。</summary>
    public void ClearAll()
    {
        dic_allwnd?.Clear();
        trans_canvas = null;
    }
}
