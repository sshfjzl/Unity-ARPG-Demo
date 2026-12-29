using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// “删除所有游戏数据”按钮。
///
/// 用法：在 GameStart 场景里选中你自己建的 remove 按钮 →
///       Add Component → ResetGameDataButton（按钮的 OnClick 不用手配，脚本会自己绑）。
///
/// 点一下会做这三件事（可以在 Inspector 里逐项开关）：
///   1) 删除存档文件 save.json —— 位置 / 血量 / 当前角色都不再恢复；
///   2) 清空背包数据；
///   3) 清空敌人的刷新记录 —— 下次进游戏敌人全部是活着的。
///
/// 效果就是“一切回到刚开始”：再进 Game 场景时玩家满血、在出生点、背包空的、敌人都在。
/// </summary>
[DisallowMultipleComponent]
public class ResetGameDataButton : MonoBehaviour
{
    [Header("要清除的数据（默认全勾）")]
    [Tooltip("删除存档文件 save.json")]
    public bool clearSaveFile = true;
    [Tooltip("清空背包里的东西")]
    public bool clearBag = true;
    [Tooltip("清空敌人的刷新记录（让敌人全部复活）")]
    public bool clearEnemyRespawn = true;

    [Header("按钮（留空 = 自动取自己身上的 Button）")]
    public Button button;

    [Header("日志")]
    public bool logEnabled = true;

    void Awake()
    {
        if (button == null) button = GetComponent<Button>();
        if (button == null) button = GetComponentInChildren<Button>(true);

        if (button != null)
        {
            button.onClick.RemoveListener(ResetAll);
            button.onClick.AddListener(ResetAll);
        }
        else
        {
            Debug.LogWarning("[删档] " + name + " 上没有找到 Button 组件，按钮点了不会有反应");
        }
    }

    /// <summary>点击时执行：清空所有游戏数据</summary>
    public void ResetAll()
    {
        // 1) 存档文件（SaveManager.DeleteSave 里面同时会把背包也清空）
        if (clearSaveFile && SaveManager.Instance != null)
        {
            SaveManager.Instance.DeleteSave();
        }

        // 2) 只清背包（没删存档文件、但想清背包时）
        if (clearBag && !clearSaveFile)
        {
            BagModel.Instance.Clear();
        }

        // 3) 敌人刷新记录
        if (clearEnemyRespawn && EnemyRespawnManager.Instance != null)
        {
            EnemyRespawnManager.Instance.ClearRecords();
        }

        if (logEnabled)
            Debug.Log("[删档] 已删除所有游戏数据，下次进入游戏就是全新开始");
    }
}
