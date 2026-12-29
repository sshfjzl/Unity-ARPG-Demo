using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;


/// <summary>
/// 控制发光
/// </summary>
public class TMPGlowControl : MonoBehaviour , IPointerEnterHandler , IPointerExitHandler
{
    #region 文字发光
    public TMP_Text textComponent;
    [Tooltip("最大发光值")]
    public float maxGlowPower = 1;
    [Tooltip("发光时间")]
    public float glowTime = 0.2f;
    [Tooltip("淡入发光时间")]
    public float fadeInTime = 0.05f;
    private Material glowMaterial;
    #endregion

    private void Start()
    {
        glowMaterial = textComponent.fontMaterial;
        DisableUnderlay();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        #region 让文字产生发光
        StopAllCoroutines();
        StartCoroutine(AnimateGlowEffect());
        #endregion
        EnableUnderlay();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        DisableUnderlay();
    }

    private IEnumerator AnimateGlowEffect()
    {
        //淡入发光效果
        float timer = 0;
        while (timer < fadeInTime)
        {
            float t = timer / fadeInTime;
            float currentPower = Mathf.Lerp(0f, maxGlowPower, t);
            glowMaterial.SetFloat("_GlowPower", currentPower);
            timer += Time.deltaTime;
            yield return null;
        }
        //强制设置为最大发光强度
        glowMaterial.SetFloat("_GlowPower", maxGlowPower);

        //淡出发光效果
        timer = 0;
        float fadeOutTime = glowTime - fadeInTime;//计算淡出时间
        while(timer < fadeOutTime)
        {
            float t = timer / fadeOutTime;
            float currentPower = Mathf.Lerp(maxGlowPower, 0, t);
            glowMaterial.SetFloat("_GlowPower", currentPower);
            timer += Time.deltaTime;
            yield return null;
        }

        glowMaterial.SetFloat("_GlowPower", 0f);
    }

    /// <summary>
    /// 开启文字阴影
    /// </summary>
    private void EnableUnderlay()
    {
        if(glowMaterial != null)
        {
            glowMaterial.EnableKeyword("UNDERLAY_ON");
        }
    }

    /// <summary>
    /// 关闭文字阴影
    /// </summary>
    private void DisableUnderlay()
    {
        if (glowMaterial != null)
        {
            glowMaterial.DisableKeyword("UNDERLAY_ON");
        }
    }
}
