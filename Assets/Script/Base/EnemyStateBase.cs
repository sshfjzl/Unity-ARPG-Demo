using UnityEngine;


/// <summary>
/// 敌人状态基类
/// </summary>

public class EnemyStateBase : StateBase
{
    protected EnemyBase enemyModol;
    protected float enterTime;
    protected float chaseTargetTime;

    public override void Initial(IStateMachineOwner owner)
    {
        enemyModol = (EnemyBase)owner;
    }

    public override void Enter()
    {
        //排查错误若发现有方法没有成功输入可在进入时添加，退出时删去即可
        MonoManager.Instance.AddUpdateAction(Update);
    }

    public override void Exit()
    {
        MonoManager.Instance.RemoveUpdateAction(Update);
    }
    public override void Update()
    {
        
    }
}
