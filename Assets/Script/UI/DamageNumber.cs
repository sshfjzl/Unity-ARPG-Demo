using TMPro;
using UnityEngine;

/// <summary>
/// 单个伤害数字：向上飘 + 淡出，并且文字本身按“左上深红 → 右下纯白”做渐变。
///
/// 不用每次 Instantiate —— 由 DamageNumberSpawner 从场景里的模板提前复制好一批循环使用。
/// 字体 / 字号 / 描边等外观全部在场景里的模板对象上设置，脚本不会覆盖。
/// </summary>
[DefaultExecutionOrder(100)]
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

    private Vector3 hitPoint;
    private Vector3 startPos;
    private float life;
    private Vector3 baseScale;
    private Camera viewCamera;

    public bool IsPlaying { get; private set; }

    public void Init()
    {
        // 模板处于失活状态，首次 Play 前不会执行 Awake。
        if (label == null) label = GetComponentInChildren<TMP_Text>(true);
        baseScale = transform.localScale;
    }

    public void Play(float damage, Vector3 worldPosition, Vector3 offset, Camera cam)
    {
        if (label == null) return;
        hitPoint = worldPosition;
        startPos = worldPosition + offset;
        if (spreadRadius > 0f)
        {
            Vector2 r = Random.insideUnitCircle * spreadRadius;
            startPos += new Vector3(r.x, 0f, r.y);
        }

        viewCamera = cam;
        life = 0f;
        IsPlaying = true;
        gameObject.SetActive(true);
        label.text = Mathf.RoundToInt(damage).ToString();
        DrawFrame(0f);
    }

    void LateUpdate()
    {
        if (!IsPlaying) return;
        life += Time.deltaTime;
        if (life >= duration)
        {
            Release();
            return;
        }
        DrawFrame(life / duration);
    }

    private void DrawFrame(float t)
    {
        Vector3 pos = startPos + Vector3.up * (riseDistance * t);
        float scale = Mathf.Max(0.01f, scaleMultiplier);
        if (viewCamera == null || !viewCamera.isActiveAndEnabled) viewCamera = Camera.main;
        if (faceCamera && viewCamera != null)
        {
            transform.rotation = viewCamera.transform.rotation;
            Vector3 screen = viewCamera.WorldToViewportPoint(pos);
            if (screen.z > viewCamera.nearClipPlane)
            {
                // 仅限制画面内命中点的上飘高度，转身后不让数字粘在屏幕边缘。
                if (screen.y > 0.94f && viewCamera.WorldToViewportPoint(hitPoint).y <= 1f)
                {
                    screen.y = 0.94f;
                    pos = viewCamera.ViewportToWorldPoint(screen);
                }
                // 以视野内 7 米的垂直跨度为基准，滚轮缩放不改变飘字的屏幕尺寸。
                float halfHeight = viewCamera.orthographic ? viewCamera.orthographicSize
                    : screen.z * Mathf.Tan(viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
                scale *= halfHeight / 3.5f;
            }
        }

        transform.position = pos;
        float punch = 1f + (punchScale - 1f) * Mathf.Exp(-8f * t);
        transform.localScale = baseScale * (scale * punch * Mathf.Lerp(1f, 0.85f, t));
        ApplyGradient(label, colorTopLeft, colorBottomRight, 1f - t * t * t);
    }

    private void Release()
    {
        IsPlaying = false;
        gameObject.SetActive(false);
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
