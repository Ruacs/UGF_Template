using System;
using UnityEngine;

namespace Lokas
{
    [CreateAssetMenu(fileName = "WelcomePackConfig", menuName = "Shop/Welcome Pack Config")]
    public sealed class WelcomePackConfigSO : ScriptableObject
    {
        public ShopItemConfigSO item;
        // Retained for serialized assets and older tools; inactivity no longer controls this offer.
        [HideInInspector] public int inactiveDays = 5;
        [Min(1)] public int durationHours = 48;

        // UTC seconds. A stored deadline, including an expired one, is never extended.
        public long EvaluateExpiry(long now, long firstEnteredUtc, long existingExpiry)
        {
            if (existingExpiry > 0) return existingExpiry;
            if (firstEnteredUtc <= 0 || now < firstEnteredUtc) return 0;
            return firstEnteredUtc + Math.Max(1, durationHours) * 3600L;
        }
    }
}
