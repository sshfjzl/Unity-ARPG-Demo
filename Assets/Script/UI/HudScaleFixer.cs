using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 把所有「屏幕空间」的 Canvas 统一切成「按屏幕缩放」。
///
/// 为什么需要它：
///   你场景里几个 HUD 画布（PlayerCanvas、地图 HUD、角色自己的 Canvas…）用的是
///   **Constant Pixel Size（固定像素）** —— UI 的位置和大小全是写死的像素值。
///   而这套 UI 是按 **3840×2160** 摆的，于是在别的分辨率上就会：
///     · 所有 UI 相对屏幕变大（血条、缩放条、简介文字…）
///     · 用绝对像素定位的元素直接跑出屏幕
///       例：血条 Pos Y = -958 → 3840×2160 时在屏幕底部往上 122 像素 ✅；
///           1920×1080 时 540-958 = -418 → 跑到屏幕外面 ❌（表现就是"打包后血条不见了"）
///
/// 切成 ScaleWithScreenSize + 参考分辨率后，画布单位固定成参考分辨率，
/// 实际显示时整体等比缩放 —— 谁的屏幕都能保持一样的比例和位置。
///
/// ⚠ 已经设成 ScaleWithScreenSize 的画布一律不动（比如角色面板、背包、菜单，
///    它们是按别的参考分辨率摆的，动了反而会变形）。
/// </summary>
public static class HudScaleFixer
{
    /// <summary>这套 HUD 是按这个分辨率摆的（从场景里的数值反推出来）</summary>
    public static Vector2 ReferenceResolution = new Vector2(3840f, 2160f);

    /// <summary>把所有「固定像素」的屏幕画布切成「按屏幕缩放」</summary>
    public static void ApplyAll(bool log)
    {
        Canvas[] all = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        int fixedCount = 0;
        string names = "";

        for (int i = 0; i < all.Length; i++)
        {
            Canvas c = all[i];
            if (c == null) continue;
            if (c.renderMode == RenderMode.WorldSpace) continue;    // 世界空间画布不受影响，跳过

            CanvasScaler s = c.GetComponent<CanvasScaler>();
            if (s == null) continue;

            // 已经是「按屏幕缩放」的一律不动
            if (s.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize) continue;

            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            s.referenceResolution = ReferenceResolution;
            s.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            s.matchWidthOrHeight = 0.5f;

            fixedCount++;
            if (names.Length < 220) names += c.gameObject.name + "、";
        }

        if (log && fixedCount > 0)
            Debug.Log("[UI 自适应] 已把 " + fixedCount + " 个「固定像素」画布切成「按屏幕缩放」，参考分辨率 "
                      + ReferenceResolution.x + "×" + ReferenceResolution.y + "：" + names);
    }
}
