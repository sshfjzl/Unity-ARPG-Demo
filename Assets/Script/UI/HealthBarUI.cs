using UnityEngine;
using UnityEngine.UI;

public class HealthBarUI : MonoBehaviour
{
    [Tooltip("血条")]
    public Image healthSlider;
    private Transform cameraTransform;
    void Start()
    {
        cameraTransform = Camera.main.transform;
        healthSlider.fillAmount = 1; // 初始满血
    }
    void Update()
    {
        Vector3 dir = (cameraTransform.position - this.transform.position).normalized;

        this.transform.rotation  = Quaternion.LookRotation(-dir);
    }

    /// <summary>
    /// 更新血量
    /// </summary>
    /// <param name="healthRatio">血量比例</param>
    public void UpdateHealthBar(float healthRatio)
    {
        healthSlider.fillAmount = healthRatio;
    }
}
