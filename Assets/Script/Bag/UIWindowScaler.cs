using UnityEngine;

/// <summary>
/// 窗口等比缩放：
/// 根节点负责「位置 + 大小」，Content 里的所有内容按「窗口尺寸 ÷ 设计尺寸」等比缩放。
/// 挂在窗口根节点上，Content 放所有 UI（Slots、DetailPanel 等）。
/// 编辑器里拖动根节点宽高即可实时看到子内容等比变化（[ExecuteAlways]）。
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class UIWindowScaler : MonoBehaviour
{
    [Header("设计尺寸（你搭 UI 时用的分辨率）")]
    public Vector2 designSize = new Vector2(1080f, 1920f);

    [Header("内容容器（留空自动找名为 Content 的子物体）")]
    public RectTransform content;

    [Tooltip("勾选=等比缩放（可能留边）；不勾=按宽高分别拉伸（会变形）")]
    public bool keepAspect = true;

    private RectTransform _root;

    void OnEnable() { Apply(); }
    void OnValidate() { Apply(); }

    // 根节点尺寸变化时自动重算（编辑器里拖大小立刻生效）
    void OnRectTransformDimensionsChange() { Apply(); }

    public void Apply()
    {
        if (_root == null) _root = GetComponent<RectTransform>();
        if (_root == null) return;

        if (content == null)
        {
            Transform t = transform.Find("Content");
            if (t != null) content = t as RectTransform;
        }
        if (content == null) return;

        Vector2 size = _root.rect.size;          // 以窗口实际大小为准
        if (size.x <= 0.01f || size.y <= 0.01f) return;

        float sx = size.x / Mathf.Max(1f, designSize.x);
        float sy = size.y / Mathf.Max(1f, designSize.y);

        // 等比：取较小比例，保证内容完整显示（可能留边）
        // 非等比：按宽高分别缩放（内容会被拉伸）
        content.localScale = keepAspect
            ? new Vector3(Mathf.Min(sx, sy), Mathf.Min(sx, sy), 1f)
            : new Vector3(sx, sy, 1f);

        // Content 保持设计尺寸，并居中于窗口
        content.anchorMin = new Vector2(0.5f, 0.5f);
        content.anchorMax = new Vector2(0.5f, 0.5f);
        content.pivot = new Vector2(0.5f, 0.5f);
        content.sizeDelta = designSize;
        content.anchoredPosition = Vector2.zero;
    }
}
