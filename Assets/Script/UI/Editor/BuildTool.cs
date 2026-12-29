using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// 一键打包成 Windows 的 exe。
///
/// 用法：菜单 Tools/打包/一键打包 Windows (x64)
/// 输出：工程目录下的 Build/Windows/ 文件夹（里面是 exe + 一堆数据文件夹）
///
/// ⚠ 发给别人时**要整个 Build/Windows 文件夹一起打包发**，不能只发那个 exe。
/// </summary>
public static class BuildTool
{
    private const string MenuRoot = "Tools/打包/";

    [MenuItem(MenuRoot + "一键打包 Windows (x64)", false, 1)]
    public static void BuildWindows64()
    {
        //--------------------------------------------------
        // 1) 有没有装 Windows 打包模块
        //--------------------------------------------------
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64))
        {
            EditorUtility.DisplayDialog("打包",
                "这个 Unity 版本没有安装 Windows 打包模块，打不出来。\n\n"
                + "解决办法：打开 Unity Hub → 安装 → 找到 6000.4.2f1 → 右边齿轮/三个点 → 添加模块 → "
                + "勾上「Windows Build Support (Mono)」，装完再回来点这个菜单。", "好");
            return;
        }

        if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64))
        {
            Debug.LogError("[打包] 切换到 Windows 平台失败，先手动在 File → Build Profiles 里切到 Windows 再试。");
            return;
        }

        //--------------------------------------------------
        // 2) 收集 Build Settings 里勾上的场景（顺序 = 启动顺序）
        //--------------------------------------------------
        string[] scenes = GetEnabledScenes();

        if (scenes.Length == 0)
        {
            EditorUtility.DisplayDialog("打包",
                "Build Settings 里一个场景都没勾。\n\n"
                + "打开 File → Build Profiles（或 Build Settings），"
                + "把 GameStart 和 Game 两个场景拖进去，并勾上前面的复选框。", "好");
            return;
        }

        if (!scenes[0].EndsWith("GameStart.unity"))
        {
            Debug.LogWarning("[打包] 第一个场景是 " + scenes[0]
                             + "，不是 GameStart。游戏会从列表里第一个场景启动 —— 确认这是你要的吗？");
        }

        //--------------------------------------------------
        // 3) 输出路径
        //--------------------------------------------------
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string outDir = Path.Combine(projectRoot, Path.Combine("Build", "Windows"));
        Directory.CreateDirectory(outDir);

        string exePath = Path.Combine(outDir, PlayerSettings.productName + ".exe");

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = exePath,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None,      // 正式版：不要 Development Build
        };

        Debug.Log("[打包] 开始打包 " + scenes.Length + " 个场景 → " + exePath);

        //--------------------------------------------------
        // 4) 打包（顺便把 Console 里的报错收集起来，失败时写到文件里方便排查）
        //--------------------------------------------------
        System.Collections.Generic.List<string> errors = new System.Collections.Generic.List<string>();

        Application.LogCallback handler = (condition, stackTrace, type) =>
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                if (errors.Count < 300) errors.Add("[" + type + "] " + condition);
            }
        };

        BuildReport report = null;
        Application.logMessageReceived += handler;
        try
        {
            report = BuildPipeline.BuildPlayer(options);
        }
        catch (System.Exception e)
        {
            Debug.LogError("[打包] 打包过程出错：" + e.Message);
            errors.Add("[Exception] " + e.Message);
            WriteErrorFile(outDir, errors);
            return;
        }
        finally
        {
            Application.logMessageReceived -= handler;
        }

        BuildSummary summary = report.summary;

        if (summary.result == BuildResult.Succeeded)
        {
            float mb = summary.totalSize / (1024f * 1024f);

            Debug.Log("[打包] 完成 ✔\n"
                      + "   用时 " + summary.totalTime.TotalSeconds.ToString("0") + " 秒，"
                      + "大小 " + mb.ToString("0.0") + " MB\n"
                      + "   exe：" + exePath + "\n"
                      + "   ⚠ 发给别人要【整个文件夹】一起发（exe + 同级的 xxx_Data、UnityPlayer.dll 等），"
                      + "只发 exe 是打不开的。");

            EditorUtility.RevealInFinder(exePath);
        }
        else
        {
            Debug.LogError("[打包] 失败：" + summary.result
                           + "，错误 " + summary.totalErrors + " 条。\n"
                           + "   报错已经写到：" + WriteErrorFile(outDir, errors));
        }
    }

    /// <summary>把打包时的报错写成一个文本文件（方便复制给别人 / 排查）</summary>
    private static string WriteErrorFile(string outDir, System.Collections.Generic.List<string> errors)
    {
        string path = Path.Combine(outDir, "build-errors.txt");

        try
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.AppendLine("打包时间：" + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("报错条数：" + errors.Count);
            sb.AppendLine("--------------------------------------------------");
            for (int i = 0; i < errors.Count; i++) sb.AppendLine(errors[i]);

            File.WriteAllText(path, sb.ToString(), System.Text.Encoding.UTF8);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[打包] 写报错文件失败：" + e.Message);
        }
        return path;
    }

    [MenuItem(MenuRoot + "打开打包文件夹", false, 20)]
    public static void OpenBuildFolder()
    {
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string outDir = Path.Combine(projectRoot, Path.Combine("Build", "Windows"));

        if (!Directory.Exists(outDir))
        {
            Debug.LogWarning("[打包] 还没有打包过，文件夹还不存在：" + outDir);
            return;
        }
        EditorUtility.RevealInFinder(outDir);
    }

    [MenuItem(MenuRoot + "打开存档/日志文件夹（发给别人前先删掉存档）", false, 21)]
    public static void OpenSaveFolder()
    {
        string dir = Path.Combine(Application.persistentDataPath);
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        Debug.Log("[打包] 这里是本机运行游戏时存的东西（save.json / Player.log）：\n" + dir
                  + "\n给别人试玩前，想让他从头开始的话，把这里的 save.json 删掉即可。");
        EditorUtility.RevealInFinder(dir);
    }

    /// <summary>Build Settings 里勾上的场景，按列表顺序</summary>
    private static string[] GetEnabledScenes()
    {
        System.Collections.Generic.List<string> list = new System.Collections.Generic.List<string>();

        foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
        {
            if (s == null || !s.enabled) continue;
            if (string.IsNullOrEmpty(s.path)) continue;
            list.Add(s.path);
        }
        return list.ToArray();
    }
}
