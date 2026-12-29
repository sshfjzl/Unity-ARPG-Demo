using UnityEngine;

/// <summary>
/// 状态基类。
///
/// 重要：状态是**普通 C# 类**，不是 MonoBehaviour。
/// 所以状态里没有 transform、没有 Unity 的 Update、也不能挂到 GameObject 上。
/// 想拿数据只能通过 Initial 传进来的 owner（PlayerModol / EnemyBase）。
///
/// 生命周期只有四步：
///   创建（StateMachine 第一次用到时）→ Initial 一次
///   进入 → Enter（在这里注册 Update）
///   退出 → Exit（在这里撤销 Update）
///   销毁 → Dispose（默认什么都不做）
/// </summary>
public abstract class StateBase
{
    /// <summary>
    /// 初始化。只做「拿引用」这一件事，不要在这里写游戏逻辑。
    /// 每个状态实例一辈子只调一次（由 StateMachine 保证）。
    /// </summary>
    public abstract void Initial(IStateMachineOwner owner);

    /// <summary>
    /// 进入状态。Update 的注册放这里——
    /// 这样只有「当前状态」在跑 Update，其他状态是静止的，不会互相抢输入。
    /// </summary>
    public abstract void Enter();

    /// <summary>
    /// 退出状态。**必须**把 Enter 里注册的东西全部撤销，
    /// 否则旧状态会继续收 Update，表现为「切了状态但旧逻辑还在跑」。
    /// </summary>
    public abstract void Exit();

    /// <summary>
    /// 每个状态的逐帧逻辑。由 MonoManager 统一驱动，不是 Unity 的 Update。
    /// </summary>
    public abstract void Update();

    /// <summary>
    /// 销毁时的清理。默认空实现——需要释放资源（事件、协程）的状态才 override。
    /// 原来这里写成抽象方法，结果两个子类都只写了个空方法，等于逼所有人写废话。
    /// </summary>
    public virtual void Dispose() { }
}
