using TMPro;
using UnityEngine;

/// <summary>
/// 单个伤害数字：向上飘 + 淡出，并且文字本身按“左上深红 → 右下纯白”做渐变。
///
/// 不用每次 Instantiate —— 由 DamageNumberSpawner 从场景里的模板提前复制好一批循环使用。
/// 字体 / 字号 / 描边等外观全部在场景里的模板对象上设置，脚本不会覆盖。
/// </summary>
[DisallowMultipleComponent]
public class DamageNumber : MonoBehaviour
{
    [Tooltip("显示数字的 TMP（留空会自动找自己 / 子物体上的）")]
    public TMP_Text label;

    [Header("颜色渐变（左上 → 右下）")]
    public Color colorTopLeft = new Color(0.55f, 0f, 0f, 1f);   // 深红
    public Color colorBottomRight = Color.white;                // 纯白

    [Header("表现")]
    public float duration = 0.9f;       // 存活时间
    public float riseDistance = 1.6f;   // 向上飘多高
    public float spreadRadius = 0.35f;  // 出现位置的随机散开半径
    public float punchScale = 1.3f;     // 刚出现时的放大倍数
    public float scaleMultiplier = 1f;  // 整体大小（1 = 用模板本来的大小）
    public bool faceCamera = true;

    private DamageNumberSpawner owner;
    private Vector3 startPos;
    private float life;
    private float baseScale = 1f;

    public bool IsPlaying { get; private set; }

    void Awake()
    {
        if (label == null) label = GetComponent<TMP_Text>();
        if (label == null) label = GetComponentInChildren<TMP_Text>(true);
        baseScale = transform.localScale.x;
        if (baseScale <= 0f) baseScale = 1f;
    }

    public void Init(DamageNumberSpawner ownerSpawner)
    {
        owner = ownerSpawner;
    }

    /// <summary>播放一次伤害数字</summary>
    public void Play(float damage, Vector3 worldPosition, Camera cam)
    {
        if (label == null) return;

        startPos = worldPosition;
        if (spreadRadius > 0f)
        {
            Vector2 r = Random.insideUnitCircle * spreadRadius;
            startPos += new Vector3(r.x, 0f, r.y);
        }

        transform.position = startPos;
        transform.localScale = Vector3.one * (baseScale * Mathf.Max(0.01f, scaleMultiplier));

        label.text = Mathf.RoundToInt(damage).ToString();
        // ⚠ 不要用 label.alpha 做淡出：TMP 的 alpha 会重建顶点色，
        //    把下面做的渐变色覆盖掉（表现就是数字变成纯白）。
        ApplyGradient(label, colorTopLeft, colorBottomRight, 1f);

        if (faceCamera && cam != null)
            transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position);

        life = 0f;
        IsPlaying = true;
        gameObject.SetActive(true);
    }

    void Update()
    {
        if (!IsPlaying) return;

        life += Time.deltaTime;
        float t = Mathf.Clamp01(life / duration);

        // 上飘
        transform.position = startPos + Vector3.up * (riseDistance * t);

        // 出现时弹一下，然后略微收缩
        float punch = 1f + (punchScale - 1f) * Mathf.Exp(-8f * t);
        float shrink = Mathf.Lerp(1f, 0.85f, t);
        transform.localScale = Vector3.one * (baseScale * Mathf.Max(0.01f, scaleMultiplier) * punch * shrink);

        // 淡出：重新写一遍顶点色（渐变 + 透明度一起），这样渐变不会被覆盖
        ApplyGradient(label, colorTopLeft, colorBottomRight, 1f - Mathf.Pow(t, 3f));

        if (faceCamera && Camera.main != null)
            transform.rotation = Quaternion.LookRotation(transform.position - Camera.main.transform.position);

        if (t >= 1f) Release();
    }

    private void Release()
    {
        IsPlaying = false;
        gameObject.SetActive(false);
        if (owner != null) owner.Release(this);
    }

    /// <summary>给文字逐顶点上色：左上角深红 → 右下角纯白；alphaMultiplier 用来整体淡出</summary>
    public static void ApplyGradient(TMP_Text text, Color topLeft, Color bottomRight, float alphaMultiplier = 1f)
    {
        if (text == null) return;

        alphaMultiplier = Mathf.Clamp01(alphaMultiplier);

        text.ForceMeshUpdate();
        TMP_TextInfo info = text.textInfo;
        if (info == null || info.characterCount == 0) return;

        // 用整段文字的顶点包围盒做归一化基准
        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        for (int i = 0; i < info.meshInfo.Length; i++)
        {
            Vector3[] vs = info.meshInfo[i].vertices;
            if (vs == null) continue;

            int count = info.meshInfo[i].vertexCount;
            for (int v = 0; v < count && v < vs.Length; v++)
            {
                Vector3 p = vs[v];
                if (p.x < minX) minX = p.x;
                if (p.x > maxX) maxX = p.x;
                if (p.y < minY) minY = p.y;
                if (p.y > maxY) maxY = p.y;
            }
        }
        if (maxX <= minX || maxY <= minY) return;

        for (int i = 0; i < info.characterCount; i++)
        {
            TMP_CharacterInfo ci = info.characterInfo[i];
            if (!ci.isVisible) continue;

            int mi = ci.materialReferenceIndex;
            if (mi < 0 || mi >= info.meshInfo.Length) continue;

            Vector3[] verts = info.meshInfo[mi].vertices;
            Color32[] cols = info.meshInfo[mi].colors32;
            if (verts == null || cols == null) continue;

            int vi = ci.vertexIndex;
            for (int v = 0; v < 4; v++)
            {
                if (vi + v >= verts.Length || vi + v >= cols.Length) break;

                Vector3 p = verts[vi + v];
                float u = Mathf.InverseLerp(minX, maxX, p.x);   // 左 → 右
                float w = Mathf.InverseLerp(maxY, minY, p.y);   // 上 → 下
                float t = Mathf.Clamp01((u + w) * 0.5f);
                Color c = Color.Lerp(topLeft, bottomRight, t);
                c.a *= alphaMultiplier;
                cols[vi + v] = c;
            }
        }

        text.UpdateVertexData(TMP_VertexDataUpdateFlags.Colors32);
    }
}
