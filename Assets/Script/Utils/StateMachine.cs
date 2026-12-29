using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 状态机的宿主标记接口。目前没有成员，只用来在编译期约束「谁能当 owner」。
/// </summary>
public interface IStateMachineOwner { }

/// <summary>
/// 角色状态机。只管三件事：
///   ① 切换状态（EnterState&lt;T&gt;）
///   ② 缓存状态实例（同一个状态只 new 一次）
///   ③ 停掉时统一清理（Stop）
///
/// 为什么要有这个类：以前是在 PlayerModol 里写 switch 判断当前状态，
/// 加一个状态就要改 switch、改枚举、改 Update 里的 if。状态一多就失控。
/// 现在加状态 = 加一个类 + 在 switch 里加一行，旧状态一行都不用动。
/// </summary>
public class StateMachine
{
    private StateBase currentState;
    private readonly IStateMachineOwner owner;

    // key = 状态类型，value = 状态实例。
    // 为什么用字典缓存：状态是普通类，每次切换都 new 会产生 GC；
    // 而且 Initial 里要查组件（GetComponent），每次都查也是浪费。
    private readonly Dictionary<Type, StateBase> stateDic = new Dictionary<Type, StateBase>();

    public StateMachine(IStateMachineOwner owner)
    {
        this.owner = owner;
    }

    /// <summary>当前状态。给外部读，用来反查「现在到底是哪个状态」。</summary>
    public StateBase CurrentState
    {
        get { return currentState; }
    }

    /// <summary>
    /// 切到 T 状态。
    /// 如果已经是这个状态，直接返回——不加这一句，每帧调一次就会每帧 Exit + Enter，
    /// 表现是动画反复重播、音效重复播放。
    /// </summary>
    public void EnterState<T>() where T : StateBase, new()
    {
        if (currentState != null && currentState.GetType() == typeof(T)) return;

        // 先退出旧的，再进新的。顺序不能反，否则旧状态的 Exit 会把新状态的注册撤掉
        if (currentState != null) currentState.Exit();

        currentState = GetOrCreate<T>();
        currentState.Enter();
    }

    /// <summary>
    /// 取状态实例：缓存里有就复用，没有就 new 一个并 Initial。
    /// 私有——外部只应该通过 EnterState 进来，不允许绕过状态机直接拿实例。
    /// </summary>
    private StateBase GetOrCreate<T>() where T : StateBase, new()
    {
        Type type = typeof(T);

        if (stateDic.TryGetValue(type, out StateBase state)) return state;

        state = new T();
        state.Initial(owner);
        stateDic.Add(type, state);
        return state;
    }

    /// <summary>
    /// 重进当前状态：先 Exit 再 Enter。
    /// 用在「切换角色模型后 Animator 被换掉，必须重播一次」这种场合。
    /// </summary>
    public void RestartCurrentState()
    {
        if (currentState == null) return;

        Type type = currentState.GetType();
        currentState.Exit();

        if (stateDic.TryGetValue(type, out StateBase state))
        {
            state.Enter();
            currentState = state;
        }
    }

    /// <summary>
    /// 停掉状态机：退出当前状态 + 清空缓存。宿主销毁时调。
    /// 注意这里不 Dispose 就清字典的话，状态里挂的引用会一直活着。
    /// </summary>
    public void Stop()
    {
        if (currentState != null)
        {
            currentState.Exit();
            currentState = null;
        }

        foreach (StateBase state in stateDic.Values) state.Dispose();
        stateDic.Clear();
    }
}
