using System;
using UnityEngine;
using UnityEngine.UI;

public enum MenuActionType
{
    None,          // 未配置，不响应
    OpenSubMenu,   // 打开次级菜单（覆盖在当前场景上的 UI）
    OpenWnd,
    LoadScene,     // 加载场景
    QuitApp,       // 退出进程
    OpenCharacterPanel,   // 打开角色 / 装备面板
}

[Serializable]
public class MenuButtonConfig
{
    public Button button;
    public MenuActionType actionType = MenuActionType.None;
    // OpenSubMenu 用
    public GameObject subMenuUI;
    // LoadScene 用
    public string sceneName;
}
