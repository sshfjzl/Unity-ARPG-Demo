using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 一个角色的特效：奔跑气流 + 普通攻击每一段的刀光 + 重击刀光。
///
/// 挂在哪：挂在**角色自己**身上（和 PlayerModol / CharacterStats 同一个物体），
///         canhong 和 kfk 各挂一个，各自配各自的特效。
///
/// 什么时候自动触发：
///   · 奔跑：SimplePlayerMovement 每帧告诉它「在跑 / 没跑」，跑起来就播、停下就淡出；
///   · 普通攻击：PlayerAttackStates 进入攻击时按 currentCombo（第几段）取对应特效；
///   · 重击：长按左键打出的那一下，取勾了 Heavy 的那条特效。
///
/// 特效怎么算结束：
///   不填 Lifetime 就按特效自己的粒子时长自动算，播完自动销毁，不用你管。
/// </summary>
[DisallowMultipleComponent]
public class CharacterVfx : MonoBehaviour
{
    [Header("奔跑特效（奔跑气流）")]
    [Tooltip("可以拖场景里预先摆好的特效（跟着角色一起开关），也可以拖工程里的特效预制体（运行时自动实例化一份）")]
    public GameObject runEffect;

    [Tooltip("速度超过这个值才算「在跑」。要填在「行走速度」和「奔跑速度」之间：\n" +
             "你现在 SimplePlayerMovement 上是 行走 5 / 奔跑 8~10，所以填 6.5 左右最合适")]
    public float runMinSpeed = 6.5f;

    [Tooltip("勾上 = 只有踩在地面上才显示气流（跳起来就收掉）")]
    public bool runRequireGrounded = true;

    [Header("攻击特效（普通攻击第一段/第二段… 各一条，重击单独一条）")]
    public AttackVfxEntry[] attackEffects = new AttackVfxEntry[0];

    [Header("调试")]
    [Tooltip("打印每次放了哪个特效，方便确认触发时机对不对")]
    public bool logEnabled = true;

    private GameObject runtimeRunEffect;   // runEffect 是预制体时，实例化出来的那份
    private bool runActive;
    private float runStopTimer;
    private float runStopDelay;

    //=========================================================
    // 奔跑特效
    //=========================================================

    /// <summary>SimplePlayerMovement 每帧告诉它现在是跑还是没跑</summary>
    public void SetRunning(bool running)
    {
        if (running == runActive) return;
        runActive = running;

        GameObject fx = GetRunEffect();
        if (fx == null) return;

        if (running)
        {
            runStopTimer = 0f;
            fx.SetActive(true);
            PlayAll(fx, true);
        }
        else
        {
            // 停下时先「停止发射」，让已经在飞的粒子自然消散，再关掉物体
            runStopDelay = StopAll(fx) + 0.05f;
            runStopTimer = runStopDelay;
        }
    }

    private GameObject GetRunEffect()
    {
        if (runEffect == null) return null;

        // 场景里的实体（一般是你预先摆在角色下面的子物体）：直接开关
        if (runEffect.scene.IsValid()) return runEffect;

        // 工程里的预制体：运行时实例化一份，挂在角色下面，之后一直复用
        if (runtimeRunEffect == null)
        {
            runtimeRunEffect = Instantiate(runEffect, transform);
            runtimeRunEffect.name = runEffect.name + "(运行时)";
            runtimeRunEffect.transform.localPosition = Vector3.zero;
            runtimeRunEffect.transform.localRotation = Quaternion.identity;
            runtimeRunEffect.SetActive(false);
        }
        return runtimeRunEffect;
    }

    void Update()
    {
        // 调试用：勾了 Log Enabled 后，按 H 手动放一次重击特效。
        // 用来把「重击没触发」和「特效没配上」两件事分开验证 —— 按 H 有特效就说明配置没问题。
        if (logEnabled)
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.hKey.wasPressedThisFrame)
            {
                Debug.Log("[特效] 手动测试（H 键）：放一次重击特效");
                PlayAttackEffect(0, true);
            }
        }

        if (runStopTimer <= 0f) return;

        runStopTimer -= Time.deltaTime;
        if (runStopTimer > 0f) return;

        GameObject fx = GetRunEffect();
        if (fx != null && !runActive) fx.SetActive(false);
    }

    void Start()
    {
        LogConfigTable();
    }

    /// <summary>
    /// 把配置表打出来：第几段 → 哪个特效文件。
    /// 一眼就能看出「前三段是不是都配成了同一个特效预制体」。
    /// </summary>
    private void LogConfigTable()
    {
        string s = "[特效] " + gameObject.name + " 配置：奔跑气流 = "
                   + (runEffect != null ? runEffect.name : "（没填）");

        if (attackEffects == null || attackEffects.Length == 0)
        {
            s += "\n    攻击特效：一条都没配（Attack Effects 是空的）"
                 + "\n    （每次攻击的详细日志：勾上 Log Enabled）";
            Debug.Log(s);
            return;
        }

        for (int i = 0; i < attackEffects.Length; i++)
        {
            AttackVfxEntry e = attackEffects[i];
            if (e == null) { s += "\n    [" + i + "] （空条目）"; continue; }

            bool badPoint = e.spawnPoint != null && !IsInScene(e.spawnPoint);

            s += "\n    [" + i + "] " + (e.heavy ? "重击" : ("第 " + e.combo + " 段"))
                 + "  →  " + (e.effect != null ? e.effect.name : "★没填 Effect★")
                 + "   延迟 " + e.delay + "s"
                 + "   生成点 " + (e.spawnPoint != null ? e.spawnPoint.name : "角色自身")
                 + (badPoint ? "★这个生成点不是场景物体，会自动改用角色自身★" : "")
                 + (e.follow ? "（跟随）" : "");
        }

        s += "\n    （每次攻击的详细日志：勾上 Log Enabled）";

        Debug.Log(s);
    }

    //=========================================================
    // 攻击特效
    //=========================================================

    /// <summary>
    /// 放一次攻击特效。
    /// </summary>
    /// <param name="combo">普通攻击第几段（1 = 第一击）；重击传什么都行，会按 heavy 找</param>
    /// <param name="heavy">true = 重击</param>
    public void PlayAttackEffect(int combo, bool heavy)
    {
        int index = -1;
        AttackVfxEntry entry = FindEntry(combo, heavy, out index);

        if (entry == null)
        {
            // 这条不靠 Log Enabled —— 配错了就该在 Console 里喊出来
            Debug.LogWarning("[特效] " + gameObject.name + " 第 " + combo + " 段"
                             + (heavy ? "（重击）" : "")
                             + " 没有找到对应的配置 —— 检查 Attack Effects 里有没有"
                             + (heavy ? "勾了 Heavy 的条目" : ("Combo = " + combo + " 的条目")));
            return;
        }

        if (entry.effect == null)
        {
            if (logEnabled)
                Debug.LogWarning("[特效] 配置[" + index + "]「" + entry.name + "」没填 Effect（特效预制体）");
            return;
        }

        Transform point = ResolveSpawnPoint(entry);

        if (logEnabled)
            Debug.Log("[特效] " + gameObject.name + " 放 第 " + combo + " 段"
                      + (heavy ? "（重击）" : "")
                      + " → 配置[" + index + "]「" + entry.name + "」"
                      + "，生成点=" + (point == transform ? "角色自身" : point.name));

        if (entry.delay > 0f) StartCoroutine(SpawnDelayed(entry, point));
        else Spawn(entry, point);
    }

    private IEnumerator SpawnDelayed(AttackVfxEntry entry, Transform point)
    {
        yield return new WaitForSeconds(entry.delay);

        // 等的时候可能换人了 / 角色没了
        if (this == null || !gameObject.activeInHierarchy) yield break;
        Spawn(entry, point);
    }

    private void Spawn(AttackVfxEntry entry, Transform point)
    {
        if (entry == null || entry.effect == null) return;
        if (point == null) point = transform;

        // 位置：生成点（骨骼或角色）的位置
        Vector3 pos = point.position;

        // 朝向：默认用「角色自己的朝向」，特效才会和模型朝向一致。
        // ⚠ 之前用的是生成点（骨骼）的朝向 —— 骨骼的朝向往往是歪的，
        //    所以才会出现「特效的面和模型不一样」。
        Quaternion rot = (entry.useSpawnPointRotation && point != transform)
            ? point.rotation
            : transform.rotation;
        rot *= Quaternion.Euler(entry.rotationOffset);

        GameObject fx;

        // 能不能挂到生成点下面（跟着骨骼动）：
        // 生成点必须是**场景里的**物体。从 Project 窗口拖的预制体内部骨骼不能当父物体，
        // Unity 会报 "Setting the parent of a transform which resides in a Prefab Asset ..."
        bool canFollow = entry.follow && IsInScene(point);

        if (canFollow)
        {
            // 用「带父物体」的重载生成，全程不调 SetParent
            fx = Instantiate(entry.effect, point, false);
            fx.transform.position = pos;
            fx.transform.rotation = rot;
        }
        else
        {
            if (entry.follow && logEnabled)
            {
                Debug.LogWarning("[特效] 生成点「" + point.name + "」不在场景里（大概是从 Project 窗口拖的预制体内部骨骼），"
                                 + "这次按世界坐标生成、不跟随。把 Spawn Point 换成 Hierarchy 里角色自己的骨骼就好了。");
            }
            fx = Instantiate(entry.effect, pos, rot);
        }

        float life = (entry.lifetime > 0f) ? entry.lifetime : GetEffectDuration(fx);
        Destroy(fx, life);

        if (logEnabled)
            Debug.Log("[特效] 「" + entry.name + "」生成完成， " + life.ToString("0.0") + " 秒后销毁"
                      + (canFollow ? "（跟随 " + point.name + "）" : ""));
    }

    /// <summary>按段数 / 重击找配置</summary>
    private AttackVfxEntry FindEntry(int combo, bool heavy, out int index)
    {
        index = -1;
        if (attackEffects == null) return null;

        // 连击第 4 下时 PlayerModol 会把段数算成 0，这里按「第一段」处理
        if (combo <= 0) combo = 1;

        for (int i = 0; i < attackEffects.Length; i++)
        {
            AttackVfxEntry e = attackEffects[i];
            if (e == null) continue;
            if (e.heavy != heavy) continue;
            if (!heavy && e.combo != combo) continue;

            index = i;
            return e;
        }
        return null;
    }

    /// <summary>
    /// 解析生成点。必须是**场景里**的物体。
    ///
    /// 如果你是从 Project 窗口展开预制体、把里面的骨骼拖进 Spawn Point 的，
    /// 那根骨骼属于「预制体资产」，它的坐标不在场景里 ——
    /// 用它生成特效会跑到地图外面（看起来就像「重击没亮特效」），
    /// 而且挂父物体时 Unity 还会报 Prefab Asset 的错。
    ///
    /// 所以这种情况一律忽略它、改成从角色自身生成，并在 Console 里提示一句。
    /// </summary>
    private Transform ResolveSpawnPoint(AttackVfxEntry entry)
    {
        if (entry == null || entry.spawnPoint == null) return transform;

        if (!IsInScene(entry.spawnPoint))
        {
            Debug.LogWarning("[特效] 「" + entry.name + "」的 Spawn Point（" + entry.spawnPoint.name
                             + "）不是场景里的物体，多半是从 Project 窗口展开预制体拖出来的骨骼。\n"
                             + "         已经自动改成「从角色自身生成」；想从刀/手上出，"
                             + "请在 Hierarchy 里展开角色，把里面那根骨骼拖进 Spawn Point。");
            return transform;
        }
        return entry.spawnPoint;
    }

    /// <summary>
    /// 这个 Transform 是不是「场景里的」物体。
    /// 从 Project 窗口展开预制体拖出来的骨骼属于预制体资产，不算场景物体 ——
    /// 用它会生成到地图外面，还会触发 Unity 的 Prefab Asset 报错。
    /// </summary>
    public static bool IsInScene(Transform t)
    {
        if (t == null) return false;

#if UNITY_EDITOR
        // 编辑器里最准：直接问 Unity 它是不是某个预制体资产的一部分
        if (UnityEditor.PrefabUtility.IsPartOfPrefabAsset(t)) return false;
#endif
        Transform root = t.root;
        if (root == null) return false;

        UnityEngine.SceneManagement.Scene s = root.gameObject.scene;
        return s.IsValid() && s.isLoaded;
    }

    /// <summary>特效里没有 Fill Lifetime 时，按粒子时长自动算一个销毁时间</summary>
    private static float GetEffectDuration(GameObject fx)
    {
        float max = 0f;

        ParticleSystem[] systems = fx.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            ParticleSystem.MainModule main = systems[i].main;
            float life = main.duration + main.startLifetime.constantMax;
            if (life > max) max = life;
        }

        // 拖尾 / 光线之类的没有粒子系统，给个兜底
        return (max > 0.05f) ? max : 3f;
    }

    //=========================================================
    // 粒子开关小工具
    //=========================================================

    private static void PlayAll(GameObject fx, bool clear)
    {
        ParticleSystem[] systems = fx.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            if (clear) systems[i].Clear(true);
            systems[i].Play(true);
        }
    }

    /// <summary>停止发射并返回「最长的粒子还要飞多久」</summary>
    private static float StopAll(GameObject fx)
    {
        float wait = 0f;

        ParticleSystem[] systems = fx.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            ParticleSystem.MainModule main = systems[i].main;
            float life = main.startLifetime.constantMax;
            if (life > wait) wait = life;

            systems[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
        return wait;
    }
}

/// <summary>一条攻击特效配置</summary>
[System.Serializable]
public class AttackVfxEntry
{
    [Tooltip("备注，方便自己在 Inspector 里看")]
    public string name = "普攻第一段";

    [Tooltip("第几段普通攻击（1 = 第一击，2 = 第二击，3 = 第三击）")]
    public int combo = 1;

    [Tooltip("勾上 = 这是重击用的那条（忽略上面的段数）")]
    public bool heavy;

    [Tooltip("特效预制体")]
    public GameObject effect;

    [Tooltip("生成位置：留空 = 角色自身；想从刀上出就拖一根手/武器的骨骼进来")]
    public Transform spawnPoint;

    [Tooltip("朝向：默认用「角色的朝向」（这样特效和模型朝向一致）。\n" +
             "勾上 = 改用生成点（骨骼）自己的朝向")]
    public bool useSpawnPointRotation = false;

    [Tooltip("朝向补偿（角度）。特效面朝的方向不对时，改这里的 Y（或 X/Z）来纠正，例如 0 / 90 / 180 / -90")]
    public Vector3 rotationOffset = Vector3.zero;

    [Tooltip("延迟多少秒才放（用来对准挥砍的那一下；配合下面的日志自己试）")]
    public float delay;

    [Tooltip("生成后是否跟着角色 / 骨骼动")]
    public bool follow = true;

    [Tooltip("多久后销毁：0 = 按特效自己的粒子时长自动算")]
    public float lifetime;
}
