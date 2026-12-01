# GF Template

这是一个基于 Unity Game Framework 的多子游戏示例模板。它用于演示通用系统与具体玩法的边界、资源域、UI/场景注册和配置加载方式。

本文档优先帮助新成员把工程跑起来；新增功能前，请先确认你维护的是“当前样例”还是“下一代模板目标”。两者不能混为一谈。

## 首次运行

1. 使用 Unity `2022.3.62f3c1` 打开工程。首次拉取工程时，Package Manager 中的 Git URL 包需要本机可用的 Git。
2. 等待 Unity 完成 Package 导入，并先处理 Console 中的编译错误；不要在编译未完成时修改 Prefab 或场景。
3. 打开 `Assets/GameMain/Scenes/GameLauncher.unity`，它也是当前 Build Settings 的第一个场景。
4. 进入 Play Mode。正常路径应为启动预加载，再进入主菜单；从主菜单可进入已注册的子游戏。
5. 默认主玩法为 None。零示例时可打开公共菜单和设置，玩法入口随安装状态显示。

如果资源、UI 或配置没有加载，不要先在业务代码中硬编码路径。先查看 [注册映射](Assets/AAA_DevAssets/Docs/Framework/RegistrationMap.md) 和 [当前样例新增子游戏流程](Assets/AAA_DevAssets/Docs/Framework/SubGame/Integration.md)。

## 从哪里开始阅读

从[开发文档导航](Assets/AAA_DevAssets/Docs/README.md)进入。框架能力按模块拆分；具体活动和玩法说明跟随所属模块；示例、设计草案及历史记录分别归档。

- [框架模块](Assets/AAA_DevAssets/Docs/Framework/README.md)：UI、本地化、TMPFont、流程、活动、子游戏及其他公共能力。
- [UI 制作流程](Assets/AAA_DevAssets/Docs/Framework/UI/PageWorkflow.md)、[复用目录](Assets/AAA_DevAssets/Docs/Framework/UI/ReuseCatalog.md)、[验收](Assets/AAA_DevAssets/Docs/Framework/UI/Validation.md)。
- [跨模块注册映射](Assets/AAA_DevAssets/Docs/Framework/RegistrationMap.md)、[示例](Assets/AAA_DevAssets/Docs/Samples/README.md)。
- [通行证业务与页面](Assets/GameMain/Activities/SeasonPass/Docs/README.md)。
- [框架规范](GF_FRAMEWORK_TEMPLATE_GUIDELINES.md)、[Agent 工作边界](AGENTS.md)、[UIAgent 任务入口](.agents/skills/ui-agent/SKILL.md)。

## 当前样例与目标模板

`GF_FRAMEWORK_TEMPLATE_GUIDELINES.md` 定义模板约束。当前已实现 `GameEntry.SubGames`：GameManager 持有显式管理器列表，公共路由通过游戏提供的场景键与 Procedure 类型进入玩法。少量强类型快捷入口放在所属子游戏的 partial GameEntry 中，不再由公共入口依赖具体游戏。

因此：

- 维护现有样例时，以代码、Unity 配置、资源注册表和 `Assets/AAA_DevAssets/Docs/Framework/SubGame/Integration.md` 为准。
- 新建模板或改造公共机制时，以 `GF_FRAMEWORK_TEMPLATE_GUIDELINES.md` 为准。
- 两者冲突时，记录差异并确认后再改；不要仅为了让文档“看起来一致”而移动资源或重构运行时代码。

## 示例子游戏与新项目初始化

新项目从零示例开始。六个活动的源码、页面和配置保存在 `Assets/GameMain/Activities/`，默认活动 Catalog 为空。需要启用活动时，在全局 `ActivityModuleCatalog` 添加对应定义并配置玩法来源。

需要 HexaAway 演示时，在 `Tools/Template/Sample SubGames` 选择交付的 `.unitypackage`。同名 `.unitypackage.json` 与包放在一起。导入后在 Launcher 的 GameManager 将主玩法设为 HexaAway。回到零示例时先导出当前版本，再通过同一工具移除并选择 None。[示例包说明](Assets/AAA_DevAssets/Docs/Samples/SamplePackages.md)

## 单机发包

打开 `File > Build Settings`，切换到已安装支持模块的目标平台，点击 `Build`。工程会先构建该平台的 GF Package。默认资源输出为工程内的 `Builds/GFResources/`。版本表和资源文件通过校验后才发布到 `Assets/StreamingAssets/`，随后生成 Player。每次切换目标或改变示例安装状态后重新构建。

## 目录速览

```text
Assets/GameMain/Scripts/                 公共入口、契约、流程和路径工具
Assets/GameMain/Modules/{Shop,Task,Rank}/ 功能实现、页面及模块专用资源
Assets/GameMain/CustomComponents/        活动宿主、启动视图、公共表现组件等
Assets/GameMain/Activities/              具体活动、页面及私有配置
Assets/GameMain/SubGame/{GameName}/      子游戏脚本和专用资源域
Assets/GameMain/Scenes/SubGame/          子游戏场景
Assets/GameMain/Audio/{Sound,Music}/     全局音频入口
Assets/GameMain/ScriptableObjects/       全局框架配置和注册表
Assets/AAA_DevAssets/ArtReferences/UI/   未发现运行时引用的历史 UI 参考图
Assets/AAA_DevAssets/Docs/               新人指南、开发规范补充及验证记录
Assets/AAA_DevAssets/Tools/              外部辅助脚本（如 PowerShell MCP 连接）
Assets/AAA_DevAssets/SamplePackages~/    示例包及校验清单（Unity 忽略导入）
Assets/AAA_DevAssets/Editor/             Unity 编辑器工具与测试
Backups/                               本机操作恢复点，不放入 Assets
```

子游戏专用 UI 的目标位置是：

```text
Assets/GameMain/SubGame/{GameName}/Scripts/UI/
Assets/GameMain/SubGame/{GameName}/UI/
```

## 交付给其他开发者

完整模板 ZIP 应包含 `Assets/`（连同 `.meta` 及 `SamplePackages~/` 的真实文件）、`Packages/`、`ProjectSettings/`、项目 AI Skills `.agents/skills/`（包括项目工作流与 UIAgent），以及根目录的 `README.md`、`AGENTS.md`、`GF_FRAMEWORK_TEMPLATE_GUIDELINES.md`。通常不包含 `Library/`、`Temp/`、`Logs/`、`UserSettings/`、`Backups/`、IDE 缓存和生成的 `.csproj` / `.sln`。发送前另行审查 SDK Key、服务地址等产品私有配置。

用文件管理器或压缩工具打包，并检查 ZIP 内确实包含 `SamplePackages~/`；不要使用 Unity 的 Export Package 代替完整工程压缩，因为被 Unity 忽略的目录不会随资源导出。示例目录内的 `SampleSubGames-*.zip` 只是两个玩法包和说明的合集，**不是完整模板工程**。

## 不要踩的 Unity 资源坑

- 不要删除、重新生成或在资源管理器中单独移动 `.meta` 文件。
- 移动场景、Prefab、ScriptableObject 等资源优先在 Unity Editor 内完成。
- `UIForm.txt`、`UIForm.bytes` 与 `UIFormId.cs` 是同一条生成链；修改后必须同步生成，不要只改其中一个。
- 子游戏资源通过逻辑资源键和注册表加载，业务代码不要拼接 `Assets/GameMain/...` 路径。

详细规则见 [Getting Started](Assets/AAA_DevAssets/Docs/GettingStarted.md)。
