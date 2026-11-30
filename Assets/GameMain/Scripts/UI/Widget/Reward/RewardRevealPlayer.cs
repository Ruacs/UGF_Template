using System;
using UnityEngine;

namespace Lokas
{
    /// <summary>Creates only the selected presentation prefab under this mount.</summary>
    public sealed class RewardRevealPlayer : MonoBehaviour
    {
        [Serializable]
        private sealed class Presentation
        {
            public string Key;
            public RewardRevealAnimation Prefab;
        }

        [SerializeField] private Presentation[] m_Presentations;
        private RewardRevealAnimation m_Instance;
        private int m_Version;

        public void Play(string key, int variant, Action onReveal, Action<int> onSound = null, RewardChestStyleSO chestStyle = null)
        {
            StopAndReset();
            int version = m_Version;
            // Older claim requests can still carry keys for the retired presentations.
            key = key switch
            {
                "Gift" or "GiftReward" => "RankGiftBox",
                "Chest" or "ShopChest" => "SpriteChest",
                null or "" when chestStyle != null => "SpriteChest",
                _ => key
            };
            RewardRevealAnimation prefab = null;
            if (m_Presentations != null)
                foreach (var entry in m_Presentations)
                    if (entry != null && entry.Key == key) { prefab = entry.Prefab; break; }

            if (prefab == null)
            {
                Debug.LogWarning($"[RewardReveal] Presentation '{key}' is missing; showing rewards immediately.", this);
                onReveal?.Invoke();
                return;
            }

            m_Instance = Instantiate(prefab, transform, false);
            m_Instance.SetChestStyle(chestStyle);
            m_Instance.gameObject.SetActive(true);
            m_Instance.Play(variant, () =>
            {
                if (version == m_Version && isActiveAndEnabled) onReveal?.Invoke();
            }, onSound);
        }

        public void StopAndReset()
        {
            m_Version++;
            if (m_Instance == null) return;
            m_Instance.StopAndReset();
            m_Instance.gameObject.SetActive(false);
            Destroy(m_Instance.gameObject);
            m_Instance = null;
        }

        private void OnDisable() => StopAndReset();
    }
}
