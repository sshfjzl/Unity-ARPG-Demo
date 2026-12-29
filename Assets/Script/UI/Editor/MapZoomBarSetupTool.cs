using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

/// <summary>
/// 地图相关的编辑器小工具（只在编辑器里执行，运行时不会创建任何东西）。
///
/// 菜单：Tools/地图/...
///   ① 创建右侧缩放进度条：在 Canvas 下建好 MapZoomBar（进度条 + 上下两张图），并把引用连到 MapZoomPan；
///   ② 算出整个场景的范围：把算出的 X/Z 范围填进 MapZoomPan 的 xRange / zRange；
///   ③ 关闭/开启「自动创建进度条」。
///
/// 另外：回到 Unity 编译完（或重新打开 Game 场景）后，如果发现小地图还没有进度条，
///      会自动建一个并连好引用 —— 不用手动点菜单。想关掉就用菜单 ③。
/// </summary>
public static class MapZoomBarSetupTool
{
    private const string BarName = "MapZoomBar";
    private const string AutoPrefsKey = "MapZoom.AutoCreateBar";

    //=========================================================
    // 自动创建（编译完 / 打开场景后自动跑一次）
    //=========================================================

    [InitializeOnLoadMethod]
    private static void HookAutoCreate()
    {
        EditorApplication.delayCall += TryAutoCreate;

        // 之后打开别的场景（比如从 GameStart 切到 Game）也检查一次
        EditorSceneManager.sceneOpened -= OnSceneOpened;
        EditorSceneManager.sceneOpened += OnSceneOpened;
    }

    private static void OnSceneOpened(UnityEngine.SceneManagement.Scene scene, OpenSceneMode mode)
    {
        EditorApplication.delayCall += TryAutoCreate;
    }

    private static void TryAutoCreate()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!EditorPrefs.GetBool(AutoPrefsKey, true)) return;

        MapZoomPan map = Object.FindAnyObjectByType<MapZoomPan>(FindObjectsInactive.Include);
        if (map == null) return;                                    // 当前打开的不是 Game 场景
        if (map.zoomBarRoot != null || map.zoomSlider != null) return;   // 已经连好了

        Canvas canvas = ResolveCanvas(map);
        if (canvas == null) return;

        bool barExisted = canvas.transform.Find(BarName) != null;
        CreateInto(map, canvas);
        EditorPrefs.SetBool(AutoPrefsKey, false);                   // 只自动建这一次，之后不再打扰

        Debug.Log("[地图] " + (barExisted
                        ? "已把场景里现成的 MapZoomBar 连到 MapZoomPan 上：\n"
                        : "发现小地图还没有「右侧缩放进度条」，已经自动建好并连上引用：\n")
                  + "· Hierarchy 里会出现 MapZoomBar（在 Canvas 下），Ctrl+S 保存场景\n"
                  + "· 位置/大小：MapZoomBar 的 Rect Transform；图片：MapZoomSlider / MapZoomIn / MapZoomOut 的 Image\n"
                  + "· 只自动建这一次。以后要重建：菜单 Tools/地图/①；想恢复自动创建：菜单 Tools/地图/③");
    }

    [MenuItem("Tools/地图/③ 开关「自动创建进度条」")]
    private static void ToggleAutoCreate()
    {
        bool now = EditorPrefs.GetBool(AutoPrefsKey, true);
        EditorPrefs.SetBool(AutoPrefsKey, !now);
        Debug.Log("[地图] 自动创建进度条：" + (now ? "已关闭" : "已开启"));
    }

    //=========================================================
    // ① 创建右侧缩放进度条
    //=========================================================

    [MenuItem("Tools/地图/① 创建右侧缩放进度条（自动连好脚本）")]
    public static void CreateZoomBar()
    {
        MapZoomPan map = Object.FindAnyObjectByType<MapZoomPan>(FindObjectsInactive.Include);
        if (map == null)
        {
            EditorUtility.DisplayDialog("找不到 MapZoomPan",
                "当前场景里没有挂着 MapZoomPan 的小地图对象。\n（这个小地图在 Game 场景里）", "好");
            return;
        }

        Canvas canvas = ResolveCanvas(map);
        if (canvas == null)
        {
            EditorUtility.DisplayDialog("找不到 Canvas",
                "小地图不在 Canvas 下，先把 MiniMap 放到 Canvas 里。", "好");
            return;
        }

        CreateInto(map, canvas);

        Debug.Log("[地图] 右侧缩放进度条已就绪（Hierarchy 里的 MapZoomBar）：\n"
                  + "· MapZoomBar：整条进度条，位置/大小在 Rect Transform 里改\n"
                  + "· MapZoomSlider：竖直进度条（改 Background / Fill / Handle 的 Image 换图片）\n"
                  + "· MapZoomIn：上面那张图（点一下放大）；MapZoomOut：下面那张图（点一下缩小）\n"
                  + "· 收起地图时进度条自动隐藏，按 M 展开时自动显示并排在地图上面\n"
                  + "别忘了 Ctrl+S 保存场景");
    }

    /// <summary>建进度条 + 把引用连到 MapZoomPan（已经有的部分直接复用）</summary>
    private static void CreateInto(MapZoomPan map, Canvas canvas)
    {
        RectTransform bar = canvas.transform.Find(BarName) as RectTransform;
        if (bar == null)
        {
            GameObject barGo = new GameObject(BarName, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(barGo, "Create MapZoomBar");
            bar = barGo.GetComponent<RectTransform>();
            bar.SetParent(canvas.transform, false);

            // 贴在屏幕右侧中间（位置/大小你自己拖，这里只是起始值）
            bar.anchorMin = new Vector2(1f, 0.5f);
            bar.anchorMax = new Vector2(1f, 0.5f);
            bar.pivot = new Vector2(1f, 0.5f);
            bar.anchoredPosition = new Vector2(-80f, 0f);
            bar.sizeDelta = new Vector2(160f, 1100f);
        }

        Slider slider = bar.GetComponentInChildren<Slider>(true);
        if (slider == null) slider = CreateSlider(bar);

        Image up = FindChildImage(bar, "MapZoomIn");
        if (up == null) up = CreateArrow(bar, "MapZoomIn", true);

        Image down = FindChildImage(bar, "MapZoomOut");
        if (down == null) down = CreateArrow(bar, "MapZoomOut", false);

        EnsureButton(up);
        EnsureButton(down);

        Undo.RecordObject(map, "Assign MapZoomPan refs");
        map.zoomBarRoot = bar;
        map.zoomSlider = slider;
        map.zoomUpImage = up;
        map.zoomDownImage = down;
        EditorUtility.SetDirty(map);

        EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
    }

    private static Canvas ResolveCanvas(MapZoomPan map)
    {
        Canvas canvas = map.mapCanvas != null ? map.mapCanvas : map.GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            Transform t = map.transform.parent;
            while (t != null && canvas == null)
            {
                canvas = t.GetComponent<Canvas>();
                t = t.parent;
            }
        }
        return canvas;
    }

    private static Slider CreateSlider(RectTransform bar)
    {
        DefaultControls.Resources res = new DefaultControls.Resources();
        res.standard = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        res.background = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd");
        res.knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
        res.checkmark = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Checkmark.psd");
        res.dropdown = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/DropdownArrow.psd");
        res.mask = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UIMask.psd");

        GameObject go = DefaultControls.CreateSlider(res);
        Undo.RegisterCreatedObjectUndo(go, "Create MapZoomSlider");
        go.name = "MapZoomSlider";

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(bar, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(0f, 170f);     // 下面留出放 MapZoomOut 的位置
        rt.offsetMax = new Vector2(0f, -170f);    // 上面留出放 MapZoomIn 的位置

        Slider s = go.GetComponent<Slider>();
        s.direction = Slider.Direction.BottomToTop;   // 向上拖 = 放大
        s.wholeNumbers = false;
        s.value = 1f;

        // DefaultControls 建出来的是横向布局，这里把背景/填充/滑轮都改成竖向
        RectTransform bg = go.transform.Find("Background") as RectTransform;
        if (bg != null)
        {
            bg.anchorMin = new Vector2(0.3f, 0f);
            bg.anchorMax = new Vector2(0.7f, 1f);
            bg.offsetMin = Vector2.zero;
            bg.offsetMax = Vector2.zero;
        }

        RectTransform fillArea = go.transform.Find("Fill Area") as RectTransform;
        if (fillArea != null)
        {
            fillArea.anchorMin = new Vector2(0.3f, 0f);
            fillArea.anchorMax = new Vector2(0.7f, 1f);
            fillArea.offsetMin = Vector2.zero;
            fillArea.offsetMax = Vector2.zero;
        }

        RectTransform handleArea = go.transform.Find("Handle Slide Area") as RectTransform;
        if (handleArea != null)
        {
            handleArea.anchorMin = Vector2.zero;
            handleArea.anchorMax = Vector2.one;
            handleArea.offsetMin = new Vector2(0f, 30f);
            handleArea.offsetMax = new Vector2(0f, -30f);

            RectTransform handle = handleArea.Find("Handle") as RectTransform;
            if (handle != null)
            {
                handle.anchorMin = new Vector2(0f, 0.5f);
                handle.anchorMax = new Vector2(1f, 0.5f);
                handle.sizeDelta = new Vector2(0f, 60f);   // 滑轮的厚度
            }
        }

        return s;
    }

    private static Image CreateArrow(RectTransform bar, string name, bool top)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        Undo.RegisterCreatedObjectUndo(go, "Create " + name);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(bar, false);
        rt.anchorMin = new Vector2(0.5f, top ? 1f : 0f);
        rt.anchorMax = new Vector2(0.5f, top ? 1f : 0f);
        rt.pivot = new Vector2(0.5f, top ? 1f : 0f);
        rt.anchoredPosition = new Vector2(0f, top ? -20f : 20f);
        rt.sizeDelta = new Vector2(130f, 130f);

        Image img = go.GetComponent<Image>();
        img.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        img.type = Image.Type.Sliced;
        img.color = new Color(1f, 1f, 1f, 0.85f);

        Button b = go.GetComponent<Button>();
        b.targetGraphic = img;

        return img;
    }

    private static void EnsureButton(Image img)
    {
        if (img == null) return;
        if (img.GetComponent<Button>() != null) return;

        Button b = Undo.AddComponent<Button>(img.gameObject);
        b.targetGraphic = img;
    }

    private static Image FindChildImage(RectTransform parent, string name)
    {
        Transform t = parent.Find(name);
        if (t == null) return null;
        return t.GetComponent<Image>();
    }

    //=========================================================
    // ② 算出整个场景的范围
    //=========================================================

    [MenuItem("Tools/地图/② 算出整个场景的范围并填入 xRange / zRange")]
    public static void FillSceneRange()
    {
        MapZoomPan map = Object.FindAnyObjectByType<MapZoomPan>(FindObjectsInactive.Include);
        if (map == null)
        {
            EditorUtility.DisplayDialog("找不到 MapZoomPan",
                "当前场景里没有挂着 MapZoomPan 的小地图对象。", "好");
            return;
        }

        Bounds b = new Bounds(Vector3.zero, Vector3.zero);
        bool has = false;
        int used = 0;

        Renderer[] rs = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < rs.Length; i++)
        {
            Renderer r = rs[i];
            if (r == null) continue;
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;

            // 天空盒 / 海面 / 远景这种超大物体不算进去，不然范围会被拉到几千公里
            Vector3 s = r.bounds.size;
            if (s.x > 1500f || s.z > 1500f) continue;

            if (!has) { b = r.bounds; has = true; }
            else b.Encapsulate(r.bounds);
            used++;
        }

        if (!has)
        {
            EditorUtility.DisplayDialog("算不出范围", "场景里没有可用的物体。", "好");
            return;
        }

        Undo.RecordObject(map, "Fill scene range");
        map.xRange = new Vector2(Mathf.Floor(b.min.x), Mathf.Ceil(b.max.x));
        map.zRange = new Vector2(Mathf.Floor(b.min.z), Mathf.Ceil(b.max.z));
        map.cameraHeight = Mathf.Max(map.cameraHeight, Mathf.Ceil(b.max.y + 50f));
        EditorUtility.SetDirty(map);

        EditorSceneManager.MarkSceneDirty(map.gameObject.scene);

        // 顺便报一下 NavMesh（敌人走的地面）的范围，方便对照
        string navText = "";
        NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
        if (tri.vertices != null && tri.vertices.Length > 0)
        {
            Vector3 min = tri.vertices[0], max = tri.vertices[0];
            for (int i = 1; i < tri.vertices.Length; i++)
            {
                min = Vector3.Min(min, tri.vertices[i]);
                max = Vector3.Max(max, tri.vertices[i]);
            }
            navText = "\n· NavMesh（敌人能走的地面）范围：X[" + min.x.ToString("0") + "," + max.x.ToString("0")
                      + "] Z[" + min.z.ToString("0") + "," + max.z.ToString("0") + "]";
        }

        Debug.Log("[地图] 已按 " + used + " 个物体算出整个场景范围并填入 xRange / zRange：\n"
                  + "· X[" + map.xRange.x + "," + map.xRange.y + "] "
                  + "Z[" + map.zRange.x + "," + map.zRange.y + "]"
                  + "\n· cameraHeight = " + map.cameraHeight + "（要高于场景里最高的建筑）"
                  + navText
                  + "\n这里填的就是「展开后摄像头的视野范围」，不太合适的话直接在 Inspector 里改。");
    }
}
