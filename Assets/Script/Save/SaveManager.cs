using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>单个角色的存档数据（按物体名匹配，跟顺序无关）</summary>
[Serializable]
public class CharacterSaveData
{
    public string name;
    public float currentHp;
    public bool isDead;
    public int[] equipped;   // 4 个装备部位穿的东西：存的是背包里那一件的 uid（-1 = 空）

    // 属性快照（给“没有角色实例的场景”展示用，比如 GameStart）
    public float normalDamage;
    public float heavyDamage;
    public float maxHp;
    public int bonusAtk;
    public int bonusDefense;
    public int bonusMaxHp;

    // 基础（未加装备）的防御 / 暴击
    public float baseDefense;
    public float baseCrit;
    public float baseCritDamage;

    // 最终值（面板直接显示；由 RecalcSaveBonuses 用和游戏里一样的公式算出来）
    public float totalAttack, totalHeavy, totalMaxHp, totalDefense, totalCrit, totalCritDamage;
}

/// <summary>存档内容</summary>
[Serializable]
public class SaveData
{
    /// <summary>
    /// 存档格式版本。
    ///   1 或没有 = 老存档：equipped 里存的是 itemid（同 id 的装备分不开）
    ///   2        = equipped 里存的是 uid（每一件装备都是独立的）
    /// </summary>
    public int version;

    public string saveTime;
    public string sceneName;
    public string currentCharacter;
    public bool hasPlayerPos;
    public float px, py, pz;
    public List<CharacterSaveData> characters = new List<CharacterSaveData>();
    public List<BagItem> bagItems = new List<BagItem>();
    public List<EnemyRespawnRecord> enemies = new List<EnemyRespawnRecord>();
}

/// <summary>
/// 存档管理器：运行时自动创建（不用手动挂到场景里），并用 DontDestroyOnLoad 常驻。
///
/// 存什么：背包物品 + 每个角色血量/死亡状态 + 当前登场角色 + 玩家位置
/// 什么时候存：退出游戏 / 切到后台 / 每次背包有变化（捡到东西）各存一次
/// 什么时候读：进入 gameScenes 里列出的场景（默认 Game）时自动读档
/// 调试热键：F6 存档、F7 读档、F8 删档（不要就把 enableHotkeys 取消勾选）
/// </summary>
public class SaveManager : MonoBehaviour
{
    public static SaveManager Instance;

    /// <summary>当前存档格式版本（见 SaveData.version 的说明）</summary>
    public const int CurrentVersion = 2;

    [Header("哪些场景进入时自动读档（填场景文件名，例如 Game）")]
    public string[] gameScenes = new string[] { "Game" };

    [Header("读档时是否恢复玩家位置")]
    public bool restorePosition = true;

    [Header("调试热键：F6 存档 / F7 读档 / F8 删档")]
    public bool enableHotkeys = true;

    [Header("自动保存")]
    [Tooltip("每隔多少秒自动保存一次（0 = 关闭）。只在上面 gameScenes 里列出的场景生效")]
    public float autoSaveInterval = 30f;

    [Tooltip("日志开关")]
    public bool logEnabled = true;

    /// <summary>读档过程中为 true：期间不要写档，避免把刚读出来的数据又覆盖掉</summary>
    public bool IsBusy { get; private set; }

    /// <summary>最近一次读 / 写的存档内容（GameStart 这种没有角色的场景里用来展示角色信息）</summary>
    public SaveData CachedData { get; private set; }

    public string SavePath
    {
        get { return Path.Combine(Application.persistentDataPath, "save.json"); }
    }

    //=========================================================
    // 生命周期
    //=========================================================

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBoot()
    {
        if (Instance != null) return;

        GameObject go = new GameObject("SaveManager(自动创建)");
        go.AddComponent<SaveManager>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        Debug.Log("[存档] 存档文件：" + SavePath + "（" + (File.Exists(SavePath) ? "已存在" : "还没有") + "）");

        // 第一个场景是直接启动运行时，AfterSceneLoad 里已经建好自己了，这里补一次读档判断
        if (IsGameScene(SceneManager.GetActiveScene().name))
            StartCoroutine(LoadNextFrame(false));
    }

    void Update()
    {
        // 定期自动保存：放在最前面，不受快捷键开关影响。
        // 防止“退出时没能存上”（比如直接关掉游戏窗口、编辑器强制停止）。
        if (autoSaveInterval > 0f)
        {
            autoSaveTimer += Time.unscaledDeltaTime;
            if (autoSaveTimer >= autoSaveInterval)
            {
                autoSaveTimer = 0f;
                if (IsGameScene(SceneManager.GetActiveScene().name)) SaveGame();
            }
        }

        if (!enableHotkeys) return;
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (kb.f6Key.wasPressedThisFrame) SaveGame(true);
        if (kb.f7Key.wasPressedThisFrame) StartCoroutine(LoadNextFrame(true));
        if (kb.f8Key.wasPressedThisFrame) DeleteSave();
    }

    private float autoSaveTimer;

    void OnApplicationQuit() { SaveGame(); }
    void OnApplicationPause(bool pause) { if (pause) SaveGame(); }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (IsGameScene(scene.name))
            StartCoroutine(LoadNextFrame(false));
    }

    //=========================================================
    // 存 / 读 / 删
    //=========================================================

    /// <summary>保存当前进度</summary>
    public void SaveGame(bool log = false)
    {
        if (IsBusy) return;

        try
        {
            SaveData data = CollectData();
            string sceneName = SceneManager.GetActiveScene().name;

            // 不在游戏场景里退出（例如在主菜单退出）时，角色数据是取不到的，
            // 这种情况沿用上一次存下来的角色数据，别把它冲掉。
            if (!IsGameScene(sceneName))
            {
                SaveData old = ReadSaveFile();
                if (old != null)
                {
                    data.characters = old.characters;
                    data.currentCharacter = old.currentCharacter;
                    data.hasPlayerPos = old.hasPlayerPos;
                    data.px = old.px; data.py = old.py; data.pz = old.pz;
                    data.enemies = old.enemies;
                    data.sceneName = old.sceneName;

                    // 在主菜单里存盘时，内存里的背包可能是空的（根本没加载过），
                    // 这种情况下别拿空背包把存档里原来的东西冲掉。
                    if ((data.bagItems == null || data.bagItems.Count == 0)
                        && old.bagItems != null && old.bagItems.Count > 0)
                    {
                        data.bagItems = old.bagItems;
                    }
                }
            }

            data.version = CurrentVersion;
            SanitizeCharacters(data);   // 写文件前统一清掉 _Preview 之类的脏数据
            File.WriteAllText(SavePath, JsonConvert.SerializeObject(data, Formatting.Indented));
            CachedData = data;
            if (log || logEnabled) Debug.Log("[存档] 已保存：" + SavePath + "\n    " + Describe(data));
        }
        catch (Exception e)
        {
            Debug.LogError("[存档] 保存失败：" + e.Message);
        }
    }

    /// <summary>读档并应用到当前场景</summary>
    public void LoadGame(bool log = false)
    {
        SaveData data = ReadSaveFile();
        CachedData = data;
        if (data == null)
        {
            if (log) Debug.Log("[存档] 没有找到存档文件，按新游戏开始：" + SavePath);
            return;
        }

        ApplyData(data);
        if (log || logEnabled)
            Debug.Log("[存档] 已读取存档（保存时间：" + data.saveTime + "）\n    " + Describe(data));
    }

    /// <summary>
    /// 只读存档文件并把结果缓存下来（不应用到当前场景）。
    /// 用在“当前场景没有角色实例”的地方（比如 GameStart）展示角色信息。
    /// </summary>
    public SaveData ReadSaveDataFromFile()
    {
        CachedData = ReadSaveFile();
        return CachedData;
    }

    /// <summary>把缓存里的存档写回文件（角色面板在没有角色的场景里改装备后调用）</summary>
    public void SaveCachedData()
    {
        if (CachedData == null) return;

        try
        {
            File.WriteAllText(SavePath, JsonConvert.SerializeObject(CachedData, Formatting.Indented));
            if (logEnabled) Debug.Log("[存档] 已保存（来自角色面板）");
        }
        catch (Exception e)
        {
            Debug.LogError("[存档] 保存失败：" + e.Message);
        }
    }

    /// <summary>删除存档（也会清空当前内存里的背包数据）</summary>
    public void DeleteSave()
    {
        try
        {
            BagModel.Instance.Clear();                              // 先清内存数据（会写一次档）
            if (File.Exists(SavePath)) File.Delete(SavePath);       // 再把文件删掉，这样下次就是全新进度
            Debug.Log("[存档] 存档已删除，下次进入游戏就是全新进度：" + SavePath);
        }
        catch (Exception e)
        {
            Debug.LogError("[存档] 删除失败：" + e.Message);
        }
    }

    //=========================================================
    // 内部实现
    //=========================================================

    private IEnumerator LoadNextFrame(bool log)
    {
        if (loadScheduled) yield break;   // 同一个场景只安排一次读档
        loadScheduled = true;

        // 等一帧：确保 GameManager.Start（读 bag.json）、PlayerSwitchManager.Start（激活角色）都跑完
        yield return null;

        loadScheduled = false;
        LoadGame(log);
    }

    private bool loadScheduled;

    private SaveData CollectData()
    {
        SaveData data = new SaveData();
        data.saveTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        data.sceneName = SceneManager.GetActiveScene().name;
        data.bagItems = BagModel.Instance.ToSaveList();
        data.enemies = EnemyRespawnManager.Instance.ExportRecords();   // 敌人的下次刷新时间

        CharacterStats[] stats = FindObjectsByType<CharacterStats>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (CharacterStats cs in stats)
        {
            if (cs == null) continue;

            // 跳过角色面板里的“展示用克隆”（名字带 _Preview），它不是真正的角色
            if (cs.gameObject.name.EndsWith("_Preview")) continue;

            CharacterEquipment eq = cs.GetComponent<CharacterEquipment>();
            data.characters.Add(new CharacterSaveData
            {
                name = cs.gameObject.name,
                currentHp = cs.currentHp,
                isDead = cs.isDead,
                equipped = (eq != null) ? eq.equipped : null,
                normalDamage = cs.normalDamage,
                heavyDamage = cs.heavyDamage,
                maxHp = cs.maxHp,
                bonusAtk = cs.BonusAtk,
                bonusDefense = cs.BonusDefense,
                bonusMaxHp = cs.BonusMaxHp,

                baseDefense = cs.defense,
                baseCrit = cs.crit,
                baseCritDamage = cs.critdamage,
                totalAttack = cs.TotalNormalDamage,
                totalHeavy = cs.TotalHeavyDamage,
                totalMaxHp = cs.TotalMaxHp,
                totalDefense = cs.TotalDefense,
                totalCrit = cs.TotalCrit,
                totalCritDamage = cs.TotalCritDamage
            });
        }

        PlayerSwitchManager psm = FindAnyObjectByType<PlayerSwitchManager>();
        if (psm != null)
        {
            PlayerModol cur = (psm.currentIndex >= 0 && psm.currentIndex < psm.slots.Count)
                ? psm.slots[psm.currentIndex] : null;
            if (cur != null)
            {
                data.currentCharacter = cur.gameObject.name;
                data.hasPlayerPos = true;
                data.px = cur.transform.position.x;
                data.py = cur.transform.position.y;
                data.pz = cur.transform.position.z;
            }
        }
        return data;
    }

    private void ApplyData(SaveData data)
    {
        IsBusy = true;   // 期间禁止写档
        try
        {
            // 1) 背包
            BagModel.Instance.LoadFrom(data.bagItems);

            // 1.5) 老存档迁移：equipped 里以前存的是 itemid，现在换成背包里那一件的 uid
            if (data.version < CurrentVersion) MigrateLegacyEquipped(data);

            // 2) 敌人刷新时间（还没到刷新时间的敌人，读档后会保持隐藏）
            EnemyRespawnManager.Instance.ImportRecords(data.enemies);

            // 3) 各角色血量 / 死亡状态
            CharacterStats[] stats = FindObjectsByType<CharacterStats>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (CharacterStats cs in stats)
            {
                if (cs == null) continue;
                CharacterSaveData cd = data.characters.Find(x => x != null && x.name == cs.gameObject.name);
                if (cd == null) continue;

                // 先恢复装备（算好加成），再用“装备后的血量上限”clamp 血量
                CharacterEquipment eq = cs.GetComponent<CharacterEquipment>();
                if (eq != null && cd.equipped != null) eq.equipped = cd.equipped;
                cs.RefreshEquipmentBonus();

                cs.currentHp = Mathf.Clamp(cd.currentHp, 0f, cs.TotalMaxHp);
                cs.isDead = cd.isDead;
            }

            // 4) 当前角色 + 位置
            PlayerSwitchManager psm = FindAnyObjectByType<PlayerSwitchManager>();
            if (psm != null)
            {
                int index = psm.slots.FindIndex(x => x != null && x.gameObject.name == data.currentCharacter);
                if (index >= 0 && index != psm.currentIndex) psm.SwitchTo(index);

                if (restorePosition && data.hasPlayerPos)
                {
                    PlayerModol cur = (psm.currentIndex >= 0 && psm.currentIndex < psm.slots.Count)
                        ? psm.slots[psm.currentIndex] : null;
                    if (cur != null)
                    {
                        cur.transform.position = new Vector3(data.px, data.py, data.pz);
                        Physics.SyncTransforms();   // 位置立刻同步给碰撞体，避免被地面检测/物理拉回去
                        if (logEnabled)
                            Debug.Log("[存档] 已把 " + cur.name + " 放回存档位置 ("
                                      + data.px.ToString("F1") + ", " + data.py.ToString("F1") + ", " + data.pz.ToString("F1") + ")");
                    }
                }
            }
        }
        catch (Exception e)
        {
            Debug.LogError("[存档] 读档失败：" + e.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// 老存档迁移：以前 equipped 里存的是 itemid，现在换成「背包里那一件的 uid」。
    /// 必须在背包读进来之后调用 —— 要按 itemid 去背包里挑一件具体的东西出来。
    /// </summary>
    private void MigrateLegacyEquipped(SaveData data)
    {
        if (data == null) return;

        List<CharacterSaveData> list = data.characters;
        if (list == null || list.Count == 0)
        {
            data.version = CurrentVersion;
            return;
        }

        // 1) 先把已经是 uid 的收起来，别人不能再分到同一件
        HashSet<int> used = new HashSet<int>();
        for (int i = 0; i < list.Count; i++)
        {
            CharacterSaveData c = list[i];
            if (c == null || c.equipped == null) continue;

            for (int k = 0; k < c.equipped.Length; k++)
                if (c.equipped[k] >= BagModel.UidBase) used.Add(c.equipped[k]);
        }

        // 2) 还是 itemid 的，换成一件没被占用的具体装备
        int migrated = 0, lost = 0;
        for (int i = 0; i < list.Count; i++)
        {
            CharacterSaveData c = list[i];
            if (c == null || c.equipped == null) continue;

            for (int k = 0; k < c.equipped.Length; k++)
            {
                int stored = c.equipped[k];
                if (stored < 0) continue;
                if (stored >= BagModel.UidBase) continue;      // 已经是 uid

                int uid = BagModel.FindFreeUidByItemId(stored, used);
                c.equipped[k] = uid;

                if (uid >= 0) { used.Add(uid); migrated++; }
                else lost++;
            }
        }

        data.version = CurrentVersion;

        if (logEnabled)
            Debug.Log("[存档] 老存档装备记录已换成 uid（迁移 " + migrated + " 件"
                      + (lost > 0 ? "；有 " + lost + " 件在背包里找不到，已清空" : "") + "）");
    }

    /// <summary>
    /// 角色面板（比如 GameStart 这种没有角色实例的场景）打开前调用：
    /// 把存档里的背包读进内存 —— 面板要靠它把 uid 换成 itemid 才能显示名字 / 算属性；
    /// 顺便做一次老存档迁移。
    /// </summary>
    public void PrepareForPanel(SaveData data)
    {
        if (data == null) return;

        if (BagModel.Instance.Items.Count == 0 && data.bagItems != null && data.bagItems.Count > 0)
            BagModel.Instance.LoadFrom(data.bagItems);

        if (data.version < CurrentVersion) MigrateLegacyEquipped(data);
    }

    /// <summary>
    /// 主菜单（GameStart）用它来让背包和 Game 场景表现一致。
    ///
    /// Game 场景是靠 ApplyData() 把存档里的背包读进内存的，主菜单不会自动读档，
    /// 所以在菜单里直接打开背包会是一个空包。这里补上这一次读取。
    ///
    /// 只在**内存里的背包是空的时候**才读 —— 万一玩家刚在 Game 里捡了东西、数据还在内存里，
    /// 不会被存档文件覆盖掉。
    /// </summary>
    public void LoadBagIfEmptyFromSave()
    {
        // 游戏场景（Game）本来就会在读档流程里把背包填好，这里不用插手
        if (IsGameScene(SceneManager.GetActiveScene().name)) return;

        if (BagModel.Instance.Items.Count > 0) return;      // 内存里已经有背包数据了，别动它

        SaveData data = CachedData;
        if (data == null) data = ReadSaveDataFromFile();
        if (data == null) return;                            // 还没有存档，那就是新游戏，空包是对的

        if (data.bagItems != null && data.bagItems.Count > 0)
        {
            BagModel.Instance.LoadFrom(data.bagItems);

            if (logEnabled)
                Debug.Log("[背包] 主菜单已从存档读入背包：" + data.bagItems.Count + " 格（和 Game 场景保持一致）");
        }
    }

    /// <summary>把存档内容整理成一行日志，方便在 Console 里检查到底存了什么</summary>
    private string Describe(SaveData d)
    {
        if (d == null) return "(空)";
        return "场景=" + d.sceneName
             + "  当前角色=" + (string.IsNullOrEmpty(d.currentCharacter) ? "未记录" : d.currentCharacter)
             + "  位置=" + (d.hasPlayerPos ? ("(" + d.px.ToString("F1") + ", " + d.py.ToString("F1") + ", " + d.pz.ToString("F1") + ")") : "未记录")
             + "  背包=" + (d.bagItems != null ? d.bagItems.Count : 0) + " 格"
             + "  角色数据=" + (d.characters != null ? d.characters.Count : 0) + " 个"
             + "  敌人刷新记录=" + (d.enemies != null ? d.enemies.Count : 0) + " 条";
    }

    private SaveData ReadSaveFile()
    {
        try
        {
            if (!File.Exists(SavePath)) return null;
            SaveData data = JsonConvert.DeserializeObject<SaveData>(File.ReadAllText(SavePath));
            SanitizeCharacters(data);   // 读出来的数据也过滤一次（旧存档里可能已经存了脏数据）
            return data;
        }
        catch (Exception e)
        {
            Debug.LogError("[存档] 读取存档失败：" + e.Message);
            return null;
        }
    }

    /// <summary>
    /// 清掉角色列表里的“展示用克隆”（名字以 _Preview 结尾）。
    /// 这些是角色面板中间展示模型时复制出来的假人，不该进存档；
    /// 旧存档里可能已经混进去了，所以读和写的时候都过滤一遍。
    /// </summary>
    private void SanitizeCharacters(SaveData data)
    {
        if (data == null || data.characters == null) return;

        int removed = data.characters.RemoveAll(c =>
            c == null || string.IsNullOrEmpty(c.name) || c.name.EndsWith("_Preview"));

        if (removed > 0 && logEnabled)
            Debug.Log("[存档] 已清掉 " + removed + " 条展示用克隆（_Preview）数据");
    }

    private bool IsGameScene(string sceneName)
    {
        if (gameScenes == null || gameScenes.Length == 0) return true;
        for (int i = 0; i < gameScenes.Length; i++)
        {
            if (!string.IsNullOrEmpty(gameScenes[i]) && gameScenes[i] == sceneName) return true;
        }
        return false;
    }
}
