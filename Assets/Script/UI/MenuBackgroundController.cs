using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 菜单背景控制器：挂在“背景物体”上（建议叫 MenuBackground，放在菜单 Canvas 下当第一个子物体）。
///
/// 作用：
///   1) 在 Inspector 里选背景图（Sprite），改完立刻生效，不用写代码；
///   2) 可选铺满整个菜单 Canvas，或指定尺寸 / 用图片原始尺寸；
///   3) 背景颜色也能在这里改（含透明度）。
///
/// 这是 Game 场景专用的场景物件，不会影响 GameStart 场景的菜单。
/// 想快速生成这个背景：Unity 菜单 Tools/ESC菜单/在 Game 场景创建菜单背景
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(Image))]
public class MenuBackgroundController : MonoBehaviour
{
    [Header("背景图（在这里选图就会自动应用）")]
    [Tooltip("留空 = 用 Image 上原本的图")]
    public Sprite sprite;

    [Tooltip("背景颜色（Alpha 就是透明度，1 = 完全不透明）")]
    public Color color = Color.white;

    [Header("尺寸")]
    [Tooltip("铺满父物体（菜单 Canvas）")]
    public bool fullScreen = true;
    [Tooltip("不铺满时使用的大小")]
    public Vector2 size = new Vector2(1920f, 1080f);
    [Tooltip("用图片的原始尺寸（不勾就用上面的 Size）")]
    public bool useNativeSize = false;

    private Image image;

    void Awake()
    {
        Apply();
    }

    /// <summary>把设置应用到 Image 和 RectTransform 上</summary>
    public void Apply()
    {
        if (image == null) image = GetComponent<Image>();
        if (image == null) return;

        if (sprite != null) image.sprite = sprite;
        image.color = color;

        RectTransform rt = transform as RectTransform;
        if (rt == null) return;

        if (fullScreen)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
        else if (useNativeSize)
        {
            if (sprite != null) rt.sizeDelta = sprite.rect.size;
        }
        else
        {
            rt.sizeDelta = size;
        }
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        // 编辑器里改完立刻看到效果
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (this != null) Apply();
        };
    }
#endif
}
