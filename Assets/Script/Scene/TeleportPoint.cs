using UnityEngine;

/// <summary>
/// 传送点：挂在场景里任意一个物体上（比如村口的路牌、旗帜）。
/// 展开地图时会按下面的顺序，对应到你在 Canvas 里预先摆好的传送按钮。
/// </summary>
[DisallowMultipleComponent]
public class TeleportPoint : MonoBehaviour
{
    [Header("显示")]
    [Tooltip("地图按钮上显示的名字")]
    public string title = "传送点";

    [Tooltip("右侧介绍栏里显示的介绍文字")]
    [TextArea(3, 10)]
    public string description = "";

    [Tooltip("第二段介绍（显示在介绍栏的 Desc2 上）。留空 = 自动隐藏 Desc2 那个文本")]
    [TextArea(2, 10)]
    public string description2 = "";

    [Tooltip("按钮顺序：数字小的排前面（同一个顺序时按名字排）")]
    public int order = 0;

    [Header("落点")]
    [Tooltip("传送落点 = 本物体位置 + 这个偏移。默认 z -2（你要的「z轴 -2」）")]
    public Vector3 offset = new Vector3(0f, 0f, -2f);

    /// <summary>角色实际会被放到的世界坐标</summary>
    public Vector3 Destination { get { return transform.position + offset; } }

#if UNITY_EDITOR
    void OnDrawGizmosSelected()
    {
        // 青圈 = 传送点位置，绿圈 = 角色实际站位
        Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.9f);
        Gizmos.DrawWireSphere(transform.position, 1.5f);

        Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.9f);
        Gizmos.DrawWireSphere(Destination, 0.6f);
        Gizmos.DrawLine(transform.position, Destination);
    }
#endif
}
