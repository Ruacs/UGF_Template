namespace Lokas
{
    /// <summary>商品卡片类型，由各 UI 宿主映射到预制体。已序列化的值不可重编号或复用。</summary>
    public enum PropType { Hint = 0, Shuffle = 1, AddTime = 2 }

    public enum ShopItemViewType
    {
        None = 0,
        ProductCell = 1,
        NoAds = 2,
        BeginnerPack = 3,
        IntermediatePack = 4,
        NoAdsPack = 5,
        FreeClaim = 6,
        AdClaim = 7,
    }

    /// <summary>
    /// 商品的支付方式，由 ShopComponent 校验和执行；与奖励类型无关。
    /// 枚举数值已用于 Unity 配置序列化，不应重新编号。
    /// </summary>
    public enum ShopPriceType
    {
        /// <summary>免费领取，不扣金币也不发起平台支付；仍需通过商品可见性、限购和奖励校验。</summary>
        Free = 0,

        /// <summary>消耗配置的货币；扣款与奖励通过项目支付适配器一起提交。</summary>
        Currency = 1,

        /// <summary>播放激励视频，成功回调后发放奖励；失败不发奖，播放期间禁止重复请求。</summary>
        AD = 2,

        /// <summary>
        /// 平台内购。SKU 从商品的 productConfig 读取，与本地商品 id 无关。
        /// 未填写 SKU 时可展示但禁购；发起支付后等待平台回调，再完成奖励入账。
        /// </summary>
        IAP = 3
    }

    /// <summary>
    /// 商品奖励的处理方式。资源身份由 RewardDefinitionSO 定义，不在枚举中逐个列举金币或游戏道具。
    /// 旧项目的 0、1、3 已移除并保留为空位；现有配置继续使用 4、5，不重新编号。
    /// </summary>
    public enum ShopRewardTarget
    {
        /// <summary>
        /// 永久去广告权益，购买后设置 IsNoAds 并关闭 Banner。
        /// 忽略奖励的 definition 和 count，不影响激励广告；与任何固定商品 id 或 SKU 都不绑定。
        /// </summary>
        NoAds = 4,

        /// <summary>
        /// 增加资源数量，例如公共金币或游戏内道具。
        /// definition 必须指定资源作用域和资源键，count 必须大于零；游戏资源由对应的奖励接收接口入账。
        /// </summary>
        Quantity = 5
    }

    /// <summary>商品购买次数限制；一次性商品的记录通过 purchaseRecordKey 关联到存档。</summary>
    public enum ShopPurchaseLimit
    {
        /// <summary>不限制累计购买次数；每次购买仍需通过支付和奖励校验，等待中的同一 SKU 不能重复付款。</summary>
        Unlimited = 0,

        /// <summary>只能成功购买一次；购买记录或已保存的限购奖励回执存在时，商品不再显示或允许购买。</summary>
        Once = 1
    }

    /// <summary>可重复领取的时间规则，与支付方式独立。</summary>
    public enum ShopClaimPolicy { None = 0, Daily = 1, Cooldown = 2 }

    /// <summary>商品卡片的展示角标，仅影响文案和外观，不改变价格、奖励数量或购买规则。</summary>
    public enum ShopBadge
    {
        /// <summary>不显示推荐角标；礼包的折扣标记由 discountPercent 单独控制。</summary>
        None = 0,

        /// <summary>显示“热门”角标，文案使用 Shop.MostPopular 本地化键；不自动统计购买热度。</summary>
        MostPopular = 1,

        /// <summary>显示“超值”角标，文案使用 Shop.BestValue 本地化键；不自动计算优惠或附加奖励。</summary>
        BestValue = 2
    }

    /// <summary>
    /// 商品购买或校验结果。Pending 不是成功，只有支付和奖励处理完成后才通知 Success。
    /// 数值用于现有调用和统计，新增结果应追加，不应重排已有值。
    /// </summary>
    public enum ShopBuyResult
    {
        /// <summary>购买完成，数量奖励已入账或对应权益已应用；UI 不应再次发放同一奖励。</summary>
        Success = 0,

        /// <summary>商品或奖励配置无效，例如商品为空、ID/SKU 重复、SKU 未确认、奖励定义缺失或接收器不支持。</summary>
        InvalidItem = 1,

        /// <summary>商店未启用或未解锁，商品被隐藏，或者商品已达到一次性购买限制；此时不能购买。</summary>
        NotVisible = 2,

        /// <summary>支付货币不足；未扣款，也未发放奖励。</summary>
        NotEnoughCurrency = 3,

        /// <summary>支付方式尚未接入，或平台支付失败、取消；不能按购买成功处理。</summary>
        PaymentUnavailable = 4,

        /// <summary>平台支付或激励视频正在等待回调；尚未完成购买，UI 应阻止重复提交。</summary>
        Pending = 5,

        /// <summary>
        /// 奖励入账失败，或该 SKU 仍有待补发记录。IAP 可能已经扣款，不能直接再次付款。
        /// 本次会话可调用 RetryRewardDelivery 重试原奖励；跨启动补发需要平台交易凭证支持。
        /// </summary>
        RewardDeliveryFailed = 6,
        ClaimUnavailable = 7
    }
}
