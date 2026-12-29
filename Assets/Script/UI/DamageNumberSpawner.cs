using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 伤害数字系统：挂在 Game 场景里的一个空物体上，模板对象也是场景里预先做好的。
///
/// 场景结构（用菜单 Tools/伤害数字/在 Game 场景创建伤害数字系统 一键生成）：
///   DamageNumberSystem   ← 挂本脚本
///     └─ Template        ← 预先做好的数字对象（默认失活）：字体 / 字号 / 描边都在它身上改
///
/// 玩家攻击命中敌人时，EnemyBase 会自动调用 DamageNumberSpawner.Show(伤害, 命中点)，
/// 在命中点上方弹出一个数字（同一批对象循环使用，不会每次都 Instantiate）。
/// </summary>
[DisallowMultipleComponent]
public class DamageNumberSpawner : MonoBehaviour
{
    public static DamageNumberSpawner Instance;

    [Header("模板（场景里预先做好的伤害数字，默认失活；字体/字号在它身上设）")]
    public DamageNumber template;

    [Header("池大小：预先复制这么多份循环使用（全忙时复用最老的）")]
    public int poolSize = 20;

    [Header("出现位置")]
    [Tooltip("相对命中点往上偏移多少")]
    public Vector3 worldOffset = new Vector3(0f, 1.6f, 0f);
    [Tooltip("随机散开半径，避免多个数字完全重叠")]
    public float spreadRadius = 0.35f;

    [Header("颜色渐变（左上 → 右下）")]
    public Color colorTopLeft = new Color(0.55f, 0f, 0f, 1f);   // 深红
    public Color colorBottomRight = Color.white;                // 纯白

    [Header("表现")]
    public float duration = 0.9f;
    public float riseDistance = 1.6f;
    public float punchScale = 1.3f;
    [Tooltip("数字整体大小：1 = 用模板本来的大小；嫌大就调小（比如 0.5）")]
    public float numberScale = 1f;
    public bool faceCamera = true;

    private readonly List<DamageNumber> pool = new List<DamageNumber>();
    private int nextIndex;

    void Awake()
    {
        Instance = this;
        BuildPool();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void BuildPool()
    {
        pool.Clear();

        if (template == null)
        {
            Debug.LogWarning("[伤害数字] 没设置 Template（模板），数字不会显示。"
                             + "可以用菜单 Tools/伤害数字/在 Game 场景创建伤害数字系统 一键生成。");
            return;
        }

        template.gameObject.SetActive(false);

        int count = Mathf.Max(1, poolSize);
        for (int i = 0; i < count; i++)
        {
            DamageNumber n = Instantiate(template, transform);
            n.name = "DamageNumber_" + i;
            n.Init(this);
            n.gameObject.SetActive(false);
            pool.Add(n);
        }
    }

    /// <summary>在 worldPosition 上方弹一个伤害数字</summary>
    public void Spawn(float damage, Vector3 worldPosition)
    {
        if (pool.Count == 0) return;

        // 找一个空闲的；全在播就复用最老的那个
        DamageNumber n = null;
        for (int i = 0; i < pool.Count; i++)
        {
            int idx = (nextIndex + i) % pool.Count;
            if (pool[idx] != null && !pool[idx].IsPlaying)
            {
                n = pool[idx];
                nextIndex = (idx + 1) % pool.Count;
                break;
            }
        }
        if (n == null)
        {
            n = pool[nextIndex];
            nextIndex = (nextIndex + 1) % pool.Count;
        }
        if (n == null) return;

        n.colorTopLeft = colorTopLeft;
        n.colorBottomRight = colorBottomRight;
        n.duration = duration;
        n.riseDistance = riseDistance;
        n.spreadRadius = spreadRadius;
        n.punchScale = punchScale;
        n.scaleMultiplier = numberScale;
        n.faceCamera = faceCamera;

        n.Play(damage, worldPosition + worldOffset, Camera.main);
    }

    /// <summary>数字播完后由 DamageNumber 回调（对象直接失活，不需要额外处理）</summary>
    public void Release(DamageNumber number)
    {
    }

    /// <summary>便捷调用（敌人受击时用）</summary>
    public static void Show(float damage, Vector3 worldPosition)
    {
        if (Instance != null) Instance.Spawn(damage, worldPosition);
    }
}
