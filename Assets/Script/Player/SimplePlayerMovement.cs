using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody))]
public class SimplePlayerMovement : MonoBehaviour
{
    [Header("移动参数")]
    [SerializeField] private float walkSpeed = 5f;
    [SerializeField] private float runSpeed = 8f;

    [Header("跳跃参数")]
    [SerializeField] private float jumpForce = 6f;
    [SerializeField] private float gravityMultiplier = 2f;
    [SerializeField] private float jumpBufferDuration = 0.15f; // 跳跃缓冲时间

    [Header("落地检测")]
    [Tooltip("从脚底往下检测地面的距离")]
    [SerializeField] private float groundCheckDistance = 0.25f;
    [Tooltip("检测用的球半径：越大越不容易把「站在台阶边缘 / 斜坡上」误判成悬空")]
    [SerializeField] private float groundCheckRadius = 0.28f;
    [Tooltip("哪些层算地面和障碍（默认全部）")]
    [SerializeField] private LayerMask groundMask = ~0;
    [Tooltip("离开地面后还能跳的宽限时间（土狼时间）")]
    [SerializeField] private float coyoteTime = 0.12f;

    [Header("身体碰撞体")]
    [Tooltip("留空自动取：根物体上的 CapsuleCollider，没有就取最大的那个碰撞体。\n" +
             "⚠ 角色身上有多个碰撞体（比如攻击盒）时，可以在这里指定真正的身体碰撞体")]
    [SerializeField] private Collider bodyCollider;

    [Header("自动翻越矮障碍")]
    [Tooltip("★ 低于这个高度（米）的障碍会直接翻过去，不用按跳跃。0 = 关闭自动翻越")]
    [SerializeField] private float maxStepHeight = 0.8f;
    [Tooltip("低于这个落差就当成平地（防止地面上的极细小凹凸也触发翻越）。默认 0.02 米；" +
             "调大会出现「几厘米的小台阶把角色卡住、却判定成不用翻」的情况")]
    [SerializeField] private float minStepHeight = 0.02f;
    [Tooltip("往前探的距离（会再加上身体半径）")]
    [SerializeField] private float stepForwardCheck = 0.35f;
    [Tooltip("翻越时往前挪多少（差不多是站到台阶上面的距离）")]
    [SerializeField] private float stepForwardMove = 0.45f;
    [Tooltip("翻越时往上+往前移动的速度（单位/秒），越小越慢越明显")]
    [SerializeField] private float stepUpSpeed = 5f;
    [Tooltip("翻越过程中临时忽略 Obstacle 层碰撞（和跳跃用的是同一套设置）")]
    [SerializeField] private bool ignoreObstacleWhileStep = true;

    [Tooltip("跳 / 翻越时临时忽略哪些层的碰撞。\n" +
             "留 0 会自动填成：Obstacle（建筑等障碍）+ Smobstacle（椅子、路牌这类小物件）")]
    [SerializeField] private LayerMask jumpIgnoreLayers;
    [Tooltip("翻越动画的 Trigger 名（留空 = 不触发，继续播当前动画）")]
    [SerializeField] private string vaultTriggerName = "";

    [Header("调试日志")]
    [Tooltip("卡住时在 Console 打印「是谁挡的、顶面比脚底高多少」")]
    [SerializeField] private bool debugBlocked = true;
    [Tooltip("自动翻越没触发时打印原因")]
    [SerializeField] private bool debugStepUp = true;

    [Header("相机")]
    [SerializeField] private Transform cameraTransform;

    private Rigidbody rb;
    private Collider col;                  // 实际参与检测的身体碰撞体
    private Animator animator;
    private Vector2 moveInput;
    private bool isRunning;
    private float currentSpeed;
    private CharacterVfx vfx;          // 角色特效（奔跑气流），挂在同一个物体上
    private float velocityRef;

    public bool isGrounded;
    private bool jumpRequested;
    private float jumpBufferTimer;
    private float lastGroundedTime = -999f;

    // 翻越状态
    private bool isStepping;
    private Vector3 stepTargetPos;
    private float stepTimer;
    private bool gravityWasOn = true;
    private float stuckTime;                 // 想走却走不动的持续时间
    private Vector3 lastStepPosition;        // 上一物理帧的位置（用来算真实移动速度）

    // 临时忽略 Obstacle 层（跳跃 / 翻越共用一套标记）
    private float obstacleIgnoreUntil = -1f;
    private bool obstacleIgnored;

    private float lastLogTime = -999f;

    private readonly RaycastHit[] groundHitBuffer = new RaycastHit[8];
    private readonly Collider[] groundOverlapBuffer = new Collider[16];
    private readonly Collider[] roomOverlapBuffer = new Collider[16];
    private readonly Collider[] frontOverlapBuffer = new Collider[16];
    private readonly List<int> jumpIgnoreLayerIndices = new List<int>();
    private static readonly Vector3[] CornerOffsets =
    {
        new Vector3( 1f, 0f,  1f),
        new Vector3( 1f, 0f, -1f),
        new Vector3(-1f, 0f,  1f),
        new Vector3(-1f, 0f, -1f)
    };

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.freezeRotation = true;
        col = ResolveBodyCollider();

        gravityWasOn = rb.useGravity;

        BuildJumpIgnoreLayers();

        if (cameraTransform == null)
            cameraTransform = Camera.main?.transform;

        vfx = GetComponent<CharacterVfx>();   // 没有挂特效组件也不影响移动
    }

    void Update()
    {
        RefreshObstacleIgnore();

        if (UIManager.Instance != null && UIManager.Instance.IsBlockingPlayerInput())
        {
            moveInput = Vector2.zero;
            isRunning = false;
            if (vfx != null) vfx.SetRunning(false);
            return;
        }
        ReadInput();
        CheckGrounded();
        UpdateJumpBuffer(); //每帧更新缓冲
        DebugIfBlocked();
        UpdateRunEffect();  //奔跑气流
    }

    /// <summary>
    /// 奔跑气流：按住奔跑键 + 有方向输入 + 速度起来了（可选：必须踩在地上）→ 显示，
    /// 其它情况收掉。具体特效由角色身上的 CharacterVfx 决定。
    /// </summary>
    private void UpdateRunEffect()
    {
        if (vfx == null) return;

        bool moving = moveInput.magnitude > 0.1f;
        bool fastEnough = currentSpeed > vfx.runMinSpeed;
        bool groundedOk = !vfx.runRequireGrounded || isGrounded;

        vfx.SetRunning(isRunning && moving && fastEnough && groundedOk);
    }

    void FixedUpdate()
    {
        // 上一物理帧「真实」移动了多少（物理解算之后的位置差）。
        // ⚠ 不能直接读 rb.linearVelocity：那是本帧我们刚设进去的目标速度，
        //   还没经过碰撞解算，被卡住时它一样是满速，判断就永远不成立。
        Vector3 moved = rb.position - lastStepPosition;
        moved.y = 0f;
        float actualSpeed = moved.magnitude / Mathf.Max(0.0001f, Time.fixedDeltaTime);
        lastStepPosition = rb.position;

        // 物理帧里再确认一次，跳和翻越的判定才准
        CheckGrounded();
        RefreshObstacleIgnore();

        if (isStepping)
        {
            UpdateStepUp();
            return;                     // 翻越期间不走普通移动，也不吃重力
        }

        HandleMovement();
        ApplyGravity();
        CheckStuckAndStepUp(actualSpeed);
    }

    private bool isRunLocked = false;  // 奔跑锁定状态
    private int priorityX; // 水平方向先按下的方向：-1 左，1 右
    private int priorityY; // 垂直方向先按下的方向：-1 下，1 上

    void ReadInput()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null) return;

        PlayerModol modol = GetComponent<PlayerModol>();
        if (modol != null)
        {
            if (modol.currentState == PlayerState.Attack || modol.isAttackCooldown)
            {
                moveInput = Vector2.zero;
                isRunning = false;
                return;
            }
        }

        bool left = keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed;
        bool right = keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed;
        bool up = keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed;
        bool down = keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed;

        if (left && !right) priorityX = -1;
        if (right && !left) priorityX = 1;
        if (up && !down) priorityY = 1;
        if (down && !up) priorityY = -1;

        float inputX = 0f;
        if (left && right) inputX = priorityX;
        else if (left) inputX = -1f;
        else if (right) inputX = 1f;

        float inputY = 0f;
        if (up && down) inputY = priorityY;
        else if (up) inputY = 1f;
        else if (down) inputY = -1f;

        moveInput = new Vector2(inputX, inputY);

        if (moveInput.magnitude > 1f) moveInput.Normalize();

        // 奔跑状态统一跟共享的 PlayerControl 走（动画和速度必须同一个数据源）
        if (PlayerControl.Instance != null)
        {
            isRunLocked = PlayerControl.Instance.isRunning;
        }
        else
        {
            if (keyboard.leftShiftKey.wasPressedThisFrame) isRunLocked = true;
            if (keyboard.ctrlKey.wasPressedThisFrame) isRunLocked = false;
        }

        isRunning = isRunLocked && moveInput.magnitude > 0.1f;

        if (keyboard.spaceKey.wasPressedThisFrame)
        {
            jumpBufferTimer = jumpBufferDuration;
        }
    }

    void UpdateJumpBuffer()
    {
        if (jumpBufferTimer > 0) jumpBufferTimer -= Time.deltaTime;

        if (jumpBufferTimer > 0 && CanJump())
        {
            jumpRequested = true;
            jumpBufferTimer = 0;
        }
    }

    /// <summary>现在能不能跳：在地面上，或者刚离开地面 coyoteTime 之内</summary>
    bool CanJump()
    {
        if (isGrounded) return true;
        return (Time.time - lastGroundedTime) <= coyoteTime;
    }

    //=========================================================
    // 落地检测
    //=========================================================

    void CheckGrounded()
    {
        if (col == null) col = ResolveBodyCollider();

        Vector3 feet;
        if (col != null)
        {
            Bounds b = col.bounds;
            feet = new Vector3(b.center.x, b.min.y, b.center.z);
        }
        else
        {
            feet = transform.position;
        }

        bool grounded = false;

        // ① 球体投射
        Vector3 origin = feet + Vector3.up * (groundCheckRadius + 0.02f);
        int n = Physics.SphereCastNonAlloc(origin, groundCheckRadius, Vector3.down, groundHitBuffer,
                                           groundCheckRadius + groundCheckDistance, groundMask,
                                           QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Collider c = groundHitBuffer[i].collider;
            if (c == null || IsMyCollider(c)) continue;
            grounded = true;
            break;
        }

        // ② 四个角的射线（站在台阶边缘时兜底）
        if (!grounded && col != null)
        {
            Bounds b = col.bounds;
            float ox = b.extents.x * 0.7f;
            float oz = b.extents.z * 0.7f;
            Vector3 top = new Vector3(b.center.x, b.min.y + 0.05f, b.center.z);

            for (int i = 0; i < CornerOffsets.Length; i++)
            {
                Vector3 p = top + new Vector3(CornerOffsets[i].x * ox, 0f, CornerOffsets[i].z * oz);
                if (Physics.Raycast(p, Vector3.down, out RaycastHit h, 0.2f, groundMask, QueryTriggerInteraction.Ignore))
                {
                    if (h.collider != null && !IsMyCollider(h.collider)) { grounded = true; break; }
                }
            }
        }

        // ③ 重叠兜底：只认「顶面在脚附近」的物体（地面 / 矮台阶），贴着墙不算落地
        if (!grounded && col != null)
        {
            float r = Mathf.Max(0.1f, groundCheckRadius * 0.6f);
            int m = Physics.OverlapSphereNonAlloc(feet + Vector3.up * 0.08f, r, groundOverlapBuffer,
                                                  groundMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < m; i++)
            {
                Collider c = groundOverlapBuffer[i];
                if (c == null || IsMyCollider(c)) continue;
                if (c.bounds.max.y <= feet.y + 0.25f) { grounded = true; break; }
            }
        }

        isGrounded = grounded;
        if (grounded) lastGroundedTime = Time.time;
    }

    public void ForceGroundedRefresh()
    {
        CheckGrounded();
    }

    public void InheritMoveState(SimplePlayerMovement from)
    {
        if (from == null) return;

        isRunLocked = from.isRunLocked;
        isRunning = from.isRunning;
        currentSpeed = from.currentSpeed;
        velocityRef = from.velocityRef;
    }

    void HandleMovement()
    {
        float targetSpeed = isRunning ? runSpeed : walkSpeed;
        if (moveInput.magnitude < 0.1f) targetSpeed = 0f;

        currentSpeed = Mathf.SmoothDamp(currentSpeed, targetSpeed, ref velocityRef, 0.02f);

        Vector3 moveDirection = GetMoveDirection();

        //跳跃
        if (jumpRequested && CanJump())
        {
            Vector3 vel = rb.linearVelocity;
            vel.y = 0f;
            rb.linearVelocity = vel;
            rb.linearVelocity = new Vector3(rb.linearVelocity.x, jumpForce, rb.linearVelocity.z);

            jumpRequested = false;
            SetObstacleIgnoreFor(0.1f);
        }

        if (moveDirection != Vector3.zero && currentSpeed > 0.01f)
        {
            Vector3 horizontalVelocity = moveDirection * currentSpeed;
            horizontalVelocity.y = 0;

            Vector3 targetVelocity = horizontalVelocity;
            targetVelocity.y = rb.linearVelocity.y;

            rb.linearVelocity = targetVelocity;

            Quaternion targetRotation = Quaternion.LookRotation(moveDirection);
            transform.rotation = Quaternion.Lerp(transform.rotation, targetRotation, 25f * Time.fixedDeltaTime);
        }
        else
        {
            Vector3 vel = rb.linearVelocity;
            vel.x = 0;
            vel.z = 0;
            rb.linearVelocity = vel;
        }
    }

    //=========================================================
    // 自动翻越矮障碍
    //=========================================================

    /// <summary>
    /// 【触发自动翻越】想走却走不动时才算「卡住」——
    /// 触发条件用「想走但实际没动」，而不是「前方探测到东西」。
    /// 后者对几厘米的小坎、路面接缝这类形状经常漏判，表现就是有时能过去、有时卡脚。
    /// </summary>
    void CheckStuckAndStepUp(float actualSpeed)
    {
        if (maxStepHeight <= 0f || col == null) return;
        if (isStepping) return;

        bool wantMove = isGrounded && moveInput.magnitude > 0.1f && currentSpeed > 0.3f;
        bool stuck = wantMove && actualSpeed < currentSpeed * 0.4f;   // 想走但实际几乎没动

        if (!stuck)
        {
            stuckTime = 0f;
            return;
        }

        stuckTime += Time.fixedDeltaTime;
        if (stuckTime < 0.05f) return;      // 等两帧，避免正常减速也触发

        // 卡住就试一次：脚前方那个面比脚底高一点点、又没超过 maxStepHeight，就抬上去
        if (TryStartStepUp(GetMoveDirection())) stuckTime = 0f;
    }

    /// <summary>
    /// 找脚前方能站的面：从上层往下探，量出它比脚底高多少。
    /// 落差在 (minStepHeight, maxStepHeight] 之间、面是水平的、落脚处放得下 → 翻过去（Y 抬一个落差）。
    /// </summary>
    bool TryStartStepUp(Vector3 moveDir)
    {
        if (maxStepHeight <= 0f || col == null) return false;
        if (moveDir == Vector3.zero) return false;

        Bounds b = col.bounds;
        float footY = b.min.y;
        float r = Mathf.Clamp(Mathf.Max(b.extents.x, b.extents.z), 0.05f, 1.5f);
        Vector3 footCenter = new Vector3(b.center.x, footY, b.center.z);

        float reach = r + stepForwardCheck;
        float probeR = Mathf.Max(0.08f, r * 0.9f);

        // ⚠ 在「几个不同的前方距离」各探一次：
        //    小坎常常正好卡在脚下，只探一个固定距离时射线会从它头顶越过去、
        //    量到的是后面的平地（落差≈0 → 被判成"不需要翻"）—— 这就是漏判卡脚的原因。
        float[] probeFactors = { 0.5f, 1f, 1.6f, 2.4f };

        bool found = false;
        float delta = 0f;

        for (int i = 0; i < probeFactors.Length; i++)
        {
            Vector3 p = footCenter + moveDir * (reach * probeFactors[i]);
            Vector3 dropOrigin = p + Vector3.up * (maxStepHeight + r + 0.3f);

            if (!Physics.SphereCast(dropOrigin, probeR, Vector3.down, out RaycastHit downHit,
                                    maxStepHeight + 0.6f, groundMask, QueryTriggerInteraction.Ignore))
                continue;
            if (IsMyCollider(downHit.collider)) continue;
            if (downHit.normal.y < 0.5f) continue;          // 落面是斜面 → 不算台阶

            float d = downHit.point.y - footY;
            if (d < minStepHeight || d > maxStepHeight) continue;

            // 用最近的那个有效落差
            found = true;
            delta = d;
            break;
        }

        if (!found)
        {
            StepLog("前方几个距离都量不到可站的矮台阶（落差要在 " +
                    minStepHeight.ToString("0.00") + " ~ " + maxStepHeight.ToString("0.00") + " 米之间）");
            return false;
        }

        // 站上去的位置放得下吗
        Vector3 targetPos = rb.position + Vector3.up * delta + moveDir * stepForwardMove;
        if (!HasRoom(targetPos, delta))
        {
            StepLog("台阶上面被别的物体占住了，不翻");
            return false;
        }

        BeginStepUp(targetPos);
        StepLog("翻越成功：抬高 " + delta.ToString("0.00") + " 米");
        return true;
    }

    /// <summary>目标位置够不够站（把角色碰撞体挪过去看有没有被别的物体占住）</summary>
    bool HasRoom(Vector3 targetRbPos, float riseY)
    {
        if (col == null) return true;

        Bounds b = col.bounds;
        Vector3 c = b.center + new Vector3(targetRbPos.x - rb.position.x, riseY, targetRbPos.z - rb.position.z);
        Vector3 half = b.extents * 0.9f;
        half.y = Mathf.Max(0.05f, half.y * 0.9f);

        float targetFeetY = b.min.y + riseY;

        int n = Physics.OverlapBoxNonAlloc(c, half, roomOverlapBuffer, transform.rotation,
                                           groundMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Collider other = roomOverlapBuffer[i];
            if (other == null || IsMyCollider(other)) continue;

            // 目标脚底以下的东西（台阶/地面本身）不算挡住
            if (other.bounds.max.y <= targetFeetY + 0.05f) continue;

            return false;
        }
        return true;
    }

    void BeginStepUp(Vector3 targetPos)
    {
        isStepping = true;
        stepTargetPos = targetPos;
        stepTimer = 0f;

        rb.linearVelocity = Vector3.zero;
        gravityWasOn = rb.useGravity;
        rb.useGravity = false;                 // 翻越过程中别往下掉

        RefreshObstacleIgnore();

        if (animator == null)
        {
            PlayerModol modol = GetComponent<PlayerModol>();
            animator = (modol != null && modol.animator != null) ? modol.animator : GetComponentInChildren<Animator>();
        }
        if (animator != null && !string.IsNullOrEmpty(vaultTriggerName))
            animator.SetTrigger(vaultTriggerName);
    }

    void UpdateStepUp()
    {
        stepTimer += Time.fixedDeltaTime;

        Vector3 to = stepTargetPos - rb.position;
        float dist = to.magnitude;

        if (dist <= 0.02f || stepTimer > 1f)
        {
            rb.position = stepTargetPos;       // 精确落到台阶面上（Y 正好抬了一个落差）
            EndStepUp();
            return;
        }

        Vector3 step = to / dist * Mathf.Min(dist, stepUpSpeed * Time.fixedDeltaTime);
        rb.MovePosition(rb.position + step);
    }

    void EndStepUp()
    {
        isStepping = false;
        rb.useGravity = gravityWasOn;
        rb.linearVelocity = Vector3.zero;

        isGrounded = true;                     // 刚站到台阶上，别让状态机切成悬空
        lastGroundedTime = Time.time;

        RefreshObstacleIgnore();
    }

    //=========================================================
    // 障碍物层临时忽略（跳跃 / 翻越共用）
    //=========================================================

    void SetObstacleIgnoreFor(float seconds)
    {
        obstacleIgnoreUntil = Time.time + seconds;
        RefreshObstacleIgnore();
    }

    /// <summary>
    /// 收集「跳跃 / 翻越时要临时忽略的层」。
    /// 留 0 就自动 = Obstacle（建筑这类障碍）+ Smobstacle（椅子、路牌这类小物件）。
    /// </summary>
    void BuildJumpIgnoreLayers()
    {
        jumpIgnoreLayerIndices.Clear();

        int mask = jumpIgnoreLayers.value;
        if (mask == 0)
        {
            mask = LayerMask.GetMask("Obstacle", "Smobstacle");
            jumpIgnoreLayers = mask;
        }

        for (int i = 0; i < 32; i++)
        {
            if ((mask & (1 << i)) == 0) continue;
            if (i == gameObject.layer) continue;      // 自己那层不用管
            jumpIgnoreLayerIndices.Add(i);
        }
    }

    void RefreshObstacleIgnore()
    {
        bool want = (Time.time < obstacleIgnoreUntil) || (isStepping && ignoreObstacleWhileStep);
        if (want == obstacleIgnored) return;

        obstacleIgnored = want;

        for (int i = 0; i < jumpIgnoreLayerIndices.Count; i++)
        {
            Physics.IgnoreLayerCollision(gameObject.layer, jumpIgnoreLayerIndices[i], want);
        }
    }

    void ApplyGravity()
    {
        if (!isGrounded)
        {
            rb.linearVelocity += Vector3.down * 9.81f * (gravityMultiplier - 1) * Time.fixedDeltaTime;
        }

        if (rb.linearVelocity.y < -30f)
        {
            Vector3 vel = rb.linearVelocity;
            vel.y = -30f;
            rb.linearVelocity = vel;
        }
    }

    void OnDisable()
    {
        obstacleIgnoreUntil = -1f;
        isStepping = false;
        if (rb != null) rb.useGravity = gravityWasOn;
        RefreshObstacleIgnore();
    }

    //=========================================================
    // 工具 / 调试
    //=========================================================

    /// <summary>身体碰撞体：优先根物体上的胶囊，其次最大的那个（避免拿到攻击盒之类的小碰撞体）</summary>
    Collider ResolveBodyCollider()
    {
        if (bodyCollider != null) return bodyCollider;

        CapsuleCollider cap = GetComponent<CapsuleCollider>();
        if (cap != null) return cap;

        Collider[] all = GetComponents<Collider>();
        Collider best = null;
        float bestVolume = -1f;
        for (int i = 0; i < all.Length; i++)
        {
            Collider c = all[i];
            if (c == null || c.isTrigger) continue;
            Vector3 s = c.bounds.size;
            float v = s.x * s.y * s.z;
            if (v > bestVolume) { bestVolume = v; best = c; }
        }
        return best != null ? best : GetComponent<Collider>();
    }

    /// <summary>这个碰撞体是不是角色自己的（自己不算障碍）</summary>
    bool IsMyCollider(Collider c)
    {
        if (c == null) return true;
        Transform t = c.transform;
        return t == transform || t.IsChildOf(transform);
    }

    /// <summary>按住方向键但速度接近 0 → 打印是谁挡的（打开 debugBlocked 才生效）</summary>
    void DebugIfBlocked()
    {
        if (!debugBlocked) return;
        if (moveInput.magnitude < 0.1f) return;
        if (rb == null) return;

        Vector3 v = rb.linearVelocity;
        Vector3 hv = new Vector3(v.x, 0f, v.z);
        if (hv.magnitude > 0.3f) return;              // 还在动，不算卡住
        if (Time.time - lastLogTime < 0.6f) return;   // 别刷屏

        Vector3 dir = GetMoveDirection();
        if (dir == Vector3.zero) return;

        lastLogTime = Time.time;

        Collider body = col != null ? col : ResolveBodyCollider();
        float footY = body != null ? body.bounds.min.y : transform.position.y;

        string msg = "[移动] 卡住了：输入方向=(" + dir.x.ToString("0.00") + "," + dir.z.ToString("0.00") + ")"
                     + "  速度=(" + v.x.ToString("0.00") + "," + v.y.ToString("0.00") + "," + v.z.ToString("0.00") + ")"
                     + "  currentSpeed=" + currentSpeed.ToString("0.00")
                     + "  isGrounded=" + isGrounded;

        if (rb.SweepTest(dir, out RaycastHit hit, 0.25f, QueryTriggerInteraction.Ignore))
        {
            msg += "\n    · 前方 0.25 米被挡住：" + Describe(hit.collider)
                 + "，它的顶面比脚底高 " + (hit.collider.bounds.max.y - footY).ToString("0.00") + " 米"
                 + "（maxStepHeight=" + maxStepHeight + "）";
        }
        else
        {
            msg += "\n    · 前方 0.25 米没扫到障碍";
        }

        msg += "\n    · 和身体重叠的物体：" + OverlapDescription(body);
        msg += "\n    · 脚下：" + GroundDescription(footY);

        Debug.Log(msg);
    }

    string Describe(Collider c)
    {
        if (c == null) return "（空）";
        return c.name + "（层 " + LayerMask.LayerToName(c.gameObject.layer) + "）";
    }

    /// <summary>现在和角色身体重叠的东西（被夹住 / 陷进去时这里会有东西）</summary>
    string OverlapDescription(Collider body)
    {
        if (body == null) return "（没有身体碰撞体）";

        Bounds b = body.bounds;
        Vector3 half = b.extents * 0.85f;
        half.y = Mathf.Max(0.02f, half.y);

        int n = Physics.OverlapBoxNonAlloc(b.center, half, roomOverlapBuffer, transform.rotation,
                                           groundMask, QueryTriggerInteraction.Ignore);
        string s = "";
        int count = 0;
        for (int i = 0; i < n; i++)
        {
            Collider c = roomOverlapBuffer[i];
            if (c == null || IsMyCollider(c)) continue;

            if (count > 0) s += "、";
            s += Describe(c);
            count++;
            if (count >= 5) { s += "…"; break; }
        }
        return count == 0 ? "没有（不是被夹住 / 陷进去）" : s;
    }

    /// <summary>脚下的东西 + 法线（法线 y 小说明是斜坡/陡面）</summary>
    string GroundDescription(float footY)
    {
        Vector3 origin = new Vector3(transform.position.x, footY + 0.1f, transform.position.z);
        if (Physics.Raycast(origin, Vector3.down, out RaycastHit g, 0.35f, groundMask, QueryTriggerInteraction.Ignore))
        {
            return Describe(g.collider) + "，法线 y=" + g.normal.y.ToString("0.00")
                   + (g.normal.y < 0.6f ? "（是斜坡/陡面）" : "（是平地）");
        }
        return "脚底 0.35 米内打不到地面";
    }

    /// <summary>翻越判定的日志（打开 debugStepUp 才生效，0.4 秒最多一条）</summary>
    void StepLog(string msg)
    {
        if (!debugStepUp) return;
        if (Time.time - lastLogTime < 0.4f) return;
        lastLogTime = Time.time;
        Debug.Log("[翻越] " + msg);
    }

    Vector3 GetMoveDirection()
    {
        if (cameraTransform == null)
        {
            return new Vector3(moveInput.x, 0, moveInput.y).normalized;
        }

        Vector3 forward = cameraTransform.forward;
        Vector3 right = cameraTransform.right;
        forward.y = 0f;
        right.y = 0f;
        forward.Normalize();
        right.Normalize();

        return (forward * moveInput.y + right * moveInput.x).normalized;
    }
}
