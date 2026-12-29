using System;
using UnityEngine;


/// <summary>
/// 任务处理管理器
/// </summary>

public class MonoManager : SingleMono<MonoManager>
{
    private Action updateAction;

    public void AddUpdateAction(Action task)
    {
        updateAction += task;
    }

    public void RemoveUpdateAction(Action task)
    {
        updateAction -= task;
    }

    void Update()
    {
        if (updateAction == null) return;

        //逐个执行回调，并隔离异常；确保一个回调的失败不会影响其余回调
        foreach (Action action in updateAction.GetInvocationList())
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                Debug.LogError("更新回调异常(已隔离处理):" + e);
            }
        }
    }
}
