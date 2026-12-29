# Demo one · Unity 3D 动作 RPG 演示项目

一个基于 **Unity 6（6000.4.2f1）+ URP** 的第三人称 3D 动作 RPG 演示项目，实现了角色控制、状态机战斗、敌人 AI、背包与装备、角色面板、地图传送、存档、主菜单与 HUD 等完整玩法闭环。

> 核心玩法代码全部位于 `Assets/Script/`，架构与阅读顺序见 [读代码指南.md](读代码指南.md)。

---

## 技术栈

| 类别 | 内容 |
|---|---|
| 引擎 | Unity 6000.4.2f1（Unity 6），URP 17.4 |
| 语言 | C# |
| 输入 | Unity Input System 1.19（`InputSystem_Actions.inputactions` + 自动生成的输入封装） |
| UI | UGUI 2.0、TextMesh Pro |
| 动画/表现 | Animator、Animation Rigging、Timeline、Particle System |
| 导航 | AI Navigation 2.0（NavMesh） |
| 序列化 | Newtonsoft Json 3.2.2 |
| 后处理 | Post Processing 3.5 |
| 其他 | FBX 导入工具、Visual Scripting、2D Sprite |

---

## 功能特性

### 1. 角色控制与相机
- `Player/PlayerControl.cs`、`Player/SimplePlayerMovement.cs`：读取 WASD/方向键移动输入，支持奔跑（Shift 开始、Ctrl 停止）、相反方向同时按下时优先响应先按方向。
- `Player/CameraControl.cs`：第三人称相机控制。
- `Player/PlayerDeathTeleport.cs`：角色死亡后的传送处理。

### 2. 状态机驱动的角色与战斗
- `Utils/StateMachine.cs` + `Base/StateBase.cs` + `Base/PlayerStateBase.cs`：泛型状态机，状态实例按类型缓存复用，避免切换时重复 `new` 和 `GetComponent`；提供 `EnterState<T>()`、`RestartCurrentState()`、`Stop()`。
- `Player/State/`：`PlayerIdleStates`、`PlayerMoveStates`、`PlayerHoverStates`、`PlayerAttackStates`、`PlayerHitStates`，以及 `CharacterStats` 属性计算。
- `Base/AttackData.cs`、`Base/AttackWindow.cs`：攻击数据与多段攻击判定窗口。
- `UI/DamageNumber.cs`、`UI/DamageNumberSpawner.cs`：伤害数字显示与对象池式生成。
- `Base/CharacterEquipment.cs`、`Base/CharacterVfx.cs`、`Base/PlayerModol.cs`：角色模型、装备与特效表现。

### 3. 敌人 AI 与刷怪
- `Base/EnemyBase.cs`、`Base/EnemyStateBase.cs`、`Enemy/HumanEnemy.cs`：敌人状态机（`HumanIdleState` / `HumanReadyState` / `HumanWalkState` / `HumanAttackState` / `HumanHitState`）。
- `Enemy/EnemyRespawnManager.cs`：敌人刷新与重生管理，支持按记录恢复敌人状态。

### 4. 背包与装备
- `Bag/BagWnd.cs`、`Bag/BagModel.cs`、`Bag/BagSlots.cs`、`Bag/BagKindButtons.cs`：背包窗口、物品数据、格子与分类切换。
- `Bag/ConsumableUse.cs`：消耗品使用逻辑。
- `Bag/BagCloseButtonForMenu.cs`、`Bag/UIWindowScaler.cs`：菜单场景下的背包关闭与窗口缩放适配。
- `Base/CharacterEquipment.cs`、`UI/EquipListItem.cs`：装备穿戴与列表展示。

### 5. 角色面板与 UI
- `UI/CharacterPanelUI.cs`、`UI/CharacterPreview.cs`：角色属性面板、装备切换与 3D 角色预览。
- `UI/HealthBarUI.cs`、`UI/PlayerHealthBarUI.cs`：敌人与玩家血条。
- `UI/QuickAccessButtons.cs`：常驻快捷按钮（背包/菜单等）。
- `UI/GameMenuController.cs`、`UI/MenuUI/`：主菜单与设置、角色、装备、成就等子菜单。

### 6. 地图与传送
- `UI/TeleportMapUI.cs`、`UI/MapZoomPan.cs`、`Scene/TeleportPoint.cs`：可缩放拖动的地图、传送点与传送面板。
- `Scene/HealPickup.cs`：场景回血拾取物。

### 7. 存档系统
- `Save/SaveManager.cs`：运行时自动创建并 `DontDestroyOnLoad` 常驻，使用 Newtonsoft Json 序列化。
  - 保存背包物品、角色血量与死亡状态、当前登场角色、玩家位置、敌人重生记录。
  - 存档版本迁移：`version 1`（按 itemid）→ `version 2`（按 uid，每件装备独立）。
  - 保存与读取时机包括退出游戏、切后台、背包变化和进入游戏场景；`SaveManager` 随场景加载自动读档。
  - 调试热键：`F6` 存档、`F7` 读档、`F8` 删档。

### 8. 架构与工程化
- `Base/Single/SingleTon.cs`、`Base/Single/SingleMono.cs`：纯 C# 单例与 MonoBehaviour 单例基类。
- `Base/Manager/GameManager.cs`：游戏启动初始化顺序（窗口系统、数据、存档）。
- `Base/Manager/WndManager.cs` + `Base/BaseWnd.cs`：窗口按需创建、缓存复用、统一开关；`Resources/Prefabs` 下的预制体与窗口类名一一对应。
- `Base/Manager/MonoManager.cs`：统一驱动状态对象的 `Update`。
- `UI/HudScaleFixer.cs`：多分辨率下将固定像素画布转换为按屏幕缩放，适配 HUD 布局。
- `UI/Editor/`：搭建场景与 UI 的一次性编辑器工具（BuildTool、CharacterPanelSetupTool 等）。

---

## 项目结构

```
.
├── Assets/
│   ├── Script/            # 核心玩法代码（Base / Player / Enemy / Bag / Save / Scene / UI / Utils）
│   ├── Scenes/            # Game.unity（游戏主场景）、GameStart.unity（主菜单）
│   ├── Resources/         # 角色、动画、UI、Prefab 等运行时加载资源
│   ├── Settings/          # URP 渲染与输入系统配置
│   ├── AE_Hong_Kong_Street/   # 第三方街道场景资源包
│   ├── JapaneseCity/          # 第三方日式城市资源包
│   └── ReversedAssets/        # City Builder Urban 2 美术资源
├── Packages/              # Unity 依赖包清单
├── ProjectSettings/       # 工程配置
├── 读代码指南.md           # 架构与代码阅读指南
└── README.md
```

---

## 如何运行

1. 安装 **Unity 6000.4.2f1**（或兼容的 Unity 6 版本）。
2. 用 Unity Hub 打开本项目文件夹，等待依赖包恢复和资源导入（首次导入 6GB+ 资源会比较慢）。
3. 在 `File → Build Profiles`（Unity 6 的 Build Settings）中，场景顺序为 `Assets/Scenes/GameStart.unity` → `Assets/Scenes/Game.unity`。
4. 从 `GameStart.unity` 运行进入主菜单，或直接打开 `Game.unity` 进入游戏场景。

### 操作说明

| 操作 | 按键 |
|---|---|
| 移动 | `WASD` / 方向键 |
| 奔跑 | `Shift`（`Ctrl` 停止奔跑） |
| 跳跃 / 攻击 / 交互 | 由 `InputSystem_Actions.inputactions` 中的 Input System 动作绑定 |
| 背包 | `B`（见 `QuickAccessButtons` / `BagWnd` 绑定） |
| 游戏菜单 | `ESC` |
| 存档 / 读档 / 删档 | `F6` / `F7` / `F8`（调试热键，可在 `SaveManager` 关闭） |

> 具体按键绑定可在 Unity 的 `Edit → Project Settings → Input System Package` 或 `Assets/InputSystem_Actions.inputactions` 中查看与修改。

---

## 资源说明

- `Assets/Script/` 为本项目的核心代码（约 50 个玩法脚本 + 编辑器工具）。
- `Assets/AE_Hong_Kong_Street/`、`Assets/JapaneseCity/`、`Assets/ReversedAssets/City Builder Urban 2/` 为第三方场景/美术资源包，用于场景搭建与视觉表现；`Assets/Resources/Tx/奔跑气流/PandaShaderV2 1.3/`、`Assets/Plugins/YSA Toon/` 为第三方插件/着色器资源。
- 由于包含大量美术资源，仓库体积较大，克隆和首次导入耗时较长，属正常现象。
- `Library/`、`Temp/`、`Logs/`、`UserSettings/`、`Build/` 等 Unity 生成目录已在 `.gitignore` 中排除。
