using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>敌人刷新记录（存档用）</summary>
[Serializable]
public class EnemyRespawnRecord
{
    public string id;                 // 敌人唯一 id
    public string nextRespawnTime;    // 下一次刷新的真实时间 yyyy-MM-dd HH:mm:ss
}

/// <summary>
/// 敌人刷新管理器（运行时自动创建，常驻，不用手动挂）。
///
/// 规则：
///   1) 敌人被击杀后不会销毁，而是隐藏起来等刷新；
///   2) 到「下一个刷新点」（默认每天凌晨 5 点，用电脑真实时间判断）自动复活；
///   3) 按 F1（或点你挂的刷新按钮）可以立即刷新所有敌人，
///      刷新后再次击杀会重新按“下一个刷新点”计时，所以不影响第二天照常刷新。
///
/// 刷新时间会被存档记住，重启游戏也不会提前复活。
///
/// ★ 想改刷新时间 / 改按键：
///   本脚本默认是运行时自动创建的（那种改不了 Inspector）。
///   要调参数就在 Game 场景里手动建一个空物体 → Add Component → EnemyRespawnManager，
///   然后改 Respawn Hour（默认 5 点）、Force Refresh Key（默认 F1）即可；
///   场景里已经有它时，自动创建的那个会自己让路，不会出现两个。
/// </summary>
public class EnemyRespawnManager : MonoBehaviour
{
    private static EnemyRespawnManager instance;

    /// <summary>单例：任何地方访问都会自动创建</summary>
    public static EnemyRespawnManager Instance
    {
        get
        {
            if (instance == null)
            {
                GameObject go = new GameObject("EnemyRespawnManager(自动创建)");
                instance = go.AddComponent<EnemyRespawnManager>();
            }
            return instance;
        }
    }

    [Header("每天几点刷新（真实时间，默认凌晨 5 点）")]
    [Range(0, 23)] public int respawnHour = 5;
    [Range(0, 59)] public int respawnMinute = 0;

    [Header("多久检查一次是否到刷新时间（秒）")]
    public float checkInterval = 10f;

    [Header("按键：F1 立即刷新所有敌人")]
    public bool enableForceRefreshKey = true;
    public Key forceRefreshKey = Key.F1;

    [Header("可选的刷新按钮（点一下 = 按 F1）")]
    public Button forceRefreshButton;

    [Header("日志")]
    public bool logEnabled = true;

    /// <summary>敌人 id → 下一次刷新的真实时间</summary>
    private readonly Dictionary<string, DateTime> nextRespawn = new Dictionary<string, DateTime>();
    private readonly List<EnemyBase> registered = new List<EnemyBase>();
    private float checkTimer;

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        DontDestroyOnLoad(gameObject);

        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;

        if (forceRefreshButton != null)
        {
            forceRefreshButton.onClick.RemoveListener(ForceRefreshAll);
            forceRefreshButton.onClick.AddListener(ForceRefreshAll);
        }
    }

    void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (instance == this) instance = null;
    }

    void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null && enableForceRefreshKey && kb[forceRefreshKey].wasPressedThisFrame)
        {
            ForceRefreshAll();
        }

        // 用 unscaledDeltaTime：菜单暂停（timeScale = 0）时也照样检查刷新
        checkTimer += Time.unscaledDeltaTime;
        if (checkTimer >= checkInterval)
        {
            checkTimer = 0f;
            Evaluate();
        }
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // ⚠ 千万不能在这里 Clear()：
        //   sceneLoaded 是在场景里所有 Awake 之后才触发的，
        //   而敌人是在自己的 Awake 里就注册好的 —— Clear 会把它们全清掉，
        //   结果就是按 F1 显示“复活了 0 个敌人”。
        // 这里只清掉已经不存在的对象（上一个场景销毁掉的那些），刷新记录要保留。
        registered.RemoveAll(e => e == null);
    }

    //=========================================================
    // 对外接口
    //=========================================================

    /// <summary>敌人 Awake 时注册进来</summary>
    public void Register(EnemyBase enemy)
    {
        if (enemy == null || registered.Contains(enemy)) return;
        registered.Add(enemy);

        string id = enemy.Id;
        if (string.IsNullOrEmpty(id)) return;

        if (nextRespawn.TryGetValue(id, out DateTime t))
        {
            if (DateTime.Now < t)
            {
                // 存档里记着这个敌人还没到刷新时间 → 进场景就先藏起来
                enemy.HideByRespawn();
                if (logEnabled)
                    Debug.Log("[敌人刷新] " + id + " 还没到刷新时间（" + t.ToString("MM-dd HH:mm") + "），先保持隐藏");
            }
            else
            {
                nextRespawn.Remove(id);   // 已经过点了，正常出现
            }
        }
    }

    /// <summary>敌人被击杀时调用：记录刷新时间</summary>
    public void OnEnemyKilled(EnemyBase enemy)
    {
        if (enemy == null) return;

        DateTime t = NextRespawnTime();
        nextRespawn[enemy.Id] = t;

        if (logEnabled)
            Debug.Log("[敌人刷新] " + enemy.Id + " 已被击杀，将于 "
                      + t.ToString("yyyy-MM-dd HH:mm:ss") + "（下一个 "
                      + respawnHour.ToString("00") + ":" + respawnMinute.ToString("00") + "）刷新");
    }

    /// <summary>按 F1 / 按钮：立即刷新所有敌人（不影响第二天到点自动刷新）</summary>
    public void ForceRefreshAll()
    {
        int count = 0;
        for (int i = registered.Count - 1; i >= 0; i--)
        {
            EnemyBase e = registered[i];
            if (e == null) { registered.RemoveAt(i); continue; }

            nextRespawn.Remove(e.Id);   // 清掉记录 → 这次直接复活，之后再击杀会重新算刷新点
            e.RespawnByManager();
            count++;
        }

        if (logEnabled)
            Debug.Log("[敌人刷新] 手动刷新：复活了 " + count + " 个敌人（第二天到点仍会自动刷新）");
    }

    //=========================================================
    // 存档
    //=========================================================

    /// <summary>
    /// 清空所有刷新记录（删档用）：记录清掉后，敌人下次进场景都是“还活着”的状态。
    /// 当前场景里正被隐藏的敌人也会立刻放出来。
    /// </summary>
    public void ClearRecords()
    {
        nextRespawn.Clear();

        for (int i = registered.Count - 1; i >= 0; i--)
        {
            EnemyBase e = registered[i];
            if (e == null) { registered.RemoveAt(i); continue; }
            if (e.IsHiddenByRespawn) e.RespawnByManager();
        }

        if (logEnabled) Debug.Log("[敌人刷新] 刷新记录已清空（敌人恢复为未击杀状态）");
    }

    public List<EnemyRespawnRecord> ExportRecords()
    {
        List<EnemyRespawnRecord> list = new List<EnemyRespawnRecord>();
        foreach (KeyValuePair<string, DateTime> kv in nextRespawn)
        {
            list.Add(new EnemyRespawnRecord
            {
                id = kv.Key,
                nextRespawnTime = kv.Value.ToString("yyyy-MM-dd HH:mm:ss")
            });
        }
        return list;
    }

    public void ImportRecords(List<EnemyRespawnRecord> records)
    {
        nextRespawn.Clear();
        if (records != null)
        {
            for (int i = 0; i < records.Count; i++)
            {
                EnemyRespawnRecord r = records[i];
                if (r == null || string.IsNullOrEmpty(r.id)) continue;

                if (DateTime.TryParse(r.nextRespawnTime, out DateTime t)) nextRespawn[r.id] = t;
            }
        }

        Evaluate();   // 读完档立刻判断：该藏的藏，该复活的复活
    }

    //=========================================================
    // 内部
    //=========================================================

    private void Evaluate()
    {
        DateTime now = DateTime.Now;

        for (int i = registered.Count - 1; i >= 0; i--)
        {
            EnemyBase e = registered[i];
            if (e == null) { registered.RemoveAt(i); continue; }

            if (!nextRespawn.TryGetValue(e.Id, out DateTime t)) continue;   // 没有记录 = 该活着

            if (now >= t)
            {
                nextRespawn.Remove(e.Id);
                e.RespawnByManager();
                if (logEnabled) Debug.Log("[敌人刷新] " + e.Id + " 到刷新时间了，已复活");
            }
            else if (!e.IsHiddenByRespawn)
            {
                e.HideByRespawn();   // 读档后还没到时间的，补一次隐藏
            }
        }
    }

    /// <summary>下一个刷新点：还没到今天这个点就是今天，否则明天（例如晚上打死 → 第二天凌晨 5 点）</summary>
    private DateTime NextRespawnTime()
    {
        DateTime now = DateTime.Now;
        DateTime today = now.Date.AddHours(respawnHour).AddMinutes(respawnMinute);
        return now < today ? today : today.AddDays(1);
    }
}
