# Shop 模块使用手册

[文档导航](../../README.md) · [框架模块](../README.md)

商城入口在 `Assets/GameMain/Modules/Shop/`。`Scripts` 放组件与商品类型，`Data` 放目录和商品配置，`Prefabs` 放组件与基础预制体，`Scripts/UI/Panels` 放商城和礼包页面脚本，`UI/Panels` 放对应的 Prefab，`UI/Widgets` 放卡片和列表，`Editor` 放商城工具与测试。启动时通过 `Shop/ShopCatalog` 加载商品目录。

## 1. ShopComponent 商店

**功能**：读取商品目录、过滤可见商品、查询价格、验证并发起购买、回调结果。公共解锁跟随主玩法进度。

**配置/新增**：在 ShopComponent 设置目录逻辑名（默认 `Shop/ShopCatalog`）。`ProcedurePreload` 在启动时加载目录并赋给商城组件。礼包放入 bundles，独立商品放入 singleSections。商品明确填写展示类型、限购条件、支付方式和实际奖励。IAP 商品关联 ShopProductConfigSO，由它提供目标平台 SKU 和回退显示价格。创建 SO 后仍需在支付平台登记商品。

**使用顺序**：

1. 用 `IsAvailable` 判断入口；`GetVisibleItems()` 生成列表，用 `GetPriceText(item)` 显示价格。
2. UI 订阅 `OnBuyFinished`、`OnProductInfoUpdated`，需要时显示 `OnProductInfoUpdateFailed`；关闭时成对解绑。
3. 点击调用 `TryBuy(itemId)`。处理 Success / Pending / 失败结果；Pending 不表示奖励已经发放。
4. 商品价格更新可通过 `RefreshProductInfo(force)` 请求。购买发奖由 ShopComponent 处理，按钮回调不能再次发同一奖励。

**验收**：未解锁/禁用、空目录、金币不足、重复点击、等待 SDK 回调、失败再试、购买成功与页面重开。真实 IAP 成功链需在相应平台环境验证，Editor 显示商品不是支付通过。

依据：[ShopComponent](../../../../GameMain/Modules/Shop/Scripts/ShopComponent.cs)、[ShopItemView 事件说明](../../../../GameMain/Modules/Shop/Scripts/UI/ShopItemViewEventsUsage.md)。
