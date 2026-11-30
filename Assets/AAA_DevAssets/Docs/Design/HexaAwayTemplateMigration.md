# HexaAway 功能同步到 UGF Template 的迁移方案

将 HexaAway 已实现的活动、测试模式、商店、领奖和 Fly Item 同步到 UGF Template。模板提供通用能力和可运行的示例配置，活动名称按玩法命名。两个工程均使用 Unity `2022.3.62f3c1`。

| 项目 | 基线 |
| --- | --- |
| 来源 | 同级目录 `hexaAway`，提交 `435f65dd` 上的当前工作区。检查时有未提交的代码、配置、图集和测试，包括移动、删除和新文件。同步使用检查时的工作区内容。 |
| 目标 | `UGF_Template`，`origin/main` 的 `fcdb306`，迁移分支 `codex/hexaaway-template-sync`。 |
| 交付 | 六个通用命名的活动，奖励与 Fly Item 链路，商店，测试窗口及构建隔离，对应配置、资源、生成物、测试和使用文档。任务、红点、首页、结算与退出提示按直接依赖接入。 |
| 模板边界 | 公共层通过已有的子游戏注册、进度及结算事件接口工作。HexaAway 的道具发放由示例玩法适配，主题美术和运营配置按配置接入。模板提交使用示例配置和有权再分发的素材。 |

## 1. 活动公共命名

首页入口、开始和结束弹窗、规则页、测试页、Inspector 标签以及模板说明使用同一套公共名称。模板默认示例的可见标题图、图标、按钮和规则文案一起核对。主题皮肤可作为接入方的配置，模板示例用能说明玩法的中性文案和素材。

| 当前模块 | 模板公共类型和目录 | 中文名称 | 英文名称 | UIForm 区间 |
| --- | --- | --- | --- | --- |
| SeasonPass | `SeasonPass` | 赛季通行证 | Season Pass | 300–319 |
| Race | `Race` | 竞赛 | Race | 320–339 |
| Collector | `Collector` | 收集活动 | Collection Event | 340–359 |
| WinStreak | `WinStreak` | 连胜挑战 | Win Streak | 360–379 |
| Mining | `GridSearch` | 格子探索 | Grid Search | 380–399 |
| GalaxyChallenge | `StageChallenge` | 闯关挑战 | Stage Challenge | 400–419 |

### 改名落点

- 按上表统一模块目录、源码文件、类型、命名空间段和测试名。源工程的闯关挑战当前放在 `Activities/Challenge`，迁移前的模板放在 `Activities/GalaxyChallenge`。迁移统一落到 `Activities/StageChallenge`。用 Unity 资产操作迁移已有目录和资源，保留可复用资产的 GUID。重命名 Unity 组件时同步脚本名、类名与类型引用，用序列化兼容标记处理确实改名的字段或类型，并验证导入读回。
- 页面逻辑名、Prefab 名、Catalog 的 `m_AssetName` 和 `m_PrefabAssetPath`、UIForm 行与枚举同步改名。模块内页面键继续使用 `start`、`main`、`details`、`end`、`interval` 等现有取值。模板页面注册采用统一逻辑名。
- 将 `GalaxyChallenge.*`、`Mining.*`、`Activity.Entry.*` 下的主题化键和对应显示文案映射到新模块名，逐项核对翻译、生成的 `LocalizationKeys`、Prefab 文本和图片引用。格子探索的规则可表述为“开启格子、找齐目标、领取奖励”，工具、目标类型和配图由配置提供。模板默认配置资产名称使用 `Default`、`Variant01` 等中性名称。
- 同步扫描 `MainUIPanel`、`ActivityEntryLauncher`、`QuitUIPanel`、结算适配、活动测试注册、编辑器安装器、资源收集规则、文档和测试。在入口路由、图标键、红点和分析事件里逐项区分可重命名标签与已被外部消费者使用的稳定键。

### 模板配置和身份

- 六个活动的 `ModuleId` 为 `season_pass`、`race`、`collector`、`win_streak`、`grid_search` 和 `stage_challenge`。格子探索道具使用 `GridSearch` 作用域和 `grid_search.pickaxe`。闯关挑战入口为 `stage-challenge`，模板实例为 `stage_challenge_default`。赛季通行证示例为 `season_pass_default`。
- 模板创建自己的活动进度和奖励回执。格子探索及闯关挑战使用新的存档域，赛季通行证使用新的期次。之前用迁移版模板做过验证时，请用新测试档检查三个活动。
- 赛季通行证直接读取奖励 SO 与带时区的日期，示例时间为 2026-01-01 至 2030-01-01。格子探索直接读取当前关卡配置和保存的落位。商店使用礼包列表、独立商品分区和 Product Config。

## 2. 注册与资源

| 项目 | 迁移前差异 | 合并方式 |
| --- | --- | --- |
| 活动来源 | 两边各登记六个活动。目标 Definition 当前均为 `Game`，目标 HexaAway 管理器发出的结算来源为 `HexaAway`。模板当前只发布胜利事实。 | 配置示例活动的来源与已安装示例发出的事实一致。通用宿主继续依赖显式来源。失败、主动退出、重开由结算链路按来源发出，稳定 `FactId`，同一对局的同一次结果只发一次。 |
| 领奖接收器 | 目标 Launcher 配置 `LogActivityRewardReceiver`，来源使用 `GameActivityRewardReceiver` 与分批奖励回执链。 | 在余额、限时权益及示例道具都可按作用域发放后切换接收器。发放以模板自己的回执去重。 |
| 通用 UI | 目标已有商店 Prefab，缺 `109` 注册。目标 `104` 为 `SignInUIPanel`，源 `104` 为 `PropAcquireUIPanel`。两边 `202` 均属 `Dialog`，领奖页 `212` 在目标为 `Default`、源为 `Dialog`。 | 注册 `109` 后验证首页入口。目标 `104` 留给原注册，依赖道具获取页时选择空闲公共 ID 并逐项更新调用。按新飞行栈验证 `212` 调整至 `Dialog` 后，旧阻断遮罩、结算、排序和返回流程均可用。礼包 `114–116` 随商品与页面接通后注册。 |
| 活动 UI | 目标已有区间。来源新增 `303/304` 通行证开始与结束、`323` 竞赛结果、`341/342` 收集规则与开始。 | 确认空闲后按原号追加五行。格子探索沿用 `380–383`，闯关挑战沿用 `400–404`。同时更新 Definition、文本表、`.bytes`、`UIFormId.cs`、`UIFormIdRanges.cs` 和 Prefab。 |
| GUID 和资源路径 | Race 的 `RaceMainUIPanel.prefab` 两边同路径异 GUID。目标 WinStreak 的 `TowerView.prefab` 对应来源 `TowerView_demo.prefab` 的 GUID，源正式 `TowerView` 使用另一个 GUID。活动和商店 Prefab 还引用源工程图集。 | 使用目标 GUID 对应目标现有引用，按需要迁移内容或追加新 Variant，并映射来源侧的 GUID 与 Sprite fileID。对复用 GUID 的同名覆盖、移动路径及新资产逐项核对。依赖来自源产品图集时拆出可复用切片或为模板使用中性替代素材。 |
| 音效和粒子 | 来源新增 `GoldArrivalEffect`、`PropArrivalEffect`、`RewardAppearanceStar`（Entity `30002–30004`）。Sound 部分新行空闲，部分同 ID 的目标行仍映射旧音效。 | Entity 追加已核对的行及资源。Sound 按用途映射，已有调用保留对应效果，真正不同用途的新声音占用空闲 ID。同步 Sound/Entity 文本、二进制、ID 代码、实际资源路径和资源收集。 |
| 字体与资源收集 | 活动和商店依赖图集、Spine、TMP 样式、字体及语言图片。两个工程共用 TMPFont UPM 版本，目标清单还有自己的包。 | 依赖从 Catalog、Prefab、Asset 和运行时逻辑键回溯到实际导入资产。TMP 脚本从 UPM 解析。修改资源收集和已有索引的对应项，并用资源包加载验证。 |

[目标 UIForm](../../../GameMain/DataTables/UIForm.txt) · [目标 Launcher](../../../GameMain/Scenes/GameLauncher.unity) · [活动目录资产](../../../GameMain/ScriptableObjects/ActivitySystem/ActivityModuleCatalog.asset) · [注册映射](../Framework/RegistrationMap.md)

## 3. 实施批次

迁移按以下批次检查。依赖关系为奖励与经济 → 领奖与 Fly Item → 商店和活动；测试窗口基础可在相邻批次接入，各业务测试页随模块完成。

### 批次 0 · 保留迁移基线

- 从目标 `fcdb306` 留基线点。从源工作区纳入已确认的本地改动，以提交号、文件清单、内容校验值及资源 GUID 固定每批的输入。登记来源的移动、重命名和已删除资产，逐项识别在目标的对应资产。
- 用目标 `GameLauncher` 跑一次编译、主菜单、进入 HexaAway 和返回首页。保留基础 Console、UI 注册和资源收集结果。记录已有测试的失败，供后续批次对照。
- 标注每批需要 Unity Editor 操作的 Prefab、SO 和场景，以及有待接入方提供的 SKU、渠道 SDK、服务器配置和素材。

### 批次 1 · 奖励定义与发放

- 合并 `ScriptableObjects/Reward` 下的资源定义与 Catalog、`RewardQuantityUtility`、`CommonRewardTransaction`、预加载和保存模块。配置金币、体力、限时权益、宝箱与示例玩法道具，按来源作用域定位对应接收器。
- 核对目标已有 `RewardDataBase`、旧奖励包与活动/签到/结算调用。保留目标已用的定义引用、资源键、限时权益单位和同笔交易回执能力。整批校验失败时释放临时状态，重复回执及并发重试只发放一次。
- 验证模板奖励目录、奖励包与宝箱引用。使用现有测试覆盖权限、余额、已领取、限时权益和无对应玩法接收器的分支。

### 批次 2 · 领奖页和 Fly Item

- 合并 `CustomComponents/FlyItemUI` 与 `RewardFlightUIPanel`、`ClaimRewardsUIPanel`、Reward Widget 和宝箱表现。按来源同步纯图标、左右图文、上下图文 Variant，金币 Spine、落点和亮相粒子以及对应用途的音效。
- 普通奖励走公共预设；格子探索、局内道具保留独立落点或表现参数。对接首页顶栏、关闭按钮及公共锚点。以实际到达驱动余额和后续弹窗，页面关闭或切场景取消播放；视觉取消后复核业务入账状态。
- 将依赖奖励 UI 的模板原调用点逐一接入，验证入口、领取状态、余额刷新、同组弹窗排序、不同屏幕比例与对象回收。

### 批次 3 · 商店

- 更新 `CustomComponents/Shop`、`ScriptableObjects/Shop`、商店与礼包页面、首页页签及必要红点。从 `bundles` 和 `singleSections` 读取目录。各商品显式配置展示类型、限购和权益条件，SKU 与回退展示价格由 Product Config 提供。
- 接入免费与广告领取、冷却、限购、固定 48 小时欢迎礼包及服务器 `EnableShop` 开关。对应配置进入目标已有服务器配置分层。保留已用的限购与欢迎礼包时间键，验证重启、离线和已到期行为。
- 商品 ID、SKU、限购记录键和支付渠道按目标逐项映射。模板示例使用可验证的本地或测试支付配置，真实 IAP 用目标渠道沙盒验收。处理成功、取消、待定、恢复和发货失败重试。

### 批次 4 · 活动与公共名称

- 先完成两个主题化模块的目录和类型迁移，以及公共文字、资源键和引用映射，再合并六个 Definition、各活动配置、公共宿主和主页接入。参考源代码中的变体选组和周活动边界。样例以明确的本地时间配置演示，跨时区和排他边界单独验证。
- 开始、结束、结果弹窗按来源交互顺序接到首页队列。以成功打开页面确认提示，加载失败和取消保留状态。通行证示例档期在配置资产中维护，项目可用自身运营日期和期次 ID 替换。
- 汇总各活动所需的报名、进度、结果、领取、退出回退、跨期恢复和首页红点。任务、广告判断、结算和退出提示仅合并验收所需调用，保留目标其他行为。

| 活动 | 合入的主要行为 | 单项验收 |
| --- | --- | --- |
| 赛季通行证 | 结算钥匙进度、首页钥匙飞行、开始/结束页、Gold Pass、期末银行结算 | 已付费和免费档分别验收。关闭结束弹窗或发奖失败时保留待结算，成功后只结算一次。 |
| 竞赛 | 按期选内容组、报名后的独立赛时、名次角标、结果页和领奖后再报名 | 待领取时保留上一场结果。领奖后同一期可再次报名，两场回执独立，旧场回执仍可去重。 |
| 收集活动 | 周一切期、固定内容组、首页奖励入口、规则和开场页、里程碑领奖 | 连续可见时周一照常切期；达成里程碑后可领取；断线或页面关闭后恢复。 |
| 连胜挑战 | 周内分段、检查点、失败回退、回首页进展提醒和期末弹窗 | 越过检查点后失败回退到最近达成档，提醒只确认一次，退出损失提示跟随实际进度。 |
| 格子探索 | 周内档期、布局生成、道具余额、逐格揭示、阶段奖励、主页动效 | 保存后恢复同一盘面与余额。跨期重置只作用于该活动，旧盘面异步回调失效，阶段奖按模板回执去重。 |
| 闯关挑战 | 档期与轮次间隔、阶段推进、失败规则、奖池分配和结果弹窗 | 间隔期可正确恢复，过期事件无法计入新期。失败和退出与该轮快照一致，结算后只给有效赢家发奖。 |

### 批次 5 · 测试窗口及构建

- 将旧 `TestModeRoot`、`TestModeUI` 和 Prefab 的引用切到新版 `TestModeComponent` 与 `TestModeWindow`。同步 Launcher 的嵌套 Prefab 覆盖和专用字体，接通 F12、悬浮按钮、设置版本号、模块 Tab 及横向滑动。
- 同步公共模块、六个活动页及 HexaAway 示例测试页的注册、注销和异步失效。广告页在支持测试模式的构建下显式开启模拟内购，默认关闭。调试数据与远程配置使用目标接入点和示例配置。
- 审查 `TestModeBuildProcessor` 与目标构建入口。分别构建 Development、普通包带 `ENABLE_TEST_MODE`、普通包无宏，检查场景、测试字体依赖、测试入口和 IAP 模拟行为。按已有处理器要求，在首次或构建状态切换时执行 Clean Build。

## 4. 验收矩阵

| 检查 | 操作与完成条件 |
| --- | --- |
| 编译与资源 | Unity 无新增编译错误。Launcher 启动、进出游戏无缺失脚本和资源。Catalog、Prefab、DataTable 文本/二进制/枚举、逻辑资源键与资源包能互相定位。活动窗口在真实资源路径可打开。 |
| 公共命名 | 六个活动的入口、标题、规则、测试界面和示例资源名一致。核对运行时 ID、奖励键、页面逻辑名和测试页均使用模板名称。不同语言和标题图片均检查。 |
| 奖励与存档 | 用模板新档、已有进度档、已领奖档、待发奖记录分别验证金币、体力、道具、限时权益和通行证结算。重复请求与失败重试只产生一笔经济变更。运行 `RewardConfigurationTests`、`TimedRewardTests`、`ActivityStorageTests` 和 `SeasonPassActivityTests`。 |
| Fly Item | 金币、道具、体力、活动收集物分别测试完成与取消。验证 9:16 与 9:20，跨表单飞行、飞行层叠放、关闭、切场景、余额刷新及资源回收。运行 `FlyItemAnimationTests` 和 Launcher 飞行冒烟测试。 |
| 商店 | 测试服务器关闭、未解锁、免费、广告成功/失败、冷却、欢迎礼包重启和到期、模拟内购与真实沙盒 IAP 的支付及发货。运行 `ShopPaymentTests`、`ShopRewardGroupTests`、`WelcomePackScheduleTests`。 |
| 活动 | 六个活动分别验证入口、订阅来源、报名、事件去重、进度、切期、领取和首页队列，覆盖胜利、失败、退出和重开。运行 `ActivityGameFactsTests`、`ActivityModuleHostTests` 和六个模块自带测试。 |
| 测试模式 | 三类构建分别验证入口、模块注册和退出、晚到结果失效及正式包裁剪。运行 `TestModeWindowPlayModeTests`、`TestModeModuleRegistryTests`。目标当前只安装 HexaAway，先完成当前安装状态与空示例配置验证；另有子游戏接入需求时再扩展矩阵。 |
| 整体回归 | 启动、首页、进入玩法、暂停、恢复、退出、重开及再次进入。核对商店、领奖与活动自动弹窗之间的遮罩和返回行为。涉及模块的配置与生成物在对应批次同步提交。 |

## 5. 恢复与实施决策

- 每批保存移动前后的路径和 GUID 对照。发现丢失引用，恢复相应资产和 `.meta` 为一组，并重新生成关联 DataTable 或资源索引。按本次改动清单回退对应文件。旧测试窗口和重复配置可从本地备份恢复。
- 用复制的测试存档比较分支，验证进度和回执。需要验证中断的场景优先恢复测试副本。涉及真实支付时，先核对平台交易和经济回执，再决定补发或回退。
- 本轮清理前的配置、脚本和资源包存放在目标工程 `Backups/TemplateConfigCleanup-20261124`。恢复时同时恢复相应配置、脚本和资源包。

## 6. 目标工程接入记录

| 入口 | 当前落点 |
| --- | --- |
| 启动与配置 | 打开 `Assets/GameMain/Scenes/GameLauncher.unity`。Launcher 的 Customs 绑定 Activity、Shop、RedDot、TestMode。预加载负责读取奖励目录、活动目录和商品配置。 |
| 活动接入 | 六个 Definition 均已加入 `ActivityModuleCatalog.asset`，示例事件来源为 `HexaAway`，玩法结算会发送胜利、失败、退出和重开事实。接入其他玩法时添加该玩法的活动事实来源和奖励接收器，并在 Definition 设置对应来源。首页用 `ActivityEntryLauncher` 注册入口，串行处理自动弹窗与活动进度飞行。竞赛主页面沿用目标 GUID，竖版变体与新版 `CountdownView` 使用独立 GUID。 |
| 公共 UI 与奖励 | UIForm 共 51 行。六个活动共登记 25 个页面。商店 `109`、体力补充 `107`、礼包 `114–116`、飞行层 `202` 和领奖 `212` 已接入。保留目标签到 `104`。配置奖品时使用 Reward Catalog 中的定义和稳定资源键。 |
| 商店 | `ShopCatalog.asset` 负责商品和分组。解锁读取主玩法显示关卡，服务器开关读取公共配置。欢迎礼包按首次记录起算 48 小时。沿用目标已有 SKU，新商品的渠道 SKU 留待配置，测试窗口支持模拟支付。 |
| 测试模式 | Unity Editor 可用 F12 或悬浮按钮。在测试窗口选择活动页、广告和支付模拟页。按测试模式文档检查 `ENABLE_TEST_MODE`、Development 和普通构建。 |
| 模板配置 | 保留 UI 编号和资产 GUID。格子探索只读取当前盘面配置，闯关挑战的时间统一取周档期，通行证只读取日期与奖励引用。商店用显式商品类型、限购与 Product Config；活动奖励用奖励目录中的资源键。 |
| 本地恢复 | 基线为 `fcdb306`。替换前的测试窗口和停用资产备份在目标工程 `Backups/FeatureSync-20261123`，属于本地忽略目录。回退资源时同时恢复资产及 `.meta`，重建受影响的表和资源包。 |

[活动目录](../../../GameMain/ScriptableObjects/ActivitySystem/ActivityModuleCatalog.asset) · [注册表](../Framework/RegistrationMap.md) · [资源收集](../../../GameMain/Configs/ResourceCollection.xml)

## 7. 首轮迁移验收记录

在 Unity Test Runner 的 EditMode 中运行验收矩阵列出的模块用例。包含 `EnterPlayMode` 的 Launcher 用例请用图形 Editor 执行，现有启动流程需要 `WaitForEndOfFrame`。从首页金币栏打开商店后关闭，确认金币飞行完成且飞行层自动收起。

- Unity `2022.3.62f3c1` 验证范围共 260 项。整组回归通过 258 项，通行证宝箱点击与多行奖励提示用例修正测试环境后专项复测通过。Launcher 冒烟覆盖六个活动注册、首页打开商店、关闭商店和金币飞行收尾。另两项活动布局覆盖竞赛横竖版和格子探索开场倒计时。
- 静态检查覆盖 358 个改动的序列化资产，未发现未解析 GUID。Unity 读回检查覆盖 99 个 Prefab，未发现缺失组件脚本。51 行 UI 文本表、二进制与 C# 枚举一致，25 个活动页面均可定位，并已在 Android UI 资源清单中读回。
- 使用 Unity `2022.3.62f3c1` 验证 macOS 普通、普通带 `ENABLE_TEST_MODE`、Development 三种 Player 脚本编译。三种配置均通过。平台包发布前核对渠道 SDK、商品 SKU、适用活动档期，并在目标设备检查广告、沙盒支付、9:16 与 9:20 布局。
- GF ResourceBuilder 已重建 Android Package。目标 `StreamingAssets` 已同步 Android 资源版本 `21` 的八个 GF 文件及原有 GUID。Android UI 资源从约 9.4 MB 增至约 30.6 MB，包含新增活动和商店依赖。原资源包备份在 `Backups/FeatureSync-20261123/StreamingAssetsBeforeSync`。项目原输出设置为 Windows 绝对路径 `D:/2026/GF_Block/AssetBundle`。在其它主机构建时需要先选择本工程的有效输出目录，选择平台并启用 Package，成功后检查 `StreamingAssets` 的八个 GF 文件及从包加载的 Launcher。

## 8. 模板配置清理验收 · 2026-11-24

- Unity 2022.3.62f3c1 相关回归通过 249 项，覆盖 Launcher、六个活动、奖励、商店和测试窗口。归档零引用的旧商品及样式配置后，商店复测通过 26 项。
- Unity 已读回六个活动注册、25 档通行证奖励、商店目录和格子探索奖励定义。Android GF 资源包版本为 22，与 StreamingAssets 中的八个 GF 文件校验一致。
- 恢复资料位于 Backups/TemplateConfigCleanup-20261124。目录内包含本轮改动前的文件、验证结果和旧商店配置归档。新版格子探索奖励 SO 使用原 GUID；恢复旧路径时按资产与 .meta 一起处理。

[活动接入](../Framework/Activity/Integration.md) · [商店](../Framework/Shop/README.md) · [测试模式](../Framework/TestMode/README.md) · [子游戏测试和资源接入](../Framework/SubGame/Extensions.md) · [框架规范](../../../../GF_FRAMEWORK_TEMPLATE_GUIDELINES.md) · [工程工作约定](../../../../AGENTS.md)
