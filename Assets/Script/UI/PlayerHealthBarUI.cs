using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 玩家血条：固定在游戏画面底部中央，
/// 颜色按当前血量百分比从绿到黄到红渐变。
/// </summary>
public class PlayerHealthBarUI : MonoBehaviour
{
    [Header("血条")]
    [Tooltip("填充用 Image，需设置 Image Type = Filled；留空则自动取自身")]
    public Image fillImage;

    [Header("玩家")]
    [Tooltip("留空则自动从 GameManager.Instance.playerModol 获取")]
    public PlayerModol player;

    [Header("颜色区间")]
    [Tooltip("血量高于该比例时偏绿（绿到黄的渐变起点）")]
    public float highRatio = 0.6f;
    [Tooltip("血量低于该比例时偏红（黄到红的渐变终点）")]
    public float lowRatio = 0.3f;

    private void Awake()
    {
        if (fillImage == null)
        {
            fillImage = GetComponent<Image>();
        }

        // 没有源图时在运行时生成一张纯白图片：
        // Image.color 是染色，原图必须是白色才能正确显示绿黄红渐变
        if (fillImage != null && fillImage.sprite == null)
        {
            Texture2D whiteTex = new Texture2D(1, 1);
            whiteTex.SetPixel(0, 0, Color.white);
            whiteTex.Apply();
            fillImage.sprite = Sprite.Create(whiteTex, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f));
            fillImage.type = Image.Type.Filled;
            fillImage.fillMethod = Image.FillMethod.Horizontal;
            fillImage.fillOrigin = 0;
        }
    }

    private void Start()
    {
        if (player == null && GameManager.Instance != null)
        {
            player = GameManager.Instance.playerModol;
        }
    }

    private void LateUpdate()
    {
        // 跟随当前登场角色（角色切换后血条显示对应角色血量）
        if (GameManager.Instance != null && GameManager.Instance.playerModol != null)
        {
            player = GameManager.Instance.playerModol;
        }

        if (player == null || fillImage == null)
        {
            return;
        }

        // 血量从当前角色的 CharacterStats 读取（PlayerModol 提供只读属性 HealthRatio）
        float ratio = player.HealthRatio;

        fillImage.fillAmount = ratio;
        fillImage.color = GetColorByRatio(ratio);
    }

    /// <summary>
    /// 按血量比例取色：满血绿 → 中间黄 → 残血红
    /// </summary>
    private Color GetColorByRatio(float ratio)
    {
        if (ratio >= highRatio)
        {
            float t = highRatio >= 1f ? 0f : (ratio - highRatio) / (1f - highRatio);
            return Color.Lerp(Color.yellow, Color.green, t);
        }
        if (ratio > lowRatio)
        {
            float t = highRatio > lowRatio ? (ratio - lowRatio) / (highRatio - lowRatio) : 1f;
            return Color.Lerp(Color.red, Color.yellow, t);
        }
        return Color.red;
    }
}