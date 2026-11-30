namespace Lokas
{
    /// <summary>公共广告、计时和主玩法驱动的功能配置，副玩法无需重复声明。</summary>
    public sealed class CommonAdsServerConfig
    {
        public int AdsUnavailableCountdownRewardDailyLimit { get; private set; } = 3;
        public bool EnableAdsUnavailablePanel { get; private set; } = true;
        public int LevelTimerIdleStopSeconds { get; private set; } = 15;
        public int TaskUnlockLevel { get; private set; } = 30;
        public int CollectorUnlockLevel { get; private set; } = 24;
        public int ChallengeUnlockLevel { get; private set; } = 40;
        public int WinStreakUnlockLevel { get; private set; } = 40;
        public int SeasonPassUnlockLevel { get; private set; } = 50;
        public int RaceUnlockLevel { get; private set; } = 40;
        public int GridSearchUnlockLevel { get; private set; } = 40;
        public int RankUnlockLevel { get; private set; } = 21;
        public int LeagueBoostUnlockLevel { get; private set; } = 18;
        public int ShopUnlockLevel { get; private set; } = 1;
        /// <summary>签到功能的解锁关卡；达到该关卡后首页才自动弹出签到（默认第 45 关即开服可用）。</summary>
        public int SignUnlockLevel { get; private set; } = 45;
        public int FirstWinUnlockLevel { get; private set; } = 9;
        public bool ShowFirstWinClaim2Button { get; private set; } = true;
        public bool DoubleVictoryCoins { get; private set; } = true;
        public bool EnableShop { get; private set; } = true;

        /// <summary>复活界面内购（panel_shop）的解锁关卡；达到该关卡后复活页才显示内购。</summary>
        public int ReviveShopUnlockLevel { get; private set; } = 6;

        public void Load(IServerConfigSource source)
        {
            AdsUnavailableCountdownRewardDailyLimit = source.GetInt("AdsUnavailableCountdownRewardDailyLimit", 3);
            EnableAdsUnavailablePanel = source.GetBool("EnableAdsUnavailablePanel", true);
            LevelTimerIdleStopSeconds = source.GetInt("LevelTimerIdleStopSeconds", 15);
            TaskUnlockLevel = source.GetInt("TaskUnlockLevel", 30);
            CollectorUnlockLevel = source.GetInt("CollectorUnlockLevel", 24);
            ChallengeUnlockLevel = source.GetInt("ChallengeUnlockLevel", 40);
            WinStreakUnlockLevel = source.GetInt("WinStreakUnlockLevel", 40);
            SeasonPassUnlockLevel = source.GetInt("SeasonPassUnlockLevel", 50);
            RaceUnlockLevel = source.GetInt("RaceUnlockLevel", 40);
            GridSearchUnlockLevel = source.GetInt("GridSearchUnlockLevel", 40);
            RankUnlockLevel = source.GetInt("RankUnlockLevel", 21);
            LeagueBoostUnlockLevel = source.GetInt("LeagueBoostUnlockLevel", 18);
            ShopUnlockLevel = source.GetInt("ShopUnlockLevel", 1);
            SignUnlockLevel = source.GetInt("SignUnlockLevel", 45);
            FirstWinUnlockLevel = source.GetInt("FirstWinUnlockLevel", 9);
            ShowFirstWinClaim2Button = source.GetBool("ShowFirstWinClaim2Button", true);
            DoubleVictoryCoins = source.GetBool("DoubleVictoryCoins", true);
            ReviveShopUnlockLevel = source.GetInt("ReviveShopUnlockLevel", 6);
            EnableShop = source.GetBool("EnableShop", true);
        }
    }
}
