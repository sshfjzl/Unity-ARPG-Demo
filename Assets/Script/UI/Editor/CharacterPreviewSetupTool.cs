using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 一键给角色面板装好「中间的角色展示」（模型 + Idle 动画）。
///
/// 会生成 / 接好这些东西（全部是场景里的实体对象，运行时不再创建）：
///   · Preview 层                  —— 专门放展示模型，游戏里的相机看不到它
///   · CharacterPreviewStage       —— 世界空间里的展示台（默认 (0, -2000, 0)，离游戏区域很远）
///   · CharacterPreviewCamera      —— 只拍 Preview 层，画面输出到 RenderTexture
///   · CharacterPreviewLight       —— 只照亮 Preview 层的方向光（不影响游戏场景的灯光）
///   · CharacterPreviewRT          —— Assets/RenderTexture/CharacterPreviewRT（渲染贴图）
///   · CharacterPanel/CenterStage/PreviewImage —— 面板中间的 RawImage，显示上面那张贴图
///   最后把 CharacterPanelUI / CharacterPreview 上的字段全部接好。
///
/// 用法：菜单 Tools/角色面板/创建角色展示（相机 + RenderTexture）
///      （需要先有过一次「在 Game 场景创建角色面板」；两个场景各跑一次即可）
/// </summary>
public static class CharacterPreviewSetupTool
{
    private const string LayerName = "Preview";
    private const string RtFolder = "Assets/RenderTexture";
    private const string RtPath = "Assets/RenderTexture/CharacterPreviewRT.renderTexture";
    private const string StageName = "CharacterPreviewStage";
    private const string CameraName = "CharacterPreviewCamera";
    private const string LightName = "CharacterPreviewLight";
    private const string ImageName = "PreviewImage";

    [MenuItem("Tools/角色面板/创建角色展示（相机 + RenderTexture）")]
    public static void CreatePreviewRig()
    {
        CharacterPanelUI ui = Object.FindAnyObjectByType<CharacterPanelUI>(FindObjectsInactive.Include);
        if (ui == null)
        {
            EditorUtility.DisplayDialog("角色展示",
                "当前场景里没找到角色面板。\n请先跑一次：Tools/角色面板/在 Game 场景创建角色面板。", "好");
            return;
        }

        int layer = EnsureLayer(LayerName);
        if (layer < 0)
        {
            Debug.LogError("[角色展示] 32 个 Layer 都被占满了，没地方放「" + LayerName
                           + "」层。先到 Project Settings/ Tags and Layers 里删掉一个没用的层再跑本工具。");
            return;
        }
        int mask = 1 << layer;

        RenderTexture rt = EnsureRenderTexture();

        //--------------------------------------------------
        // 1) 展示台（世界空间，离游戏区域远一点，免得和场景里的东西重叠）
        //--------------------------------------------------
        GameObject stage = FindRoot(StageName);
        if (stage == null)
        {
            stage = new GameObject(StageName);
            stage.transform.position = new Vector3(0f, -2000f, 0f);
            Undo.RegisterCreatedObjectUndo(stage, "创建角色展示台");
        }

        //--------------------------------------------------
        // 2) 展示相机：只拍 Preview 层 → 输出到 RenderTexture
        //--------------------------------------------------
        GameObject camGo = FindRoot(CameraName);
        if (camGo == null)
        {
            camGo = new GameObject(CameraName, typeof(Camera));
            Undo.RegisterCreatedObjectUndo(camGo, "创建角色展示相机");
        }

        Camera cam = camGo.GetComponent<Camera>();
        if (cam == null) cam = camGo.AddComponent<Camera>();

        camGo.transform.position = stage.transform.position + new Vector3(0f, 0f, -5f);
        camGo.transform.rotation = Quaternion.identity;         // 朝 +Z 看

        cam.cullingMask = mask;                                 // 只看展示层
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);        // 透明背景，露出面板自己的底
        cam.orthographic = false;
        cam.fieldOfView = 30f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 50f;
        cam.targetTexture = rt;
        cam.enabled = false;                                    // 没开面板时不渲染
        camGo.layer = layer;

        //--------------------------------------------------
        // 3) 展示灯：方向光 + 只影响 Preview 层（不会改变游戏场景的光照）
        //--------------------------------------------------
        GameObject lightGo = FindRoot(LightName);
        if (lightGo == null)
        {
            lightGo = new GameObject(LightName, typeof(Light));
            Undo.RegisterCreatedObjectUndo(lightGo, "创建角色展示灯");
        }

        lightGo.transform.position = stage.transform.position + new Vector3(0f, 2f, -3f);
        lightGo.transform.rotation = Quaternion.Euler(15f, 170f, 0f);   // 从相机这一侧斜着打光

        Light lt = lightGo.GetComponent<Light>();
        if (lt == null) lt = lightGo.AddComponent<Light>();
        lt.type = LightType.Directional;
        lt.color = Color.white;
        lt.intensity = 1.2f;
        lt.shadows = LightShadows.None;
        lt.cullingMask = mask;                                  // 只照展示层

        //--------------------------------------------------
        // 4) 游戏里的相机不要渲染展示层（双保险：展示台本来就在地图外，主相机也看不见）
        //--------------------------------------------------
        Camera[] cameras = Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < cameras.Length; i++)
        {
            Camera c = cameras[i];
            if (c == null || c == cam) continue;
            if (c.cullingMask == ~0) c.cullingMask &= ~mask;     // 从 Everything 里去掉展示层
            EditorUtility.SetDirty(c);
        }

        //--------------------------------------------------
        // 5) 面板中间那块显示画面的 RawImage
        //--------------------------------------------------
        Transform panelRoot = (ui.panelRoot != null) ? ui.panelRoot.transform : ui.transform;

        // 展示画面铺满**整个面板**：模型想多大就多大，
        // 能盖住它的只有后面那些「点按钮才打开」的子页面（装备列表 / 装备信息 / 全属性）。
        Transform imageT = FindDeep(panelRoot, ImageName);
        if (imageT == null)
        {
            GameObject go = new GameObject(ImageName, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            imageT = go.transform;
            imageT.SetParent(panelRoot, false);
            Undo.RegisterCreatedObjectUndo(go, "创建角色展示画面");
        }
        else if (imageT.parent != panelRoot)
        {
            // 旧结构是挂在 CenterStage 下的一小块 —— 挪到面板根节点下
            imageT.SetParent(panelRoot, false);
        }

        RawImage raw = imageT.GetComponent<RawImage>();
        if (raw == null) raw = imageT.gameObject.AddComponent<RawImage>();

        RectTransform rrt = imageT as RectTransform;
        rrt.anchorMin = Vector2.zero;
        rrt.anchorMax = Vector2.one;
        rrt.pivot = new Vector2(0.5f, 0.5f);
        rrt.offsetMin = Vector2.zero;
        rrt.offsetMax = Vector2.zero;

        // 层级：模型当「背景」用 ——
        //   摆在面板底色(Background)的后面一格，其它所有 UI（按钮、属性、子页面）都排在它后面，
        //   所以它们都会画在模型上面，模型不会挡到任何功能区域。
        int bgIndex = FindChildIndex(panelRoot, "Background");
        imageT.SetSiblingIndex(Mathf.Clamp(bgIndex + 1, 0, panelRoot.childCount - 1));

        raw.texture = rt;
        raw.color = Color.white;
        raw.raycastTarget = false;                    // 别挡住装备按钮的点击

        //--------------------------------------------------
        // 6) 把字段全部接好
        //--------------------------------------------------
        CharacterPreview preview = ui.GetComponent<CharacterPreview>();
        if (preview == null) preview = ui.gameObject.AddComponent<CharacterPreview>();

        preview.stage = stage.transform;
        preview.previewCamera = cam;
        preview.rawImage = raw;
        preview.previewLayerName = LayerName;

        ui.preview = preview;
        ui.previewPoint = imageT;      // 老字段，留着兼容

        EditorUtility.SetDirty(ui);
        EditorUtility.SetDirty(preview);

        Scene scene = ui.gameObject.scene;
        if (scene.IsValid()) EditorSceneManager.MarkSceneDirty(scene);

        Selection.activeGameObject = ui.gameObject;

        // 把最终的绘制顺序打出来 —— 从上往下 = 从「最先画（最底层）」到「最后画（最上层）」
        string order = "";
        for (int i = 0; i < panelRoot.childCount; i++)
        {
            Transform c = panelRoot.GetChild(i);
            order += "\n      " + i + ". " + c.name + (c == imageT ? "    ← 模型画在这里（背景层）" : "");
        }

        Debug.Log("[角色展示] 已装好："
                  + "\n   · 展示台 " + StageName + "（位置 " + stage.transform.position.ToString("F0") + "）"
                  + "\n   · 展示相机 " + CameraName + "（只拍 " + LayerName + " 层 → " + RtPath + "）"
                  + "\n   · 展示灯 " + LightName + "（只照亮 " + LayerName + " 层）"
                  + "\n   · " + ImageName + "（RawImage）：铺满整个面板，当背景用，"
                  + "\n     按钮 / 属性 / 子页面都画在它上面（模型会被它们挡住，不会挡它们）"
                  + "\n   · 面板绘制顺序（越靠后 = 越在上层）：" + order
                  + "\n   想调大小：CharacterPreview 的 Frame Zoom（整体放大）/ Model Scale / Camera Fov"
                  + "\n   想转模型：在空白处（模型画面上）按住鼠标左键左右拖即可（按钮/属性/子页面上拖不会转）"
                  + "\n             灵敏度 = Drag Rotate Speed，方向反了就把 Invert Drag Rotate 勾上"
                  + "\n   想让模型只占一部分画面：把 PreviewImage 的锚点改成居中、再填 Size Delta 即可"
                  + "\n   ⚠ 如果发现模型盖住了某个界面：在 Hierarchy 里把 PreviewImage 往上拖一格（越靠上 = 越底层）"
                  + "\n   想调清晰度：Assets/RenderTexture/CharacterPreviewRT 的 Size"
                  + "\n   想用「不带武器」的模型：把 canhong / kfk 的模型预制体拖到 CharacterPanel 的 Preview Prefabs 里，"
                  + "\n             两个场景都会优先用预制体显示（名字里带 canhong / kfk 就能自动对上）"
                  + "\n   角色的动作：该角色 Animator Controller 里叫 Idle 的那个状态（可以在 CharacterPreview 的 Idle State Name 改）"
                  + "\n   ⚠ 记得 Ctrl+S 保存场景");
    }

    //======================================================
    // 工具
    //======================================================

    /// <summary>找一个顶层对象（只找激活的；找不到返回 null）</summary>
    private static GameObject FindRoot(string name)
    {
        GameObject[] roots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] != null && roots[i].name == name) return roots[i];
        }
        return null;
    }

    /// <summary>保证有一个叫 name 的层，返回它的序号（建不了返回 -1）</summary>
    private static int EnsureLayer(string name)
    {
        int exist = LayerMask.NameToLayer(name);
        if (exist >= 0) return exist;

        SerializedObject tagManager = new SerializedObject(
            AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        SerializedProperty layers = tagManager.FindProperty("layers");

        // 0~7 是 Unity 内置层，用户层从 8 开始
        for (int i = 8; i < layers.arraySize; i++)
        {
            SerializedProperty sp = layers.GetArrayElementAtIndex(i);
            if (!string.IsNullOrEmpty(sp.stringValue)) continue;

            sp.stringValue = name;
            tagManager.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
            return i;
        }
        return -1;
    }

    /// <summary>在子物体里递归找同名物体（旧结构里 PreviewImage 挂在 CenterStage 下）</summary>
    private static Transform FindDeep(Transform root, string name)
    {
        if (root == null) return null;
        if (root.name == name) return root;

        for (int i = 0; i < root.childCount; i++)
        {
            Transform found = FindDeep(root.GetChild(i), name);
            if (found != null) return found;
        }
        return null;
    }

    /// <summary>直接子物体里叫 name 的序号（找不到返回 -1）</summary>
    private static int FindChildIndex(Transform parent, string name)
    {
        if (parent == null) return -1;

        for (int i = 0; i < parent.childCount; i++)
        {
            if (parent.GetChild(i).name == name) return i;
        }
        return -1;
    }

    /// <summary>保证 RenderTexture 资源存在</summary>
    private static RenderTexture EnsureRenderTexture()
    {
        RenderTexture rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(RtPath);
        if (rt != null)
        {
            // 画面是铺满整个面板的，之前那几档（512×512 / 1024×576）铺到 1080p 上会糊，顺手升级
            if ((rt.width == 512 && rt.height == 512) || (rt.width == 1024 && rt.height == 576))
            {
                rt.Release();
                rt.width = 1920;
                rt.height = 1080;
                rt.Create();
                EditorUtility.SetDirty(rt);
                AssetDatabase.SaveAssets();
                Debug.Log("[角色展示] 把 CharacterPreviewRT 升成 1920×1080（展示画面是铺满整个面板的，低了会糊）");
            }
            return rt;
        }

        if (!AssetDatabase.IsValidFolder(RtFolder))
            AssetDatabase.CreateFolder("Assets", "RenderTexture");

        rt = new RenderTexture(1920, 1080, 16, RenderTextureFormat.ARGB32);
        rt.name = "CharacterPreviewRT";
        rt.antiAliasing = 4;
        rt.Create();

        AssetDatabase.CreateAsset(rt, RtPath);
        AssetDatabase.SaveAssets();
        return rt;
    }
}
