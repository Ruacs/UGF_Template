using System;

namespace Lokas
{
    public partial class ShopComponent
    {
        private const string PackLastSeenKey = "Shop.WelcomePack.LastSeenUtc";
        private const string PackFirstEnteredKey = "Shop.WelcomePack.FirstEnteredUtc";
        private const string PackExpiryKey = "Shop.WelcomePack.ExpiresUtc";
        private bool m_PackSessionReady;
        private long m_PackExpiry;
        private float m_NextPackHeartbeat;

        public long WelcomePackRemainingSeconds => m_PackSessionReady
            ? Math.Max(0, m_PackExpiry - DateTimeOffset.UtcNow.ToUnixTimeSeconds()) : 0;

        public bool CanShowGiftPack(ShopItemConfigSO item) => EnableShop
            && (IsUnlocked || item != null && m_Catalog?.welcomePack?.item == item)
            && IsItemVisible(item);

        private void ResumeGiftPackSession()
        {
            if (m_Catalog == null || GameEntry.Setting == null || GameEntry.SaveData?.IsInitialized != true) return;
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            // An expiry key from an earlier build is authoritative even when it contains zero.
            // That prevents an existing account from receiving a new first-entry offer after update.
            bool hasExpiry = GameEntry.Setting.HasSetting(PackExpiryKey);
            long.TryParse(PlayerPrefsManager.GetString(PackExpiryKey, "0"), out m_PackExpiry);
            if (!hasExpiry && m_Catalog.welcomePack != null)
            {
                long.TryParse(PlayerPrefsManager.GetString(PackFirstEnteredKey, "0"), out long firstEntered);
                if (firstEntered <= 0)
                {
                    long.TryParse(PlayerPrefsManager.GetString(PackLastSeenKey, "0"), out long legacyLastSeen);
                    if (legacyLastSeen <= 0)
                    {
                        firstEntered = now;
                        PlayerPrefsManager.SetString(PackFirstEnteredKey, firstEntered.ToString());
                    }
                }
                m_PackExpiry = m_Catalog.welcomePack.EvaluateExpiry(now, firstEntered, 0);
                PlayerPrefsManager.SetString(PackExpiryKey, m_PackExpiry.ToString());
            }
            m_PackSessionReady = true;
            SaveGiftPackHeartbeat();
        }

        private void SaveGiftPackHeartbeat()
        {
            if (!m_PackSessionReady || GameEntry.Setting == null) return;
            PlayerPrefsManager.SetString(PackLastSeenKey, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());
            PlayerPrefsManager.Save();
            m_NextPackHeartbeat = UnityEngine.Time.realtimeSinceStartup + 60f;
        }

        private void UpdateGiftPackSession()
        {
            if (!m_PackSessionReady) ResumeGiftPackSession();
            else if (UnityEngine.Application.isFocused && UnityEngine.Time.realtimeSinceStartup >= m_NextPackHeartbeat)
                SaveGiftPackHeartbeat();
        }

        private void OnApplicationQuit() => SaveGiftPackHeartbeat();
    }
}
