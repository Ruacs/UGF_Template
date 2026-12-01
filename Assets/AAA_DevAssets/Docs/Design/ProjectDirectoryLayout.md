# Unity 工程目录调整提案

**商城已完成首批迁移，其余目录待评审。** 商城的脚本、Prefab、商品配置和专用编辑器工具现位于 `Assets/GameMain/Modules/Shop`。下表保留迁移前的路径，可对照查看。商城美术和其他模块的位置仍是提案。

## 在 Project 窗口里会看到什么

编写提案时，调整前备份和工程的 `Assets` 都有 11 个一级目录。`GameMain` 从 16 个降到 15 个，移出的是 `Editor`。本提案把 `GameMain` 的日常入口收为以下 7 个。找首页打开 `App`，找商城打开 `Modules/Shop`，加活动或玩法分别打开 `Activities` 和 `SubGame`。

```text
Assets/
├── GameMain/
│   ├── App/          启动装配、流程、首页和全局表
│   ├── Framework/    模板对 GF 的扩展、子游戏契约、加载和池化
│   ├── Modules/      商城、奖励、排行等功能，各自收齐实现、UI 和配置
│   ├── Shared/       多处共用的 UI、音频、字体、语言和美术
│   ├── Activities/   六个活动，各自保留定义、实现和资源
│   ├── SubGame/      可选玩法，零示例时为空
│   └── Scenes/       Launcher、公共场景和现有 SubGame 场景入口
├── AAA_DevAssets/    文档、跨模块编辑工具、制作源和可回装演示包
├── Plugins/          第三方代码及其配套资源
├── Editor/           Spine 的项目设置
├── ProjectSettings/  UIEffect、UIParticle 的项目设置资产
├── Resources/        DOTween 的运行时设置
├── StreamingAssets/  随 Player 发布的 GF 资源及其他内置文件
├── Screenshots/      截图工具的输出位置
└── UnityMCP/         MCP 工具的日志位置
```

普通运行时代码继续使用现有程序集和 `Lokas` 命名空间。`GameEntry.*` 会装配具体模块，放在 `App`；`Framework` 收基础能力。`Modules/Shop` 等目录表示代码与资源归属，模块是否可独立卸载仍由实际依赖决定。

## Assets 一级目录映射（11 项）

| 现有目录 | 拟迁移位置 | 操作依据 |
| --- | --- | --- |
| `Assets/GameMain` | 原位，内部按下表迁移 | 自有运行时内容的主入口 |
| `Assets/AAA_DevAssets` | 原位 | 保留演示包分发目录和已有开发入口。归某个模块专用的编辑工具随模块迁移 |
| `Assets/AssetsPackage` | 拆到 `GameMain/Shared` 和所属模块后收起旧根 | 目前含 AnimationClip、Effects、Spine、UI。这里的素材被运行时引用，包括 HexaAway 公共依赖 |
| `Assets/youZhiAdCompent` | 拟整体移至 `Assets/Plugins/youZhiAdCompent` | 保留 SDK 内部目录及 Resources 相对键。进入 Plugins 可能改变 Unity 2022 预定义程序集的编译顺序，须先在副本验证 Editor、目标 Player 和 Android 后处理；失败则保留原位。项目侧适配放 `GameMain/Modules/Ads` |
| `Assets/Plugins` | 原位 | 保持 GF、DOTween、Spine 等上游代码与项目自己的框架扩展边界 |
| `Assets/Editor` | 原位 | Spine 源码指定了 `Assets/Editor/SpineSettings.asset` |
| `Assets/ProjectSettings` | 原位 | UIEffect、UIParticle 在此创建设置资产；工程根部的 `ProjectSettings/` 是另一个目录 |
| `Assets/Resources` | 原位 | 保留 DOTweenSettings 及其 Resources 加载方式 |
| `Assets/StreamingAssets` | 原位 | 单机 GF Package 的发布目标，普通业务素材由所属模块或 Shared 管理 |
| `Assets/Screenshots` | 保留工具默认位置 | 当前为空，截图工具有默认输出约定 |
| `Assets/UnityMCP` | 保留工具默认位置 | 当前仅有 Log 目录，MCP 的日志选项使用它 |

`AssetsPackage` 的具体分流建议如下。先以文件夹为单位迁移 Spine 骨骼、图集、材质及导入配置，再查序列化引用、逻辑键和动态加载。来源不明但正在使用的素材先保留原子目录，避免割裂依赖。

| 现有子目录 | 拟迁移位置 |
| --- | --- |
| `AnimationClip/tog_Switch` | `GameMain/Shared/UI/Animation/tog_Switch` |
| `Effects` | `GameMain/Shared/Effects/Art`，保留材质、Shader、纹理和特效 Prefab 的子目录 |
| `Spine/Shop`、`Spine/Main` | 分别归 `Modules/Shop/Art/Spine`、`App/UI/Art/Spine`。有跨模块使用的完整骨骼组归 `Shared/Art/Spine` |
| `Spine/Chest、Coin、Gift、RewardGiftBox` | 共用组归 `Shared/Art/Spine/{原组名}`，只由奖励模块使用的组归 `Modules/Reward/Art/Spine/{原组名}` |
| `UI/Common、DemoUISprte、Game/BlockMatch` | 默认保留相对子树放入 `GameMain/Shared/UI/Art/Imported/`。经依赖核对属于单个功能的完整图集归模块；经确认仅供制作用的源图归 `AAA_DevAssets/ArtReferences`。已出现在演示包依赖中的 BlockMatch 图集按共享运行时素材处理 |

上表 `Modules`、`App`、`Shared` 的简写均从 `Assets/GameMain/` 起算。引用方尚未判明的图集，最终去向以迁移前的资产清单为准。

## GameMain 一级目录映射（15 项）

| 现有目录 | 拟迁移位置 | 内容 |
| --- | --- | --- |
| `Activities/` | 原位 | Collector、GridSearch、Race、SeasonPass、StageChallenge、WinStreak；各活动私有页面和资源仍随活动，零示例默认启用数为 0 |
| `SubGame/` | 原位 | 玩法专属代码、Prefab、UI 和注册清单。HexaAway 继续按需导入 |
| `Scenes/` | 原位 | GameLauncher、MainScene、GameScene 和 `SubGame/{玩法}`。保留示例工具识别的第二个资产根；零示例 Build Settings 只启用 Launcher 和 MainScene |
| `Scripts/` | 按后表拆至 App、Framework、Modules、Shared | 撤销业务代码统一放 Scripts 的入口 |
| `CustomComponents/` | 按功能与职责拆分 | Shop、Task 和 Rank 已归 `Modules`，其余目录见下表 |
| `UI/` | 按页面归属进入 `App/UI`、`Modules/{功能}/UI` 或 `Shared/UI` | 收齐同一页的脚本、Prefab 和私有素材 |
| `ScriptableObjects/` | 模块配置归 `Modules/{功能}/Data`；全局装配归 `App/Config` | 全局 Catalog 和玩法聚合索引由 App 持有 |
| `Configs/` | `DefaultConfig.txt → App/Config`；三个 GF 工具 XML → `AAA_DevAssets/Editor/Build/Config` | 同步 GF 的编辑器配置路径和默认配置的运行时加载路径 |
| `DataTables/` | `App/DataTables/` | UIForm、Scene、Entity、Sound、NameDataEN 的文本和二进制成对迁移 |
| `Audio/` | `Shared/Audio/` | Mixer、Music、Sound 保持一个全局音频入口和现有 SoundId |
| `Fonts/` | `Shared/Fonts/` | TMP 字体、渐变、材质；更新字体解析及制作工具路径 |
| `Localization/` | `Shared/Localization/` | 保留每种语言目录、键和本地化图片相对路径 |
| `Entities/` | `Shared/Effects/Entities/` | 当前仅有 Effect 组；同步实体表和 `GetEntityAsset` 对现有逻辑名的解析 |
| `GuideMask/` | `Modules/GuideMask/` | 脚本、Prefab、UI 和模块自带的 GuideMask 场景一起迁移 |
| `Rendering/` | `Shared/Rendering/` | URP 资产整体移动，核对 Graphics/Quality Settings 中保存的引用 |

## Scripts 的全部 18 个子目录

| 现有目录 | 拟迁移位置 |
| --- | --- |
| `Base` | `GameEntry*.cs → App/Bootstrap`；`TMPFontProjectHost → App/Integrations/TMPFont` |
| `Common` | `GameEnums.cs → Framework/SubGame`（保持文件与枚举值）；DOTween 序列、动画组件与其 Editor → `Shared/Animation` |
| `Component` | 广告 → `Modules/Ads`；ObjectPool → `Framework/ObjectPool`；存档设施及通用存档接口 → `Framework/Save`，体力、定时奖励等具体存档模型归各自模块；子游戏基类 → `Framework/SubGame`；装配用 GameManager、DefaultGameManager 与 CustomConfigComponent → `App/Bootstrap`；PreDownLoadManager → `Framework/Resource` |
| `Config` | Base → `Framework/Config`；Avatar、Prop、Reward 的配置类型 → 对应 `Modules/{功能}/Data`，与配置资产同域 |
| `CustomEvent` | 公共事件基类、Timer、Value、Void → `Framework/Event`；GameStateChanged → `Framework/SubGame`；OnClaimRewards → `Modules/Reward` |
| `DataTable` | 生成的 DR 类型 → `App/DataTables/Generated`；二进制读取和 DataTable 扩展 → `Framework/DataTable` |
| `Definition` | Constant 系列 → `Framework/Constants`；表对应的 EntityId、SoundId → `App/DataTables/Generated`；VFX 定义 → `Shared/Effects` |
| `Entity` | Core 的通用实体/扩展 → `Framework/Entity`；特效实现与 UIEffect → `Shared/Effects/Scripts` |
| `Extension` | 当前为空，不预建目标目录 |
| `Localization` | JSON/XML Helper 与扩展 → `Framework/Localization`；生成及手写的 LocalizationKeys → `Shared/Localization/Keys` |
| `Procedure` | `App/Procedure`，保留现有流程顺序和 Launcher 序列化类型名 |
| `QuadTree` | `Framework/Spatial` |
| `ScriptableObjects` | 当前为空，不预建目标目录 |
| `Sound` | `Framework/Audio` 中的 GF 声音扩展；音频文件归 Shared/Audio |
| `SubGame` | 加载器和运行时注册表 → `Framework/SubGame`；具体玩法仍归 `GameMain/SubGame` |
| `Tool` | RoundedTiledSpriteSizeBinder、SpriteFillController、ToggleButton → `Shared/UI/Widgets` |
| `UI` | Panel、Widget 按下表归属；UI State → `Shared/UI/State`；通用 GF 窗口基类、分组和扩展 → `Framework/UI`；UIFormId 及范围定义 → `App/DataTables/Generated` 和 `App/DataTables`；ActivityEntryLauncher → `Modules/ActivitySystem/UI`；本地化图片组件 → `Shared/Localization` |
| `Utility` | AssetUtility、ResourceExtension、CustomJsonConfigLoader → `Framework/Resource`；SubGame 清单、索引类型与注册表 → `Framework/SubGame`；奖励交易和数量工具 → `Modules/Reward`；UI、RectTransform 工具 → `Shared/UI`；LookAtCamera → `Shared/Rendering`；NameProvider → `Shared/Localization`；数字格式和 Singleton → `Framework/Common`；YZLogHelper → `App/Integrations` |

## 功能、页面和配置怎样归到一起

| 现有 CustomComponents 子目录 | 拟迁移位置 |
| --- | --- |
| `Shop、TaskSystem、Rank` | 已归 `Modules/Shop`、`Modules/Task`、`Modules/Rank`。公共通关事件位于 `Scripts/CustomEvent` |
| `ActivitySystem、ComboSystem、FloatingText、FlyItemUI、RedDot、TestModeComponent` | 待分批整理。六个具体活动继续在 `Activities` |
| `BuiltinView` | `App/BuiltinView`，启动内置视图、Prefab 和字体一起移动 |
| `TMPFontSystem` | 当前为空；TMPFont 项目适配归 App/Integrations，字体资源归 Shared/Fonts |

| 现有页面、组件或 SO | 拟迁移位置 |
| --- | --- |
| 首页、设置、语言、通用游戏流程页（Game、Fail、Revive、GameOver）、Loading、NewClue | `App/UI/{页面}/`；同一页面的 partial 脚本和 Prefab 一起放。当前只有脚本的页面保留现状 |
| Shop、BeginnerPack、NoAdsPack、WelcomePack、GiftPack 基类；商城布局、图集、商城配置 | `Modules/Shop/Scripts/UI/Panels` 放页面脚本，`Modules/Shop/UI/Panels` 放页面 Prefab。其他商城布局、图集和配置分别归 `UI`、`Art`、`Data`。Shop 专用 Editor 随模块进 `Modules/Shop/Editor` |
| Ranking、RankTips、SettlementRank、排行专用 Widget 和 RankTargetConfig | 页面和 Widget 已归 `Modules/Rank` 中的脚本及 UI 目录。`RankTargetConfig.asset` 继续从全局配置目录预加载 |
| ClaimRewards、奖励控件、通用奖励配置和宝箱配置 | `Modules/Reward/UI`、`Data`；仅供排行发奖的配置归 `Modules/Rank/Data` |
| AdsUnavailable、AddPower、Profile、GetProps、ItemsTween | 分别归 `Modules/Ads`、`Modules/Power`、`Modules/Avatar`、`Modules/Prop`、`Modules/FlyItemUI` 下的 UI；对应的 Avatar、Prop 配置资产也随模块 |
| Prompt、Selection、通用 Rules 脚本，按钮、Toggle 和多处共用的 Widget | `Shared/UI`。活动专用 Widget 随活动；跨活动素材保留 `Shared/UI/Art/ActivityShared` |
| `UI/UIPanel、UIPrefabs、Textures、Common` | 页面 Prefab 随上面列出的页面；Avatar、Shop、Rank、Reward、Prop 专用资源随模块；首页专用资源归 `App/UI`，其余共用资源归 `Shared/UI` |
| `UI/Template`、`UI/UIToolkit/Main.uxml` | 生成器的 Prefab 模板 → `AAA_DevAssets/Editor/UI/Templates`；Main.uxml → `App/UI`，保留引用并核查使用入口 |
| `ScriptableObjects/ActivitySystem`、`SubGameAssetRegistryConfig.asset` | `App/Config/ActivitySystem`、`App/Config/SubGame`。活动启用项和已安装玩法由此装配 |
| `ScriptableObjects/TMPLanguageEntries`、`TMPLanguageFontConfig.asset` | `Shared/Fonts/Config`；语言条目、字体配置与 TMP 运行时适配同时核对 |
| `AAA_DevAssets/Editor` | Build、DataTable、跨模块 UI 工具、Toolbar、示例管理和集成测试保留；Shop、Reward 专用 Inspector/布局工具与 FlyItem 专用 Drawer 回各模块 Editor |
| `AAA_DevAssets` 其余内容 | Docs、Tools、ArtReferences、制作字体源、LocalizationImage、`SamplePackages~` 原位。运行时字体仍走 Shared/Fonts |

例如，商城迁移前的 `CustomComponents/Shop/Scripts/ShopComponent.cs`、`Scripts/UI/Panel/ShopUIPanel*.cs`、`UI/UIPanel/ShopUIPanel.prefab`、`ScriptableObjects/Shop/ShopCatalog.asset` 现已归到同一个 `Modules/Shop/`。开发者从该目录能找到功能入口、页面和数据。公共注册表里仍有 Shop 的注册记录。

## 迁移会影响什么，怎样验收

1. **先封存可回装的旧基线。** 保留当前工程快照、旧版演示包及同名 JSON。在隔离副本用旧布局回装一次，再迁公共文件。Unity 移动资源时保留 GUID。现有导入器同时校验公共依赖 GUID 和物理路径，旧 HexaAway 包记录了 27 个依赖，包括 BlockMatch 图集和公共道具按钮。迁移后从已装演示的副本导出一套新版包和 JSON，保留旧包供旧模板使用。
2. **先迁脚本和功能目录，再迁按路径加载的资源。** 核对场景、Prefab、SO 的脚本引用，保留 `Editor` 编译边界和类型名。广告 SDK 单独一批，Android 构建模块可用时验证编译、SDK 资源和构建回调；macOS 编辑器通过只能证明桌面这条路径。
3. **先让加载器认得新地址，再移动页面和配置。** 当前 `AssetUtility.GetUIFormAsset` 对活动和玩法有专门路由，其余窗口统一拼 `UI/UIPanel`；全局 SO 也有统一回退路径。保留 UIFormId、逻辑名和现有活动/玩法路由，为迁走的公共与模块页面、全局 SO 提供明确的逻辑名到资产地址映射，并同时更新加载器、UI 生成器、数据表生成目录、包注册和恢复用的固定路径、GF 构建配置与规范文档。用真实加载路径验收，直接拖在 Inspector 上能显示只覆盖序列化引用。
4. **用两种安装状态发包。** 零示例验证两张启动场景、主玩法 None、六个活动保留且默认关闭、主菜单和设置；回装验证重复导入、进入、暂停、恢复、重启、返回和再次进入。两种状态都走标准 Build Settings，重建包并启动 Player。最后恢复主工程为零示例。若某批失败，恢复该批资源及配套注册、生成物和资源包，再比对上一个已验证状态。

本轮拟调整物理归属和路径。程序集拆分、HybridCLR、修改活动启用默认值另行讨论。
