using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

/// <summary>
/// 主菜单
/// </summary>
public class MainMenuUI : UIBase<MainMenuUI>
{
    public List<MenuButtonConfig> configs = new List<MenuButtonConfig>();

    protected override void Awake()
    {
        base.Awake();

        int bound = 0;
        foreach (var config in configs)
        {
            if (config.button == null)
            {
                Debug.LogWarning("配置里有一个按钮为空");
                continue;
            }

            if (config.actionType == MenuActionType.None)
            {
                Debug.LogWarning($"{config.button.name} 未配置行为，按钮不响应");
                continue; // 不挂监听，点了没反应
            }

            var cfg = config; // 闭包捕获
            config.button.onClick.AddListener(() => OnButtonClick(cfg));
            bound++;
        }
        Debug.Log($"[菜单] MainMenuUI 绑定完成，可用按钮 {bound}/{configs.Count} 个");
    }

    protected override void Start()
    {
        base.Start();
        Enter();
    }

    void Update()
    {
        
    }

    private void OnButtonClick(MenuButtonConfig config)
    {
        Debug.Log($"[菜单] 点击了 {config.button.name} → 动作 {config.actionType}");

        switch (config.actionType)
        {
            case MenuActionType.OpenSubMenu:
                // 先校验，校验不过直接 return，不播 Exit
                if (config.subMenuUI == null)
                {
                    Debug.LogWarning($"{config.button.name} 的次级菜单未配置，按钮不响应");
                    return;
                }

                var ui = config.subMenuUI.GetComponent<IUI>();
                if (ui == null)
                {
                    Debug.LogWarning($"{config.subMenuUI.name} 没有实现 IUI，按钮不响应");
                    return;
                }

                // 校验通过才播 Exit，动画结束后 Enter
                Exit(() => ui.Enter());
                break;

            case MenuActionType.OpenWnd:
                Exit(() =>
                {
                    WndManager.Instance.OpenWnd<BagWnd>();
                    BagWnd.IsOpen = true;
                });
                break;

            case MenuActionType.LoadScene:
                if (string.IsNullOrEmpty(config.sceneName))
                {
                    Debug.LogWarning($"{config.button.name} 没填场景名，按钮不响应");
                    return;
                }
                BagWnd.IsOpen = false;
                // 切场景前复位暂停与 UI 状态，否则新场景会因为 Time.timeScale 还是 0 而“卡住”
                Time.timeScale = 1f;
                if (UIManager.Instance != null) UIManager.Instance.ResetUIState(true);
                // 切场景前存一次档：这是离开当前场景前最后一个能拿到完整数据的时机
                if (SaveManager.Instance != null) SaveManager.Instance.SaveGame();
                // 直接加载，不等 Exit 动画
                SceneManager.LoadScene(config.sceneName);
                break;

            case MenuActionType.QuitApp:
                // 直接退出，不等 Exit 动画
                Application.Quit();
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#endif
                break;

            case MenuActionType.OpenCharacterPanel:
                // 打开 / 关闭角色面板（面板是场景里预先做好的，脚本只切换显隐）
                if (CharacterPanelUI.Instance != null)
                {
                    CharacterPanelUI.Instance.Toggle();
                }
                else
                {
                    Debug.LogWarning("场景里没有角色面板（找不到 CharacterPanelUI），"
                                     + "可以先运行菜单 Tools/角色面板/在 Game 场景创建角色面板");
                }
                break;

            case MenuActionType.None:
            default:
                break;
        }
    }
}
