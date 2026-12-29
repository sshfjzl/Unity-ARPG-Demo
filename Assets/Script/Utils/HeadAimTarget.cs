using UnityEngine;

/// <summary>
/// 控制头部瞄准
/// </summary>
public class HeadAimTarget : MonoBehaviour
{

    private Camera mainCamera;
    private Plane plane;

    private Vector3 targetPos = Vector3.zero;//目标位置
    [Tooltip("移动到指针的速度")]
    public float speed = 5f;

    void Start()
    {
        mainCamera = Camera.main;
        //创建一个垂直于视线方向的平面
        plane = new Plane(mainCamera.transform.forward, transform.position);
    }

    void Update()
    {
        if (BagWnd.IsOpen) return;
        Ray cameraRay = Camera.main.ScreenPointToRay(Input.mousePosition);
        float enter;
        if(plane.Raycast(cameraRay , out enter))
        {
            Vector3 hitPoint = cameraRay.GetPoint(enter);
            targetPos = hitPoint;
        }
        float x = Mathf.Lerp(transform.position.x, targetPos.x, speed * Time.deltaTime);
        float y = Mathf.Lerp(transform.position.y, targetPos.y, speed * Time.deltaTime);
        transform.position = new Vector3(x, y, transform.position.z);
    }
}
