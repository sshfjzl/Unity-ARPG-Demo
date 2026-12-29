using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 角色面板中间的「角色展示」：把当前角色的模型复制一份放到展示台上，循环播放 Idle。
///
/// ★ 为什么不能直接把模型塞进 UI（Canvas）里：
///   Overlay 的 Canvas 下面挂 3D 模型，模型的位置和缩放会被 UI 坐标系带着走，
///   在游戏画面里基本看不到 / 位置乱飞（这就是之前「中间没东西」的原因）。
///
///   正确做法是绕一圈：
///     ① 展示台（世界空间的一个空物体，放在离游戏区域很远的地方，比如 (0, -2000, 0)）
///     ② 把模型复制到展示台上（放在专用的 Preview 层）
///     ③ 一台「展示相机」只拍 Preview 层，画面输出到 RenderTexture
///     ④ 面板中间的 RawImage 把这张 RenderTexture 画出来
///   这样模型、灯光、相机全都和游戏本身互不干扰。
///
///   上面这些东西都由菜单 Tools/角色面板/创建角色展示（相机 + RenderTexture）一次生成好，运行时不再创建任何对象；
///   本脚本只在打开面板时复制一份角色模型、摆好相机、播动画，关面板时销毁。
/// </summary>
public class CharacterPreview : MonoBehaviour
{
    [Header("展示台：世界里一个空物体（建议 (0, -2000, 0)，别和游戏场景重叠）")]
    public Transform stage;

    [Header("展示相机：只拍下面这个层，输出到 RenderTexture")]
    public Camera previewCamera;

    [Header("面板中间显示画面的 RawImage")]
    public RawImage rawImage;

    [Header("展示模型放在哪一层（相机和灯只认这一层，不影响游戏画面）")]
    public string previewLayerName = "Preview";

    [Header("展示模型整体缩放（嫌小就往大调）")]
    public float modelScale = 1f;

    [Tooltip("勾上 = 把展示模型里「默认失活」的子物体也打开。\n" +
             "很多角色模型会把头发 / 饰品做成「默认失活、靠动画曲线或脚本才打开」，\n" +
             "而展示用的假人只播 Idle，这些部件就一直是关着的（表现就是「属性面板里缺头发」）。\n" +
             "打开后会每帧把带渲染器的隐藏部件补回来。")]
    public bool activateHiddenParts = true;

    [Header("循环播放的动画状态名（找不到就留在 Animator 的默认状态）")]
    public string idleStateName = "Idle";

    [Header("相机自动取景：按模型实际大小自动算距离，不同体型的角色都能完整装进画面")]
    public bool autoFrame = true;
    [Tooltip("取景留白：1 = 刚好塞满，1.02 = 四周留一丁点边")]
    public float framePadding = 1.02f;
    [Tooltip("整体放大：1 = 按算出来的距离（整个人正好铺满画面），1.2 = 再大 20%（太大会裁掉头/脚）")]
    public float frameZoom = 1f;
    [Tooltip("相机视野角度（越小越像长焦，模型越不容易变形）")]
    public float cameraFov = 30f;

    [Header("调试：打印一次算出来的模型大小和相机距离（不知道为啥太小就打开看 Console）")]
    public bool logFrameInfo = false;

    [Tooltip("调试：把展示模型里每个网格的「名字 / 是否显示 / 材质 / 顶点数 / 包围盒」打印到日志\n" +
             "（属性面板缺部件时用它定位，查完可以关掉）")]
    public bool dumpRenderers = true;

    [Header("按住鼠标左键左右拖 = 模型左右旋转")]
    public bool enableDragRotate = true;
    [Tooltip("鼠标每移动 1 像素，模型转多少度")]
    public float dragRotateSpeed = 0.4f;
    [Tooltip("勾上 = 拖动方向反过来")]
    public bool invertDragRotate = false;

    private GameObject current;

    private float yaw;              // 模型当前的朝向（度）
    private bool yawValid;          // false = 下次显示时重新正对相机
    private bool dragging;          // 正在拖拽旋转
    private int shownFrame = -1;    // 模型是第几帧显示出来的（防止开面板那一下的点击顺手转模型）
    private CharacterPanelUI panelUI;
    private Renderer[] cachedRenderers;   // 展示模型里的所有渲染器（自动补部件时用）
    private bool dumpPending;             // 等几帧后再打印网格清单（那时 isVisible 才有意义）
    private int dumpFrame = -1;

    /// <summary>现在有没有正在展示的模型</summary>
    public bool HasModel { get { return current != null; } }

    /// <summary>
    /// 显示某个角色模型的复制品。
    /// 参数可以传场景里的角色对象（Game 场景），也可以传模型预制体（GameStart 这种没有角色实例的场景）。
    /// </summary>
    public void Show(GameObject sourceCharacter)
    {
        Show(sourceCharacter, false);
    }

    /// <summary>
    /// 显示某个角色模型的复制品。
    /// </summary>
    /// <param name="sourceCharacter">场景里的角色对象，或工程里的模型预制体 / 模型文件</param>
    /// <param name="useHierarchyRoot">
    /// true = 拖进来的如果只是「模型里面的某一段」，自动改用整个模型根物体来展示。
    /// 不然挂在根下面的兄弟部件（头发、饰品之类）会缺 —— 预制体列表用它，场景角色不用。
    /// </param>
    public void Show(GameObject sourceCharacter, bool useHierarchyRoot)
    {
        ClearModel();      // ⚠ 用 ClearModel 而不是 Clear：换装备/换角色时保留玩家已经转好的角度
        if (sourceCharacter == null) return;

        GameObject source = useHierarchyRoot ? ResolveModelRoot(sourceCharacter) : sourceCharacter;
        if (source != sourceCharacter)
        {
            Debug.Log("[角色展示] 「" + sourceCharacter.name + "」只是模型的一部分，"
                      + "已改用整个「" + source.name + "」来展示（不然头发之类的部件会漏掉）。");
        }

        shownFrame = Time.frameCount;
        dragging = false;  // 新模型出来时不要接着上一次的拖拽状态

        Transform point = (stage != null) ? stage : transform;

        current = Instantiate(source, point.position, point.rotation, point);
        current.name = source.name + "_Preview";
        current.transform.localPosition = Vector3.zero;
        current.transform.localRotation = Quaternion.identity;
        current.transform.localScale = source.transform.localScale * modelScale;

        // ⚠ 源物体可能是「失活的」（比如 Game 场景里当前没登场的那个角色）——
        //    直接 Instantiate 出来的克隆会跟着失活，既不显示也不会播动画。
        //    展示用的假人一律激活。
        if (!current.activeSelf) current.SetActive(true);

        cachedRenderers = current.GetComponentsInChildren<Renderer>(true);

        // 逐帧/逐次把「就算没被关掉也不会渲染」的几种情况一次性修掉：
        //   · 蒙皮网格关掉「超出屏幕也更新」→ Unity 用网格自己的包围盒裁剪，
        //     头发这种小网格包围盒常常不对，打包后就会整块被裁掉（编辑器里反而看不出来）
        //   · 渲染器被 disabled、或被 forceRenderingOff 关掉
        // 骨骼重新绑定：有的模型骨骼不在模型层级里，复制出来的网格会跟着"原来的角色"跑，
        // 结果就是展示台上看不到它（属性面板缺部件的典型原因之一）
        RebindBones();

        FixRenderers();

        // 网格清单等几帧再打（Renderer.isVisible 要渲染过一帧才有意义）
        dumpPending = true;
        dumpFrame = Time.frameCount + 3;

        // 这是“展示用的假人”：把它身上的游戏脚本直接删掉（只留 Animator）。
        // ⚠ 只 disabled 不够 —— FindObjectsByType 仍然能找 CharacterStats，
        //    存档就会把这份克隆也当成一个角色存进去（表现为“多了一个 xxx_Preview 角色”）。
        //
        // ⚠⚠ 顺序很重要：必须**先删脚本、再处理刚体**。
        //      SimplePlayerMovement 上有 [RequireComponent(typeof(Rigidbody))]，
        //      先 Destroy(rb) 的话 Unity 会报：
        //      "Can't remove Rigidbody because SimplePlayerMovement (Script) depends on it"
        foreach (MonoBehaviour mb in current.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (mb == null || mb is Animator) continue;

            // ★ 只删「会让这个克隆体被当成真角色」的游戏脚本，
            //   模型自带的脚本（头发物理、材质/形态设置等）全部留着 ——
            //   以前是全删，结果打包后有些效果（比如头发）会没掉。
            if (!IsGameplayScript(mb)) continue;

            Destroy(mb);
        }

        // 刚体干脆不删（依赖关系删不干净），改成「关掉物理」：
        // 不受重力、不参与碰撞，展示模型就稳稳停在展示台
        foreach (Rigidbody rb in current.GetComponentsInChildren<Rigidbody>(true))
        {
            if (rb == null) continue;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.useGravity = false;
            rb.isKinematic = true;
        }

        // 碰撞体删掉：别挡住真正的角色、也别触发任何检测
        foreach (Collider c in current.GetComponentsInChildren<Collider>(true)) Destroy(c);

        // 整体挪到「展示层」：只有展示相机和展示灯认这一层，游戏里的相机看不到它
        int layer = LayerMask.NameToLayer(previewLayerName);
        if (layer >= 0) SetLayerRecursively(current, layer);

        // 让它播 Idle
        Animator animator = current.GetComponentInChildren<Animator>(true);
        if (animator != null)
        {
            animator.enabled = true;
            animator.updateMode = AnimatorUpdateMode.UnscaledTime;   // 面板打开时游戏是暂停的

            // 展示台在地图外面（离主相机很远），如果动画剪裁开着，Unity 会跳过动画更新 ——
            // 表现就是「模型站着不动」，以及「靠动画曲线激活的部件（头发、饰品等）不显示」。
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            // 展示模型自己没有控制器时（典型情况：Preview Prefabs 里拖的是 .fbx 模型文件，
            // 而不是带 Animator 的完整角色预制体）→ 借用场景里同名角色的控制器，至少能播 Idle
            if (animator.runtimeAnimatorController == null)
            {
                RuntimeAnimatorController borrowed = FindFallbackController(source.name);
                if (borrowed != null)
                {
                    animator.runtimeAnimatorController = borrowed;
                    Debug.LogWarning("[角色展示] 展示模型「" + source.name + "」本身没有 Animator Controller，"
                                     + "已临时借用场景里同名角色的控制器（" + borrowed.name + "）。\n"
                                     + "         想让展示模型完全正常，把 Preview Prefabs 换成「完整的角色预制体」"
                                     + "（带 Animator 的那个），别拖 .fbx 模型文件。");
                }
                else
                {
                    Debug.LogWarning("[角色展示] 展示模型「" + source.name + "」没有 Animator Controller，"
                                     + "所以不会播动画。\n"
                                     + "         把 Preview Prefabs 换成「完整的角色预制体」（带 Animator 的那个）即可。");
                }
            }

            int hash = Animator.StringToHash(idleStateName);
            if (animator.runtimeAnimatorController != null && animator.HasState(0, hash))
                animator.CrossFadeInFixedTime(hash, 0.1f);
            else if (animator.runtimeAnimatorController != null)
                Debug.LogWarning("[角色展示] 控制器「" + animator.runtimeAnimatorController.name
                                 + "」里没有叫「" + idleStateName + "」的状态，模型会停在默认姿势。"
                                 + "可以在 CharacterPreview 的 Idle State Name 里改成实际的状态名。");

            // 立刻推一帧：SkinnedMeshRenderer 的包围盒要摆好姿势才算得准，
            // 不然紧接着算相机距离时可能拿到 (0,0,0)，画面就会糊在模型脸上
            animator.Update(0f);
        }
        else
        {
            Debug.LogWarning("[角色展示] 展示模型「" + source.name + "」里没有 Animator，不会播动画。");
        }

        LogPreviewInfo(source);

        // 把默认隐藏的部件补回来（头发这种），要在算取景之前做，不然包围盒会少算
        EnsurePartsVisible(true);

        // 朝向：第一次显示时正对展示相机（大多数角色模型默认朝 +Z，不改的话会只看到后脑勺），
        //       之后沿用玩家拖出来的角度
        if (previewCamera != null)
        {
            if (!yawValid)
            {
                yaw = Quaternion.LookRotation(-previewCamera.transform.forward, Vector3.up).eulerAngles.y;
                yawValid = true;
            }
            current.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        if (previewCamera != null)
        {
            previewCamera.fieldOfView = Mathf.Clamp(cameraFov, 5f, 90f);

            // 面板刚被激活时 UI 还没排版，这里先强制算一次，
            // 免得按错误的宽高比取景（表现就是模型被拉扁）
            Canvas.ForceUpdateCanvases();

            if (autoFrame) FrameCamera();
            previewCamera.enabled = true;     // 面板关着的时候相机是关掉的，这里打开
        }

        if (rawImage != null)
        {
            if (previewCamera != null && previewCamera.targetTexture != null)
                rawImage.texture = previewCamera.targetTexture;

            rawImage.gameObject.SetActive(true);
        }
    }

    /// <summary>按模型的实际大小摆相机，保证整个人都在画面里、并且正好落在 4 个装备按钮中间</summary>
    private void FrameCamera()
    {
        if (previewCamera == null || current == null) return;

        // ⚠ 算包围盒时只认「身体网格」：
        //    角色预制体上常挂着特效（ParticleSystemRenderer / TrailRenderer）或看不见的辅助网格，
        //    它们一算进来包围盒会大得离谱，相机就被推得老远 —— 表现就是「模型特别小」。
        System.Collections.Generic.List<Renderer> body = new System.Collections.Generic.List<Renderer>();
        foreach (Renderer r in current.GetComponentsInChildren<Renderer>(true))
        {
            if (r is SkinnedMeshRenderer || r is MeshRenderer) body.Add(r);
        }
        if (body.Count == 0)
        {
            // 没有常规网格（比如就是个纯骨骼拼的），退回用所有渲染器
            body.AddRange(current.GetComponentsInChildren<Renderer>(true));
        }
        if (body.Count == 0) return;

        Bounds bounds = body[0].bounds;
        for (int i = 1; i < body.Count; i++) bounds.Encapsulate(body[i].bounds);

        // 把模型中心挪到展示台上：这样它正好在画面正中间
        Vector3 center = (stage != null) ? stage.position : current.transform.position;
        current.transform.position += center - bounds.center;
        bounds.center = center;

        Vector3 dir = previewCamera.transform.forward;
        if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;

        float aspect = GetScreenAspect();

        // 让相机按「画面框的宽高比」来渲染。
        // RenderTexture 是固定尺寸的，如果它的比例和画面框不一样，
        // 不覆盖 aspect 的话模型会被横向/纵向拉扁。
        previewCamera.aspect = aspect;

        float tan = Mathf.Tan(Mathf.Clamp(cameraFov, 5f, 90f) * 0.5f * Mathf.Deg2Rad);

        // 兜底：万一拿到的包围盒是空的（(0,0,0)），用一个人形角色的常见尺寸来取景，
        // 免得相机贴到模型脸上
        float halfHeight = Mathf.Max(0.5f, bounds.extents.y);
        float halfWidth = Mathf.Max(0.35f, Mathf.Max(bounds.extents.x, bounds.extents.z));

        float distV = halfHeight / tan;
        float distH = halfWidth / (tan * Mathf.Max(0.01f, aspect));
        float dist = Mathf.Max(distV, distH) * Mathf.Max(0.1f, framePadding);

        // 整体放大（距离越近模型越大）
        dist /= Mathf.Max(0.1f, frameZoom);

        previewCamera.transform.position = center - dir * dist;
        previewCamera.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

        if (logFrameInfo)
        {
            Debug.Log("[角色展示] 包围盒=" + bounds.size.ToString("F2")
                      + "  宽高比=" + aspect.ToString("F2")
                      + "  相机距离=" + dist.ToString("F2")
                      + "（嫌小就把 Frame Zoom 调大，或者把 PreviewImage 的锚点/尺寸改大）");
        }
    }

    /// <summary>
    /// 展示画面的宽高比：优先按 UI 上那块 RawImage 的实际大小算，
    /// 拿不到（面板还没排版）就退回屏幕比例，再不行用渲染贴图的比例。
    /// </summary>
    private float GetScreenAspect()
    {
        if (rawImage != null)
        {
            Rect r = rawImage.rectTransform.rect;
            if (r.height > 1f && r.width > 1f) return Mathf.Clamp(r.width / r.height, 0.1f, 10f);
        }

        if (previewCamera != null && previewCamera.targetTexture != null && previewCamera.targetTexture.height > 0)
            return (float)previewCamera.targetTexture.width / previewCamera.targetTexture.height;

        if (Screen.height > 0) return (float)Screen.width / Screen.height;
        return 1f;
    }

    /// <summary>清掉展示模型（关面板时调用；顺便把视角恢复成默认朝向）</summary>
    public void Clear()
    {
        ClearModel();
        yawValid = false;
        dragging = false;
    }

    /// <summary>只清掉模型本身，不动玩家已经转好的角度</summary>
    private void ClearModel()
    {
        if (current != null) Destroy(current);
        current = null;
        cachedRenderers = null;

        // 没人看的时候把展示相机也关掉，别白费性能
        if (previewCamera != null) previewCamera.enabled = false;

        if (rawImage != null) rawImage.gameObject.SetActive(false);
    }

    //=========================================================
    // 按住左键左右拖 → 模型左右旋转
    //=========================================================

    void Update()
    {
        // 有些模型把头发/饰品做成默认失活、靠动画曲线开关 —— 每帧补一次，保证它们一直显示
        if (current != null) EnsurePartsVisible(false);

        // 等渲染过几帧后再打网格清单，这时 isVisible 才说明问题
        if (dumpPending && current != null && Time.frameCount >= dumpFrame)
        {
            dumpPending = false;
            DumpRenderers();
        }

        if (!enableDragRotate) return;
        if (current == null) return;

        // 刚显示出来的那一帧不处理：面板往往是点菜单按钮打开的，
        // 那一下的鼠标按下不该被当成「开始拖模型」
        if (Time.frameCount <= shownFrame) return;

        Mouse mouse = Mouse.current;
        if (mouse == null) return;

        if (mouse.leftButton.wasPressedThisFrame)
        {
            // 压在按钮 / 属性面板 / 子页面上 → 那是正常点击，不转模型
            dragging = !IsPointerOnFunctionalUI();
        }
        else if (mouse.leftButton.wasReleasedThisFrame)
        {
            dragging = false;
        }

        if (!dragging || !mouse.leftButton.isPressed) return;

        float dx = mouse.delta.ReadValue().x;
        if (Mathf.Abs(dx) < 0.001f) return;

        if (invertDragRotate) dx = -dx;
        RotateModel(dx * dragRotateSpeed);
    }

    /// <summary>绕模型的中心竖轴旋转（中心就是展示台的位置，所以转起来是原地打转）</summary>
    private void RotateModel(float degrees)
    {
        if (current == null) return;

        Vector3 pivot = (stage != null) ? stage.position : current.transform.position;
        current.transform.RotateAround(pivot, Vector3.up, degrees);

        yaw = current.transform.eulerAngles.y;
        yawValid = true;
    }

    /// <summary>指针是不是落在面板的功能区域上（交给 CharacterPanelUI 判断）</summary>
    private bool IsPointerOnFunctionalUI()
    {
        if (panelUI == null) panelUI = GetComponent<CharacterPanelUI>();

        // 拿不到面板控制器（没挂 CharacterPanelUI）时就退回「按名字认面板底色」的简单判断
        if (panelUI == null) return false;
        return panelUI.IsPointerOnFunctionalUI();
    }

    /// <summary>
    /// 把「拖进来的子物体」自动提升成整个模型的根物体。
    ///
    /// 场景里那一堆部件（身体、头发、饰品）经常是**兄弟关系**：
    /// 只拖了其中一段进来，复制出来的展示模型就会缺其它兄弟部件 —— 最典型的就是"缺头发"。
    /// 这里往上找到模型的根，把它整个复制过去。
    /// 只在预制体列表那条路径用（场景角色本身就是要用的层级，不能瞎提）。
    /// </summary>
    private static GameObject ResolveModelRoot(GameObject src)
    {
        if (src == null) return null;

        Transform best = src.transform;
        Transform t = best;
        int guard = 0;

        // 最多往上 3 层；碰到游戏角色的父物体（Player）或角色本体就停，别把整个场景复制过来
        while (t.parent != null && guard++ < 3)
        {
            Transform p = t.parent;
            string pn = p.name.ToLower();

            if (pn == "player" || pn == "players" || pn.Contains("canvas")) break;
            if (p.GetComponent<PlayerModol>() != null) break;          // 爬到真角色了，就用它
            if (p.GetComponentInChildren<CharacterStats>(true) != null) break;

            best = p;
            t = p;
        }
        return best.gameObject;
    }

    /// <summary>
    /// 这个脚本是不是「会让克隆体被当成真角色」的游戏脚本 —— 只有这些要删掉。
    /// 其它脚本（模型自带的头发物理、材质 / 形态设置等）留着，不然打包后容易少效果。
    /// </summary>
    private static bool IsGameplayScript(MonoBehaviour mb)
    {
        switch (mb.GetType().Name)
        {
            case "PlayerModol":
            case "PlayerControl":
            case "SimplePlayerMovement":
            case "CharacterStats":
            case "CharacterEquipment":
            case "CharacterVfx":
            case "PlayerSwitchManager":
            case "PlayerDeathTeleport":
            case "EnemyBase":
            case "HeadAimTarget":
            case "CharacterPanelUI":
            case "CharacterPreview":
            case "NavMeshAgent":
                return true;
        }
        return false;
    }

    /// <summary>
    /// 把展示模型里「默认失活」的部件补回来。
    ///
    /// 很多角色模型（尤其带头发物理的）会把头发 / 饰品做成**默认关掉**、靠动画曲线或脚本才打开。
    /// 展示用的假人没有那些脚本、也只播 Idle，这些部件就会一直不显示；
    /// 而且"复制的那一刻真角色身上是开还是关"还会随流程变化 ——
    /// 这就是"编辑器里正常、打包后属性面板缺头发"的典型原因。
    ///
    /// 所以这里每次复制完、之后每帧都检查一次：带蒙皮网格（SkinnedMeshRenderer）的部件只要被关着，
    /// 就把它连父级链一起打开。（只补蒙皮网格，避免把武器之类的普通网格也一起亮出来。）
    /// </summary>
    private void EnsurePartsVisible(bool log)
    {
        if (!activateHiddenParts || current == null) return;
        if (cachedRenderers == null || cachedRenderers.Length == 0) return;

        int fixedCount = 0;
        string names = "";

        for (int i = 0; i < cachedRenderers.Length; i++)
        {
            Renderer r = cachedRenderers[i];
            if (r == null) continue;
            if (!(r is SkinnedMeshRenderer)) continue;      // 只补蒙皮部件（头发、衣服这类）
            if (r.gameObject.activeInHierarchy && r.enabled && !r.forceRenderingOff) continue;

            Transform t = r.transform;
            while (t != null && t != current.transform)
            {
                if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
                t = t.parent;
            }
            r.enabled = true;
            r.forceRenderingOff = false;

            fixedCount++;
            if (names.Length < 200) names += r.name + "、";
        }

        if (log && fixedCount > 0)
            Debug.Log("[角色展示] 自动补回 " + fixedCount + " 个默认隐藏的部件：" + names);
    }

    /// <summary>
    /// 骨骼重新绑定。
    ///
    /// 有些模型的蒙皮骨骼并不挂在模型自己的层级里（比如挂到别的物体下，或者干脆挂在场景里的原角色身上）。
    /// 这样复制出来的展示模型里，网格的 bones 仍然指向**外面**的骨骼 ——
    /// 网格就会跟着"原角色"的位置画，展示台上什么都看不到（属性面板缺部件的经典原因）。
    ///
    /// 这里按名字在克隆体内部找同名骨骼重新绑定；找不到的保持原样。
    /// </summary>
    private void RebindBones()
    {
        if (current == null) return;

        Transform[] all = current.GetComponentsInChildren<Transform>(true);

        System.Collections.Generic.Dictionary<string, Transform> map =
            new System.Collections.Generic.Dictionary<string, Transform>();

        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == null) continue;
            if (!map.ContainsKey(all[i].name)) map.Add(all[i].name, all[i]);
        }

        int meshFixed = 0, boneFixed = 0;
        string detail = "";

        SkinnedMeshRenderer[] smrs = current.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int i = 0; i < smrs.Length; i++)
        {
            SkinnedMeshRenderer smr = smrs[i];
            if (smr == null || smr.bones == null || smr.bones.Length == 0) continue;

            bool anyOutside = false;
            for (int b = 0; b < smr.bones.Length; b++)
            {
                Transform bone = smr.bones[b];
                if (bone != null && !bone.IsChildOf(current.transform)) { anyOutside = true; break; }
            }
            if (!anyOutside) continue;

            Transform[] newBones = new Transform[smr.bones.Length];
            int fixedThis = 0;

            for (int b = 0; b < smr.bones.Length; b++)
            {
                Transform bone = smr.bones[b];
                Transform found;

                if (bone != null && map.TryGetValue(bone.name, out found))
                {
                    newBones[b] = found;
                    fixedThis++;
                }
                else newBones[b] = bone;      // 找不到同名骨骼就保持原样
            }

            if (fixedThis == 0) continue;

            smr.bones = newBones;

            if (smr.rootBone != null)
            {
                Transform foundRoot;
                if (map.TryGetValue(smr.rootBone.name, out foundRoot)) smr.rootBone = foundRoot;
            }

            meshFixed++;
            boneFixed += fixedThis;
            if (detail.Length < 160) detail += smr.name + "、";
        }

        if (meshFixed > 0)
            Debug.Log("[角色展示] 重新绑定了 " + meshFixed + " 个网格的骨骼（共 " + boneFixed
                      + " 根骨骼原来指向展示模型外面）：" + detail
                      + "\n         这些网格之前会被画到「原角色」的位置，所以在展示台上看不到。");
    }

    /// <summary>
    /// 把「就算没被关掉也可能不渲染」的情况一次性处理掉，并可选打印网格清单。
    /// 这些在编辑器里往往看不出来，打包后才会暴露。
    /// </summary>
    private void FixRenderers()
    {
        if (current == null || cachedRenderers == null) return;

        int alphaFixed = 0;
        string alphaNames = "";

        for (int i = 0; i < cachedRenderers.Length; i++)
        {
            Renderer r = cachedRenderers[i];
            if (r == null) continue;

            if (!r.enabled) r.enabled = true;
            if (r.forceRenderingOff) r.forceRenderingOff = false;

            // 蒙皮网格：强制「超出屏幕也更新」——
            // 否则 Unity 会用网格自己的包围盒裁剪，头发这类小网格包围盒不准时会被整块裁掉
            SkinnedMeshRenderer smr = r as SkinnedMeshRenderer;
            if (smr != null) smr.updateWhenOffscreen = true;

            // 材质 alpha 兜底：有些素材转管线后，打包出来的材质 alpha 会是 0，
            // 表现就是「网格照样遮挡后面的东西，但自己不显色、露出背景」。
            // 这里给这种网格单独克隆一份材质、把 alpha 顶成 1（只影响展示模型，不动材质资产）
            if (ForceOpaque(r))
            {
                alphaFixed++;
                if (alphaNames.Length < 160) alphaNames += r.name + "、";
            }
        }

        if (alphaFixed > 0)
            Debug.Log("[角色展示] 有 " + alphaFixed + " 个网格的材质 alpha 是 0（只会遮挡不显色），"
                      + "已给它们克隆材质并把 alpha 顶回 1：" + alphaNames);

        DumpRenderers();
    }

    /// <summary>
    /// 把某个渲染器的材质 alpha 顶成 1（透明改成不透明）。
    /// 返回 true = 确实改过（说明原来的 alpha 不正常）。
    /// 只克隆材质给展示模型用，不改材质资产、不影响游戏里的角色。
    /// </summary>
    private static bool ForceOpaque(Renderer r)
    {
        Material m = r.sharedMaterial;
        if (m == null) return false;

        bool hasBase = m.HasProperty("_BaseColor");
        bool hasColor = m.HasProperty("_Color");
        if (!hasBase && !hasColor) return false;

        Color baseC = hasBase ? m.GetColor("_BaseColor") : Color.white;
        Color oldC = hasColor ? m.GetColor("_Color") : Color.white;

        // alpha 正常就别动
        if (baseC.a >= 0.99f && oldC.a >= 0.99f) return false;

        Material copy = new Material(m);
        if (hasBase) copy.SetColor("_BaseColor", new Color(baseC.r, baseC.g, baseC.b, 1f));
        if (hasColor) copy.SetColor("_Color", new Color(oldC.r, oldC.g, oldC.b, 1f));
        copy.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;

        r.material = copy;
        return true;
    }

    /// <summary>把展示模型里的网格清单打进日志（属性面板缺部件时用它定位）</summary>
    private void DumpRenderers()
    {
        if (!dumpRenderers || current == null || cachedRenderers == null) return;

        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        sb.Append("[角色展示] ").Append(current.name).Append(" 里的网格（共 ")
          .Append(cachedRenderers.Length).Append(" 个）：");

        for (int i = 0; i < cachedRenderers.Length; i++)
        {
            Renderer r = cachedRenderers[i];
            if (r == null) continue;

            bool visible = r.gameObject.activeInHierarchy && r.enabled && !r.forceRenderingOff;
            Material m = r.sharedMaterial;

            sb.Append("\n    ").Append(visible ? "✔ " : "✘ ")
              .Append(r.name)
              .Append("  材质=").Append(m != null ? m.name : "无");

            if (m != null)
            {
                sb.Append("  着色器=").Append(m.shader != null ? m.shader.name : "无");

                if (m.HasProperty("_BaseColor"))
                {
                    Color c = m.GetColor("_BaseColor");
                    sb.Append("  _BaseColor=").Append(c.r.ToString("F2")).Append(",")
                      .Append(c.g.ToString("F2")).Append(",")
                      .Append(c.b.ToString("F2")).Append(",")
                      .Append(c.a.ToString("F2"));
                }

                Texture tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
                sb.Append("  贴图=").Append(tex != null
                    ? (tex.name + "(" + tex.width + "x" + tex.height + ")")
                    : "★没有贴图★");
            }

            SkinnedMeshRenderer smr = r as SkinnedMeshRenderer;
            if (smr != null)
            {
                sb.Append("  顶点=").Append(smr.sharedMesh != null ? smr.sharedMesh.vertexCount : 0)
                  .Append("  包围盒=").Append(smr.localBounds.size.ToString("F2"))
                  .Append("  世界中心=").Append(r.bounds.center.ToString("F0"));

                // 骨骼是不是都在展示模型自己身上（不在的话网格会被画到别的地方）
                int outside = 0;
                if (smr.bones != null)
                {
                    for (int b = 0; b < smr.bones.Length; b++)
                        if (smr.bones[b] != null && !smr.bones[b].IsChildOf(current.transform)) outside++;
                }
                sb.Append("  骨骼外挂=").Append(outside).Append("/")
                  .Append(smr.bones != null ? smr.bones.Length : 0);
            }

            // 上一帧这个网格到底有没有被任何相机渲染到（false = 被裁剪/没渲染）
            sb.Append(r.isVisible ? "  已渲染" : "  ★没被渲染★");
        }

        Debug.Log(sb.ToString());
    }

    /// <summary>
    /// 展示模型没有 AnimatorController 时，去场景里找「同名角色」的控制器借用。
    /// （典型情况：Preview Prefabs 里拖的是 .fbx 模型文件，它本身没有控制器）
    /// 名字对不上就返回 null —— 宁可不动，也不要用别的角色的动画，免得姿势全歪。
    /// </summary>
    private RuntimeAnimatorController FindFallbackController(string sourceName)
    {
        if (string.IsNullOrEmpty(sourceName)) return null;

        Animator[] all = FindObjectsByType<Animator>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            Animator a = all[i];
            if (a == null || a.runtimeAnimatorController == null) continue;
            if (a.gameObject.name.EndsWith("_Preview")) continue;

            string n = a.gameObject.name;
            if (n == sourceName || n.Contains(sourceName) || sourceName.Contains(n))
                return a.runtimeAnimatorController;
        }
        return null;
    }

    /// <summary>
    /// 诊断用（勾上 Log Frame Info 才输出）：
    /// 打印「这次用的是哪个模型、复制出多少个网格、有没有失活没显示的网格」。
    /// 展示模型缺头发 / 缺部件时，看这一段就能分清是「模型选错了」还是「部件本身是失活的」。
    /// </summary>
    private void LogPreviewInfo(GameObject source)
    {
        if (!logFrameInfo || source == null || current == null) return;

        string path = source.name;
        Transform p = source.transform.parent;
        while (p != null) { path = p.name + "/" + path; p = p.parent; }

        Renderer[] rs = current.GetComponentsInChildren<Renderer>(true);
        int skinned = 0, inactive = 0;
        string inactiveNames = "";

        for (int i = 0; i < rs.Length; i++)
        {
            if (rs[i] is SkinnedMeshRenderer) skinned++;
            if (!rs[i].gameObject.activeInHierarchy)
            {
                inactive++;
                if (inactiveNames.Length < 240) inactiveNames += rs[i].name + "、";
            }
        }

        string tail = (inactive > 0)
            ? ("\n          ⚠ 有 " + inactive + " 个网格是失活状态（不会显示）：" + inactiveNames)
            : "\n          所有网格都是激活状态";

        Debug.Log("[角色展示] 用的模型：" + path
                  + "\n          复制出的网格：" + rs.Length + " 个（蒙皮网格 " + skinned + " 个）" + tail);
    }

    private static void SetLayerRecursively(GameObject go, int layer)
    {
        if (go == null) return;
        go.layer = layer;

        for (int i = 0; i < go.transform.childCount; i++)
            SetLayerRecursively(go.transform.GetChild(i).gameObject, layer);
    }
}
