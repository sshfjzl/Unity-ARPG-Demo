using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class CameraCotrol : MonoBehaviour
{
    public GameObject target;

    [Header("视野 FOV（想调初始视野改这里，不是 Camera 组件里的那个）")]
    [Tooltip("★ 游戏开始时用的视野角度：Start() 会拿它覆盖相机的 FOV，所以在 Camera 组件里改会被打回这个值")]
    public float defaultFOV = 60f;
    [Tooltip("鼠标滚轮缩放速度")]
    public float zoomSpeed = 150f;
    [Tooltip("FOV 变化的平滑时间，越小越跟手")]
    public float smoothTime = 0.08f;
    [Tooltip("滚轮能缩到的最小 FOV（放大上限）")]
    public float minFOV = 15f;
    [Tooltip("滚轮能放到的最大 FOV（缩放下限）")]
    public float maxFOV = 90f;

    [Header("鼠标旋转")]
    [Tooltip("左右转视角灵敏度：越大越灵敏（原来是 2，现在 6）")]
    public float sensitivityX = 6f;
    [Tooltip("上下转视角灵敏度：越大越灵敏（原来是 2，现在 6）")]
    public float sensitivityY = 6f;

    [Header("初始角度")]
    public float defaultAngleX = -90f;
    public float defaultAngleY = 10f;

    [Header("相机距离")]
    [Tooltip("没被建筑挡住时，相机离角色多远（滚轮调的是 FOV，不是这个）")]
    public float distance = 15f;
    public float height = 5f;

    [Header("瞄准点高度")]
    public float lookHeight = 0.5f;      // 初始看向腰部（看到全身）
    public float zoomLookHeight = 1.5f;  // 缩放时看向头部

    //=========================================================
    // 防穿墙 / 自动避让建筑
    //=========================================================

    [Header("防嵌入建筑（相机会自动向角色方向拉近）")]
    [Tooltip("总开关：勾着才会检测建筑，并在要嵌进去时自动拉近、不嵌时平滑拉回原距离")]
    public bool enableCollision = true;

    [Tooltip("★ 以角色身上哪个点为基准：相机拉近时朝这个点移动，最小距离也从这里算。\n" +
             "留空 = 用「角色 transform + 下面的基准偏移」（推荐留空，换角色也能自动跟着走）")]
    public Transform headTarget;

    [Tooltip("★ 基准点（头部）相对角色 transform 的偏移：x / y / z 都能调。\n" +
             "(0,0,0) = 正好是角色的 transform 位置；想让基准点落在头上一般填 (0, 1.6, 0)")]
    public Vector3 headOffset = Vector3.zero;

    [Tooltip("★ 相机到头部基准点的距离 ≤ 这个值时，把角色模型隐藏掉（0 = 不隐藏）。\n" +
             "不隐藏的话，相机贴在头里会看到角色内部")]
    public float hideCharacterDistance = 0.15f;

    [Tooltip("把相机当成一个球来算半径：越大离墙越远、越不容易穿帮；0.2 ~ 0.4 比较合适")]
    public float cameraRadius = 0.3f;

    [Tooltip("哪些层算建筑：默认全部。可以把角色/UI 所在的层去掉")]
    public LayerMask obstacleMask = ~0;

    [Tooltip("★ 这些层不参与相机避让 —— 椅子、路牌这类小物件放在 Smobstacle 层，" +
             "相机就不会再因为它们突然拉近（留 0 会自动填成 Smobstacle）")]
    public LayerMask ignoreLayers;

    [Tooltip("相机到基准点的直线距离小于它 → 相机直接和头部重合（就不再往后拉了）")]
    public float minDistance = 1.5f;

    [Tooltip("离墙额外留的余量，避免相机正好贴在墙面上")]
    public float collisionPadding = 0.15f;

    [Tooltip("不嵌建筑时，从墙边慢慢拉回原定距离的速度（单位/秒），越小越顺滑")]
    public float returnSpeed = 6f;

    [Tooltip("被挡住时【拉近】的速度（单位/秒）。越大越快、越不容易穿墙；调小会更顺滑，但可能短暂穿一点")]
    public float pullInSpeed = 25f;

    [Tooltip("相机已经真的在物体里面时，是否立刻拉出来（安全优先，避免看到建筑内部/只剩天空盒）")]
    public bool snapWhenEmbedded = true;

    [Tooltip("不被挡之后等这么久才开始慢慢拉远，防止在椅子/树旁边来回抖动（秒）")]
    public float extendDelay = 0.15f;

    [Tooltip("小于这个体积（长×宽×高，单位是米的立方）的物件——椅子、路灯、细树干这类——不参与检测，" +
             "不会让相机拉近。0 = 全部都算。想让薄墙也算就把这个值调小")]
    public float minObstacleVolume = 2f;

    [Tooltip("（可选）额外忽略的物体：比如角色手里的武器。角色自己永远会被忽略")]
    public Transform ignoreRoot;

    [Header("相机高度下限（别让视角钻到地面下面）")]
    [Tooltip("勾上（默认）：每帧自动向下打一条射线找脚下地面的高度，爬山、走斜坡都准。\n" +
             "不勾：直接用下面的 Ground Y")]
    public bool autoGroundHeight = true;

    [Tooltip("自动模式没打到地面时用的地面高度")]
    public float groundY = 0f;

    [Tooltip("★ 相机至少要比地面高这么多（你自己调这个数）")]
    public float minHeightAboveGround = 1f;

    [Tooltip("哪些层算地面（留 0 自动用 Ground 层）")]
    public LayerMask groundMask;

    [Header("调试")]
    [Tooltip("打开后：出现「相机贴在建筑里 / 视线被挡住」时，在 Console 打印是哪种情况、被谁挡的" +
             "（同一情况 0.5 秒最多一条）")]
    public bool debugCamera = true;

    //=========================================================

    private float delta;
    private float currentFOV;
    private float targetFOV;
    private float fovVelocityRef;
    private float currentAngleX;
    private float currentAngleY;
    private bool allowMouseInput = false;
    private Vector2 smoothMouseDelta;
    private Vector2 mouseDeltaVelocity;

    // 目标丢失兜底：切人的瞬间 GameManager.playerModol 可能短暂为空/失活，
    // 记录最后一次有效的跟随对象，避免相机在切换帧失去目标。
    private GameObject lastValidTarget;

    // 防穿墙用的缓存
    private float actualDistance = -1f;          // 当前实际距离（-1 = 还没算过）
    private readonly Collider[] overlapBuffer = new Collider[32];
    private readonly RaycastHit[] rayBuffer = new RaycastHit[16];
    private const float obstacleBoundsProbeRadius = 10f;  // 找附近建筑碰撞体用的搜索半径
    private bool warnedHeadFallback;
    private float lastCameraLogTime = -999f;

    // 贴脸时被隐藏的角色模型（换角色 / 禁用时会还原）
    private GameObject hiddenCharacter;
    private readonly List<Renderer> hiddenRenderers = new List<Renderer>();
    private readonly List<bool> hiddenRendererStates = new List<bool>();
    private float obstacleTime;                  // 最近一次被挡的时间（用来做“等一会儿再拉远”）

    void Start()
    {
        // 没在 Inspector 里指定「不参与避让的层」就自动用 Smobstacle
        // （椅子、路牌这类小物件放这一层，相机就不会再被它们拉近）
        if (ignoreLayers.value == 0) ignoreLayers = LayerMask.GetMask("Smobstacle");

        // 地面层留 0 就自动用 Ground 层
        if (groundMask.value == 0) groundMask = LayerMask.GetMask("Ground");

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        currentFOV = defaultFOV;
        targetFOV = defaultFOV;
        Camera.main.fieldOfView = currentFOV;

        currentAngleX = defaultAngleX;
        currentAngleY = defaultAngleY;

        // 开局就锁定当前登场角色并摆好相机：
        // 原来这里 target 还是空的（运行时代码才在 LateUpdate 里给它赋值），
        // 所以刚运行的瞬间相机会停在场景里保存的位置、没有对准角色。
        target = FindCurrentPlayer();
        UpdateCameraPosition();

        Invoke(nameof(EnableMouseInput), 0.2f);
    }

    /// <summary>
    /// 取当前登场角色的物体：
    /// 优先 GameManager.playerModol（切人时由 PlayerSwitchManager 更新），
    /// 它还没赋值就退回 PlayerControl，最后兜底找场景里第一个激活的角色。
    /// </summary>
    GameObject FindCurrentPlayer()
    {
        if (GameManager.Instance != null && GameManager.Instance.playerModol != null)
        {
            GameObject go = GameManager.Instance.playerModol.gameObject;
            if (go.activeInHierarchy) return go;
        }

        if (PlayerControl.Instance != null && PlayerControl.Instance.currentPlayerModol != null)
        {
            GameObject go = PlayerControl.Instance.currentPlayerModol.gameObject;
            if (go.activeInHierarchy) return go;
        }

        PlayerModol[] players = FindObjectsByType<PlayerModol>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        return (players != null && players.Length > 0) ? players[0].gameObject : null;
    }

    void EnableMouseInput()
    {
        if (Mouse.current != null)
        {
            Mouse.current.WarpCursorPosition(new Vector2(Screen.width / 2, Screen.height / 2));
            Mouse.current.delta.ReadValue();
        }
        allowMouseInput = true;
    }

    void LateUpdate()
    {
        if (UIManager.Instance != null && UIManager.Instance.IsBlockingPlayerInput())
        {
            return;
        }

        // 始终跟随当前登场角色（角色切换系统会更新 GameManager.playerModol）。
        // 切人瞬间 playerModol 可能短暂为 null/指向已失活角色，
        // 此时保留上一次有效目标继续跟随，避免“没有目标”的空档帧。
        GameObject nextTarget = FindCurrentPlayer();
        if (nextTarget != null)
        {
            target = nextTarget;
            lastValidTarget = nextTarget;
        }
        else if (lastValidTarget != null && lastValidTarget.activeInHierarchy)
        {
            target = lastValidTarget;
        }
        else if (target == null)
        {
            return; // 从未有过有效目标
        }
        // 若 target 已被销毁则保持不动即可，避免空引用
        if (target == null) return;

        Mouse mouse = Mouse.current;
        if (mouse == null) return;

        if (allowMouseInput)
        {
            Vector2 rawDelta = mouse.delta.ReadValue();

            // ✅ 限制最大增量（防止跳跃）
            rawDelta.x = Mathf.Clamp(rawDelta.x, -10f, 10f);
            rawDelta.y = Mathf.Clamp(rawDelta.y, -10f, 10f);

            // ✅ 平滑鼠标增量（丝滑过渡）
            smoothMouseDelta = Vector2.SmoothDamp(
                smoothMouseDelta,
                rawDelta,
                ref mouseDeltaVelocity,
                0.01f  // 平滑时间，越小越灵敏
            );

            if (smoothMouseDelta.magnitude > 0.01f)
            {
                currentAngleX += smoothMouseDelta.x * sensitivityX * Time.deltaTime * 3;
                currentAngleY -= smoothMouseDelta.y * sensitivityY * Time.deltaTime * 3;
                currentAngleY = Mathf.Clamp(currentAngleY, -85f, 85f);
            }

            float scrollDelta = mouse.scroll.ReadValue().y;
            if (scrollDelta != 0f)
            {
                delta = scrollDelta * zoomSpeed * Time.deltaTime;
                targetFOV -= delta;
                targetFOV = Mathf.Clamp(targetFOV, minFOV, maxFOV);
            }

            currentFOV = Mathf.SmoothDamp(currentFOV, targetFOV, ref fovVelocityRef, smoothTime);
            Camera.main.fieldOfView = currentFOV;
        }

        UpdateCameraPosition();
    }

    /// <summary>
    /// 每帧：先算出「没被挡住时该在的位置」，再检查从这个位置到角色的这条线
    /// （以及相机本身）有没有嵌进建筑：
    ///   · 嵌了 → 顺着原来的方向朝角色那一点拉近，直到不嵌（角度不变）
    ///   · 拉近后离基准点不到 minDistance → 直接和头部重合
    ///   · 不嵌了 → 平滑地拉回原定距离
    /// </summary>
    void UpdateCameraPosition()
    {
        if (target == null) return;

        // ① 基准点（头部）：拉近朝它靠、最小距离也从它算
        Vector3 pivot = GetHeadPosition();

        // ② “原定”相机位置：和以前完全一样（角度 + distance + height）
        Quaternion rotation = Quaternion.Euler(currentAngleY, currentAngleX, 0f);
        Vector3 offset = rotation * new Vector3(0, 0, -distance);
        Vector3 wantedPos = target.transform.position + offset + Vector3.up * height;

        // ③ 基准点 → 原定位置 的方向；避让时只改距离，方向角度一律不动
        Vector3 dir = wantedPos - pivot;
        float wanted = dir.magnitude;
        if (wanted < 0.001f)
        {
            dir = rotation * Vector3.back;
            wanted = 0.001f;
        }
        else
        {
            dir /= wanted;
        }

        // ④ 这一帧最多能离基准点多远（会被建筑截断）
        float allowed = enableCollision ? ResolveAllowedDistance(pivot, dir, wanted) : wanted;

        // 离头部太近 → 直接和头部重合（不再往后拉）
        if (allowed < minDistance) allowed = 0f;

        if (actualDistance < 0f) actualDistance = wanted;                 // 第一帧

        // ⚠ 只要还处于「被挡住 / 被压近」的状态，就一直刷新计时。
        //   原来只在「正在拉近的那几帧」刷新，相机贴到最短距离不再移动后计时就过期了，
        //   于是只要有一帧射线没打中，就开始慢慢拉远，下一帧又打中 → 又拉近，
        //   表现就是「重合一下、慢慢拉远、再重合」的抽搐。
        if (allowed < wanted - 0.01f) obstacleTime = Time.time;

        if (allowed < actualDistance - 0.001f)
        {
            if (snapWhenEmbedded && IsEmbedded(transform.position))
            {
                // 相机已经真的在物体里面了 → 立刻出来（不然会看到建筑内部/只剩天空盒）
                actualDistance = allowed;
            }
            else
            {
                // 平时是平滑拉近，不会“啪”一下贴到脸上
                actualDistance = Mathf.MoveTowards(actualDistance, allowed, pullInSpeed * Time.deltaTime);
            }
        }
        else if (Time.time - obstacleTime >= RequiredClearTime())
        {
            // 不被挡了 → 平滑拉回原定距离（等了 extendDelay 才动手，避免来回抖）
            actualDistance = Mathf.MoveTowards(actualDistance, allowed, returnSpeed * Time.deltaTime);
        }

        actualDistance = Mathf.Clamp(actualDistance, 0f, wanted);

        // ⑤ 落位：方向不变，只改距离
        if (actualDistance <= 0.05f)
        {
            // 和头部重合：位置就是基准点（= 角色 transform + Head Offset，xyz 都能调）
            transform.position = pivot;
        }
        else
        {
            transform.position = pivot + dir * actualDistance;
        }

        // ⑤-2 高度下限：不低于「地面 + Min Height Above Ground」
        ApplyMinHeight();

        // 贴到头部（或比 Hide Character Distance 更近）时把角色模型藏起来
        UpdateCharacterVisibility();

        // ⑥ 朝向：和原来一样按 FOV 决定看腰还是看头
        float t = Mathf.InverseLerp(minFOV, defaultFOV, currentFOV);  // minFOV=放大, defaultFOV=正常
        float currentLookHeight = Mathf.Lerp(zoomLookHeight, lookHeight, t);
        Vector3 lookTarget = target.transform.position + Vector3.up * currentLookHeight;

        if (actualDistance <= 0.05f)
        {
            // 相机已经和头部重合：再 LookAt 角色自己会转得乱转，这里用当前视角方向当第一人称
            transform.rotation = rotation;
        }
        else
        {
            transform.LookAt(lookTarget);
        }
    }

    //=========================================================
    // 防嵌入建筑
    //=========================================================

    /// <summary>基准点：优先用你拖进来的头部物体，否则用「角色 transform + headOffset」</summary>
    Vector3 GetHeadPosition()
    {
        if (target == null) return transform.position;

        // 拖进来的头部物体必须挂在当前角色下面才用它（换角色后旧角色的头就不该再用了）
        if (headTarget != null && headTarget.IsChildOf(target.transform))
        {
            warnedHeadFallback = false;
            return headTarget.position;
        }

        if (headTarget != null && !warnedHeadFallback)
        {
            warnedHeadFallback = true;
            Debug.LogWarning("[相机] Head Target（" + headTarget.name + "）不在当前角色下面（换角色了？），"
                             + "这次改用「角色 transform + 基准偏移 " + headOffset + "」。想固定用头部骨骼的话，"
                             + "把 Head Target 留空、直接调「基准偏移」更稳。");
        }

        return target.transform.position + headOffset;
    }

    /// <summary>
    /// 需要连续「完全没被挡」多久才允许拉远。
    ///
    /// 相机已经和头部重合时用更长的时间（0.6 秒）：那个状态下你左右晃鼠标，
    /// 「角色 → 相机方向」的射线会一会儿打到墙、一会儿从墙缝穿过去，
    /// 每次短暂没打到就开始往外拉，看起来就是「一晃鼠标镜头就慢慢弹开」。
    /// </summary>
    float RequiredClearTime()
    {
        bool coinciding = actualDistance <= 0.05f;
        return coinciding ? Mathf.Max(extendDelay, 0.6f) : extendDelay;
    }

    /// <summary>
    /// 算这一帧相机最多能离基准点多远：
    ///   从角色朝相机的方向打一条射线 ——
    ///     · 打到建筑：说明相机在建筑里面 / 建筑后面 → 距离缩短到撞点前面一点
    ///     · 没打到：距离原样不动（也就是回到原位）
    ///   另外再从想去的距离往回退几格，防止相机正卡在墙体里面。
    ///
    /// ⚠ 为什么不用「球体重叠检测」：你场景里的建筑是 MeshCollider（非凸网格），
    ///   Unity 把它当成一层壳 —— 相机完全进到房子**内部**、没碰到墙面时，
    ///   OverlapSphere 什么都返回不了，所以之前一直显示"没有嵌进建筑"。
    ///   射线就不一样：只要相机在墙的另一侧/里面，射线必然先打到那面墙。
    /// </summary>
    float ResolveAllowedDistance(Vector3 pivot, Vector3 dir, float wanted)
    {
        int mask = EffectiveObstacleMask();
        float allowed = wanted;
        string reason = null;

        // ① 角色 → 相机 的射线：被墙挡住就把距离截断。
        //    只打一条很容易「擦着墙缝 / 窗户过去」，所以打五条：
        //    中心 + 左右 + 上下（偏移量 = 相机半径），取最近的那个结果。
        Vector3 side = transform.right * (cameraRadius * 0.8f);
        Vector3 upOff = transform.up * (cameraRadius * 0.8f);
        CastForCameraObstruction(pivot, dir, wanted, mask, ref allowed, ref reason);
        CastForCameraObstruction(pivot + side, dir, wanted, mask, ref allowed, ref reason);
        CastForCameraObstruction(pivot - side, dir, wanted, mask, ref allowed, ref reason);
        CastForCameraObstruction(pivot + upOff, dir, wanted, mask, ref allowed, ref reason);
        CastForCameraObstruction(pivot - upOff, dir, wanted, mask, ref allowed, ref reason);

        if (allowed <= 0.01f)
        {
            CameraLog(wanted, 0f, reason);
            return 0f;                       // 贴脸了 → 调用方会判定为「与头部重合」
        }

        // ② 从想去的距离往回退，退到相机那个点既不在实体里、也不在建筑里。
        //
        //    这里分两种情况（移动引起的嵌入就是第二种，之前漏掉了）：
        //      · 角色在建筑外面：相机只要落进建筑包围盒就算进去了
        //      · 角色自己也在建筑里（走进屋子/贴进门洞）：整个房间都在包围盒里，
        //        不能用包围盒判断，改用更大的重叠半径去抓「相机贴着墙 / 门框」
        bool pivotInBuilding = InsideAnyBuildingBounds(pivot, mask);
        float embedRadius = pivotInBuilding ? (cameraRadius + 0.5f) : cameraRadius;

        float d = allowed;
        float stepSize = Mathf.Max(0.05f, cameraRadius);
        int guard = 0;
        while (d > 0.01f && guard < 200 && PointIsInsideObstacle(pivot + dir * d, embedRadius, pivotInBuilding, mask))
        {
            d -= stepSize;
            guard++;
        }
        if (d < allowed - 0.01f)
        {
            reason = pivotInBuilding
                     ? "角色在建筑里、相机贴着墙/门框"
                     : "相机那个位置在建筑里（" + OverlapNames(pivot + dir * allowed) + "）";
            allowed = Mathf.Max(0f, d);
        }

        if (reason != null) CameraLog(wanted, allowed, reason);
        return allowed;
    }

    /// <summary>
    /// 这个点是不是在建筑里：
    ///   ① 已经贴进/陷进实体（盒子、胶囊、凸网格）→ 重叠检测直接能抓到
    ///   ② 落在某个建筑碰撞体的包围盒里 → 兜底（非凸 MeshCollider 是一层壳，
    ///      点进到房子内部时 ① 抓不到，但它的包围盒一定包含这个点）
    /// </summary>
    bool PointIsInsideObstacle(Vector3 pos, float embedRadius, bool pivotInBuilding, int mask)
    {
        // ① 相机贴着/陷进实体（用给定的半径探测）
        if (IsEmbedded(pos, embedRadius)) return true;

        // ② 角色在建筑外面、相机却落进了建筑包围盒 → 判定为「相机在建筑里」
        //    （非凸 MeshCollider 是一层壳，只有这条能抓到"相机进到房子内部"）
        //    角色自己也在建筑里时不能这么判（整个房间都在包围盒里），
        //    那种情况靠上面 ① 用更大的半径来抓"相机贴着墙/门框"。
        if (!pivotInBuilding && InsideAnyBuildingBounds(pos, mask)) return true;

        return false;
    }

    /// <summary>这个点是不是落在某个建筑碰撞体的包围盒里</summary>
    bool InsideAnyBuildingBounds(Vector3 pos, int mask)
    {
        int n = Physics.OverlapSphereNonAlloc(pos, obstacleBoundsProbeRadius, overlapBuffer,
                                              mask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Collider c = overlapBuffer[i];
            if (c == null || IsSelf(c) || IsTooSmall(c)) continue;

            // 地面 / 路面这类扁平碰撞体不算建筑：它们的包围盒会把角色也罩进去，
            // 不然「角色在建筑里」会永远成立，包围盒兜底就废了。
            if (c.bounds.size.y < 2f) continue;

            if (c.bounds.Contains(pos)) return true;
        }
        return false;
    }

    /// <summary>从 origin 朝 dir 打一条射线，被挡住就把 allowed 压小（取最近的结果）</summary>
    void CastForCameraObstruction(Vector3 origin, Vector3 dir, float wanted, int mask,
                                  ref float allowed, ref string reason)
    {
        // ⚠ 必须用 NonAlloc 取「最近的、不是角色自己的」那个命中。
        //    单发 Raycast 的话，第一个命中经常是角色自己的碰撞体（射线就是从角色体内出发的），
        //    过滤掉之后就看不到后面的墙了 —— 表现就是「怎么都不触发」。
        int n = Physics.RaycastNonAlloc(origin, dir, rayBuffer, wanted, mask, QueryTriggerInteraction.Ignore);

        float bestDist = float.MaxValue;
        Collider bestCol = null;
        for (int i = 0; i < n; i++)
        {
            Collider c = rayBuffer[i].collider;
            if (c == null || IsSelf(c) || IsTooSmall(c)) continue;
            if (rayBuffer[i].distance < bestDist)
            {
                bestDist = rayBuffer[i].distance;
                bestCol = c;
            }
        }

        if (bestCol == null) return;

        float d = bestDist - collisionPadding;
        if (d < allowed)
        {
            allowed = d;
            reason = "被 " + DescribeForLog(bestCol) + " 挡住，它距角色 " + bestDist.ToString("0.00") + " 米";
        }
    }

    //=========================================================
    // 贴到头部时隐藏角色模型
    //=========================================================

    /// <summary>相机离头部 ≤ Hide Character Distance 时隐藏角色，离开后还原</summary>
    void UpdateCharacterVisibility()
    {
        bool shouldHide = hideCharacterDistance > 0f && target != null && actualDistance <= hideCharacterDistance;

        if (shouldHide)
        {
            if (hiddenCharacter != target)     // 换角色了 → 先把上一个还原，再藏新的
            {
                RestoreCharacterRenderers();
                HideCharacterRenderers(target);
            }
        }
        else
        {
            RestoreCharacterRenderers();
        }
    }

    void HideCharacterRenderers(GameObject go)
    {
        hiddenRenderers.Clear();
        hiddenRendererStates.Clear();

        Renderer[] rs = go.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rs.Length; i++)
        {
            if (rs[i] == null) continue;
            hiddenRenderers.Add(rs[i]);
            hiddenRendererStates.Add(rs[i].enabled);
            rs[i].enabled = false;
        }

        hiddenCharacter = go;
    }

    void RestoreCharacterRenderers()
    {
        for (int i = 0; i < hiddenRenderers.Count; i++)
        {
            if (hiddenRenderers[i] != null) hiddenRenderers[i].enabled = hiddenRendererStates[i];
        }
        hiddenRenderers.Clear();
        hiddenRendererStates.Clear();
        hiddenCharacter = null;
    }

    void OnDisable()
    {
        RestoreCharacterRenderers();      // 别把角色留在隐形状态
    }

    void OnDestroy()
    {
        RestoreCharacterRenderers();
    }

    /// <summary>
    /// 相机高度下限：不低于「地面 Y + Min Height Above Ground」。
    /// 地面 Y 默认每帧自动向下打一条射线找（爬山、斜坡也准），打不到就用你填的 Ground Y。
    /// 只是把相机往上抬，视角方向不变（仍然看着角色）。
    /// </summary>
    void ApplyMinHeight()
    {
        Vector3 pos = transform.position;

        float floorY = groundY;

        if (autoGroundHeight)
        {
            Vector3 origin = new Vector3(pos.x, pos.y + 100f, pos.z);
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 500f, groundMask, QueryTriggerInteraction.Ignore))
                floorY = hit.point.y;
        }

        float minY = floorY + minHeightAboveGround;
        if (pos.y < minY)
        {
            pos.y = minY;
            transform.position = pos;
        }
    }

    /// <summary>这个位置嵌在哪些物体里（返回名字，最多 3 个）</summary>
    string OverlapNames(Vector3 worldPos)
    {
        int n = Physics.OverlapSphereNonAlloc(worldPos, cameraRadius, overlapBuffer,
                                              EffectiveObstacleMask(), QueryTriggerInteraction.Ignore);
        string s = "";
        int count = 0;
        for (int i = 0; i < n; i++)
        {
            Collider c = overlapBuffer[i];
            if (c == null || IsSelf(c)) continue;
            if (count > 0) s += "、";
            s += DescribeForLog(c);
            count++;
            if (count >= 3) break;
        }
        return count == 0 ? "没找到（可能是触发体/没碰撞体）" : s;
    }

    string DescribeForLog(Collider c)
    {
        return c.name + "（层 " + LayerMask.LayerToName(c.gameObject.layer) + "）";
    }

    void CameraLog(float wanted, float final, string what)
    {
        if (!debugCamera) return;
        if (Time.time - lastCameraLogTime < 0.5f) return;
        lastCameraLogTime = Time.time;

        Debug.Log("[相机] 原定距离 " + wanted.ToString("0.00") + " → 实际 " + final.ToString("0.00")
                  + "\n    · 原因：" + (string.IsNullOrEmpty(what) ? "没有遮挡（保持原距离）" : what)
                  + "\n    · minDistance = " + minDistance
                  + "，小于 " + minObstacleVolume + " 立方米的物件不参与检测"
                  + "\n    · 参与检测的层：" + MaskToNames(EffectiveObstacleMask()));
    }

    string MaskToNames(int mask)
    {
        string s = "";
        for (int i = 0; i < 32; i++)
        {
            if ((mask & (1 << i)) == 0) continue;
            string n = LayerMask.LayerToName(i);
            if (string.IsNullOrEmpty(n)) n = "层" + i;
            if (s.Length > 0) s += "、";
            s += n;
        }
        return s;
    }

    /// <summary>这个位置是不是嵌在建筑里（角色自己不算）</summary>
    bool IsEmbedded(Vector3 worldPos, float radius = -1f)
    {
        if (radius <= 0f) radius = cameraRadius;

        int n = Physics.OverlapSphereNonAlloc(worldPos, radius, overlapBuffer,
                                              EffectiveObstacleMask(), QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Collider c = overlapBuffer[i];
            if (c == null || IsSelf(c) || IsTooSmall(c)) continue;
            return true;
        }
        return false;
    }

    /// <summary>真正参与相机避让的层：obstacleMask 去掉 ignoreLayers（Smobstacle 这类小物件）</summary>
    int EffectiveObstacleMask()
    {
        return obstacleMask.value & ~ignoreLayers.value;
    }

    /// <summary>
    /// 太小的小物件（椅子、路灯、细树干…）不参与检测：
    /// 它们体积小，但同样会让相机来回拉近拉远，看起来就是“视角突然瞬移”。
    /// 判定用的是碰撞体包围盒的体积（长×宽×高）。
    /// </summary>
    bool IsTooSmall(Collider c)
    {
        if (minObstacleVolume <= 0f) return false;

        Vector3 s = c.bounds.size;
        return (s.x * s.y * s.z) < minObstacleVolume;
    }

    /// <summary>角色自己（还有相机自己、ignoreRoot）不算障碍</summary>
    bool IsSelf(Collider c)
    {
        if (c == null) return true;

        Transform ct = c.transform;
        if (ct == transform || ct.IsChildOf(transform)) return true;       // 相机自己
        if (ignoreRoot != null && ct.IsChildOf(ignoreRoot)) return true;   // 额外忽略的物体

        if (target != null)
        {
            Transform t = target.transform;
            if (ct == t || ct.IsChildOf(t)) return true;                   // 当前角色
        }
        return false;
    }

    void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            allowMouseInput = false;
        }
        else
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            Invoke(nameof(EnableMouseInput), 0.1f);
        }
    }
}
