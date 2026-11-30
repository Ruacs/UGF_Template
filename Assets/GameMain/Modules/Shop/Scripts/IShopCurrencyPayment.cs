using System.Collections.Generic;

namespace Lokas
{
    /// <summary>项目货币适配器。只处理 Currency；金币有默认实现，其它币种由项目接入。
    /// TryPayAndGrant 必须原子提交扣款、奖励与 grantId 回执，失败不修改余额；相同回执不能重复扣款或发奖。
    /// 不在此播放奖励 UI，不发放 NoAds 权益（由商店在事务成功后处理）。</summary>
    public interface IShopCurrencyPayment
    {
        bool Supports(RewardDefinitionSO currency);
        ShopBuyResult Validate(RewardDefinitionSO currency, int amount, IReadOnlyList<QuantityReward> rewards);
        bool TryPayAndGrant(RewardDefinitionSO currency, int amount, IReadOnlyList<QuantityReward> rewards,
            string grantId, out string reason);
    }
}
