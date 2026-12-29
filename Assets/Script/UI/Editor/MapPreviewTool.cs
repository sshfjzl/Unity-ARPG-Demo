using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 编辑器工具：在 Scene 视图里预览「展开后的地图」，方便你看着最终效果摆传送按钮。
///
/// 预览做的事和运行时 MapZoomPan.Expand 一样：
///   ① 把 MiniMap 拉满整个 Canvas；
///   ② 把渲染这张贴图的相机搬到场景中心、切成正交俯视你设置的 X/Z 范围；
///   ③ 把贴图的显示比例裁成屏幕比例（运行时贴图会被改成屏幕比例，这里用 uvRect 等效实现）。
///
/// 菜单：Tools/地图/预览/① 进入预览 ② 退出预览（还原）
/// ⚠ 这是临时状态（可以 Ctrl+Z），**预览期间别保存场景**，摆完按钮点 ② 还原。
/// </summary>
public static class MapPreviewTool
{
    private const string StateKey = "MapPreview.SavedState";

    //---------------------------------------------------------

    [System.Serializable]
    private class RectState
    {
        public Vector2 anchorMin, anchorMax, pivot, anchoredPosition, sizeDelta;
        public Vector3 localScale;

        public RectState() { }

        public RectState(RectTransform rt)
        {
            anchorMin = rt.anchorMin;
            anchorMax = rt.anchorMax;
            pivot = rt.pivot;
            anchoredPosition = rt.anchoredPosition;
            sizeDelta = rt.sizeDelta;
            localScale = rt.localScale;
        }

        public void Apply(RectTransform rt)
        {
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPosition;
            rt.sizeDelta = sizeDelta;
            rt.localScale = localScale;
        }
    }

    [System.Serializable]
    private class CamState
    {
        public Vector3 position;
        public Quaternion rotation;
        public bool orthographic;
        public float orthographicSize;
        public float aspect;
        public float nearClip;
        public float farClip;

        public CamState() { }

        public CamState(Camera c)
        {
            position = c.transform.position;
            rotation = c.transform.rotation;
            orthographic = c.orthographic;
            orthographicSize = c.orthographicSize;
            aspect = c.aspect;
            nearClip = c.nearClipPlane;
            farClip = c.farClipPlane;
        }

        public void Apply(Camera c)
        {
            c.transform.position = position;
            c.transform.rotation = rotation;
            c.orthographic = orthographic;
            c.orthographicSize = orthographicSize;
            c.aspect = aspect;
            c.nearClipPlane = nearClip;
            c.farClipPlane = farClip;
        }
    }

    [System.Serializable]
    private class PreviewState
    {
        public RectState mapRect;
        public Rect mapUvRect;
        public List<CamState> cameras = new List<CamState>();
    }

    //---------------------------------------------------------

    [MenuItem("Tools/地图/预览/① 进入展开预览（显示整个场景）")]
    public static void EnterPreview()
    {
        MapZoomPan map = Object.FindAnyObjectByType<MapZoomPan>(FindObjectsInactive.Include);
        RectTransform mapRoot = ResolveMapRoot(map);

        if (map == null || mapRoot == null)
        {
            EditorUtility.DisplayDialog("找不到小地图",
                "当前场景里没有 MapZoomPan。\n（这个脚本挂在 Game 场景的 MiniMap 上）", "好");
            return;
        }

        RawImage img = (map.mapImage != null) ? map.mapImage : map.GetComponent<RawImage>();
        List<Camera> cams = CollectMapCameras(map, img);

        // ---------- 记录状态 ----------
        PreviewState st = new PreviewState();
        st.mapRect = new RectState(mapRoot);
        st.mapUvRect = (img != null) ? img.uvRect : new Rect(0f, 0f, 1f, 1f);
        for (int i = 0; i < cams.Count; i++) st.cameras.Add(new CamState(cams[i]));
        SessionState.SetString(StateKey, JsonUtility.ToJson(st));

        // ---------- ① 小地图拉满屏幕 ----------
        Undo.RecordObject(mapRoot, "地图展开预览");
        mapRoot.anchorMin = Vector2.zero;
        mapRoot.anchorMax = Vector2.one;
        mapRoot.offsetMin = Vector2.zero;
        mapRoot.offsetMax = Vector2.zero;
        mapRoot.pivot = new Vector2(0.5f, 0.5f);
        mapRoot.anchoredPosition = Vector2.zero;
        mapRoot.sizeDelta = Vector2.zero;
        mapRoot.localScale = Vector3.one;

        // ---------- ② 相机切成俯视整个场景 ----------
        float minX = Mathf.Min(map.xRange.x, map.xRange.y);
        float maxX = Mathf.Max(map.xRange.x, map.xRange.y);
        float minZ = Mathf.Min(map.zRange.x, map.zRange.y);
        float maxZ = Mathf.Max(map.zRange.x, map.zRange.y);

        Vector3 center = new Vector3((minX + maxX) * 0.5f, 0f, (minZ + maxZ) * 0.5f);
        float sizeX = Mathf.Max(1f, maxX - minX);
        float sizeZ = Mathf.Max(1f, maxZ - minZ);

        float screenAspect = GetScreenAspect();
        float needY = sizeZ * 0.5f;
        float needX = sizeX * 0.5f / screenAspect;
        float ortho = (map.expandFit == MapExpandFit.FillScreen)
                      ? Mathf.Min(needY, needX)
                      : Mathf.Max(needY, needX);

        float camHeight = Mathf.Max(map.cameraHeight, ComputeTopY(minX, maxX, minZ, maxZ, map.cameraHeight));
        center.y = camHeight;
        Quaternion camRot = Quaternion.Euler(90f, 0f, 0f);

        // 这一帧实际能看到的世界范围（用来告诉你有没有被裁掉）
        float visibleH = ortho * 2f;
        float visibleW = visibleH * screenAspect;
        string visibleInfo = (map.expandFit == MapExpandFit.FillScreen)
                             ? "（铺满屏幕会裁掉超出的部分！想完整看到整个范围，把 MapZoomPan 的 Expand Fit 改成「完整显示整个范围」）"
                             : "（完整显示：整个范围都在屏幕里）";

        for (int i = 0; i < cams.Count; i++)
        {
            Camera c = cams[i];
            if (c == null) continue;

            Undo.RecordObject(c, "地图展开预览");
            Undo.RecordObject(c.transform, "地图展开预览");

            c.orthographic = true;
            c.orthographicSize = Mathf.Max(0.01f, ortho);
            c.nearClipPlane = Mathf.Min(c.nearClipPlane, 0.1f);
            c.farClipPlane = Mathf.Max(c.farClipPlane, camHeight + 500f);
            c.transform.SetPositionAndRotation(center, camRot);
        }

        // ---------- ③ 贴图显示比例裁成屏幕比例 ----------
        // 运行时脚本会把贴图改成屏幕比例；这里不动贴图资源，用 uvRect 裁成同样的比例，
        // 这样预览里看到的地图内容和运行时一致（摆按钮的位置才对得上）。
        if (img != null)
        {
            Undo.RecordObject(img, "地图展开预览");
            img.uvRect = CropUvForAspect(screenAspect);
        }

        EditorSceneManager.MarkSceneDirty(mapRoot.gameObject.scene);
        Selection.activeGameObject = mapRoot.gameObject;

        // 让编辑器立刻渲染一帧：渲染贴图是靠相机渲染出来的，
        // 不催一下的话 Scene 视图里可能还是上一次的画面
        EditorApplication.QueuePlayerLoopUpdate();
        SceneView.RepaintAll();
        SceneView.FrameLastActiveSceneView();

        Debug.Log("[地图预览] 已进入展开预览（相机 =" + (cams.Count > 0 ? cams[0].name : "没找到")
                  + "，相机高度 " + camHeight.ToString("0.0") + "）\n"
                  + "· 你设置的范围：" + "X[" + minX + "," + maxX + "] Z[" + minZ + "," + maxZ + "]\n"
                  + "· 这一帧实际可见：" + "X[" + (center.x - visibleW * 0.5f).ToString("0") + ","
                  + (center.x + visibleW * 0.5f).ToString("0") + "] Z["
                  + (center.z - visibleH * 0.5f).ToString("0") + ","
                  + (center.z + visibleH * 0.5f).ToString("0") + "] " + visibleInfo + "\n"
                  + "· 现在 Scene 视图里就是展开后的地图，可以摆传送按钮了\n"
                  + "· ⚠ 别保存场景！摆完点 Tools/地图/预览/② 退出预览（还原）\n"
                  + (cams.Count == 0
                        ? "· 没找到渲染这张贴图的相机：检查 MiniMapCamera 的 Target Texture 是不是 MiniMap.renderTexture"
                        : ""));
    }

    [MenuItem("Tools/地图/预览/② 退出预览（还原小地图）")]
    public static void ExitPreview()
    {
        string json = SessionState.GetString(StateKey, "");
        if (string.IsNullOrEmpty(json))
        {
            Debug.Log("[地图预览] 当前没有进行中的预览。");
            return;
        }

        PreviewState st = JsonUtility.FromJson<PreviewState>(json);
        MapZoomPan map = Object.FindAnyObjectByType<MapZoomPan>(FindObjectsInactive.Include);
        RectTransform mapRoot = ResolveMapRoot(map);

        if (mapRoot != null && st != null && st.mapRect != null)
        {
            Undo.RecordObject(mapRoot, "还原地图预览");
            st.mapRect.Apply(mapRoot);
        }

        RawImage img = null;
        if (map != null) img = (map.mapImage != null) ? map.mapImage : map.GetComponent<RawImage>();
        if (img != null && st != null)
        {
            Undo.RecordObject(img, "还原地图预览");
            img.uvRect = st.mapUvRect;
        }

        if (st != null && st.cameras != null)
        {
            List<Camera> cams = new List<Camera>();
            if (map != null) cams = CollectMapCameras(map, img);

            for (int i = 0; i < cams.Count && i < st.cameras.Count; i++)
            {
                if (cams[i] == null) continue;
                Undo.RecordObject(cams[i], "还原地图预览");
                Undo.RecordObject(cams[i].transform, "还原地图预览");
                st.cameras[i].Apply(cams[i]);
            }
        }

        SessionState.EraseString(StateKey);

        if (mapRoot != null) EditorSceneManager.MarkSceneDirty(mapRoot.gameObject.scene);

        SceneView.RepaintAll();
        Debug.Log("[地图预览] 已还原小地图和相机，现在可以保存场景了。");
    }

    //---------------------------------------------------------

    /// <summary>Map Root 字段可能是空的 —— 运行时 MapZoomPan 也是用它自己所在的物体兜底</summary>
    private static RectTransform ResolveMapRoot(MapZoomPan map)
    {
        if (map == null) return null;
        if (map.mapRoot != null) return map.mapRoot;
        return map.transform as RectTransform;
    }

    private static List<Camera> CollectMapCameras(MapZoomPan map, RawImage img)
    {
        List<Camera> list = new List<Camera>();
        RenderTexture tex = (img != null) ? img.texture as RenderTexture : null;

        if (tex != null)
        {
            Camera[] all = Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].targetTexture == tex) list.Add(all[i]);
            }
        }

        if (list.Count == 0 && map != null && map.mapCamera != null) list.Add(map.mapCamera);
        return list;
    }

    /// <summary>Game 视图的宽高比（拿不到就退回 16:9）</summary>
    private static float GetScreenAspect()
    {
        Vector2 size = Handles.GetMainGameViewSize();
        if (size.x > 1f && size.y > 1f) return size.x / size.y;
        if (Screen.height > 0) return (float)Screen.width / Screen.height;
        return 16f / 9f;
    }

    /// <summary>把方形贴图的显示裁成屏幕比例（和运行时「贴图改成屏幕比例」等效）</summary>
    private static Rect CropUvForAspect(float screenAspect)
    {
        if (screenAspect <= 0.0001f) return new Rect(0f, 0f, 1f, 1f);

        float w = 1f, h = 1f;
        if (screenAspect >= 1f) h = 1f / screenAspect;   // 宽屏 → 裁上下
        else w = screenAspect;                           // 竖屏 → 裁左右

        return new Rect((1f - w) * 0.5f, (1f - h) * 0.5f, w, h);
    }

    /// <summary>预览里也要把相机抬到场景最高物体之上，否则会埋在山里（和运行时一致）</summary>
    private static float ComputeTopY(float minX, float maxX, float minZ, float maxZ, float baseHeight)
    {
        float top = float.MinValue;

        Renderer[] rs = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < rs.Length; i++)
        {
            Renderer r = rs[i];
            if (r == null) continue;
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;

            Vector3 s = r.bounds.size;
            if (s.x > 1500f || s.z > 1500f) continue;

            Bounds b = r.bounds;
            if (b.max.x < minX || b.min.x > maxX) continue;
            if (b.max.z < minZ || b.min.z > maxZ) continue;

            if (b.max.y > top) top = b.max.y;
        }

        if (top == float.MinValue) return baseHeight;
        return Mathf.Max(baseHeight, top + 30f);
    }
}
