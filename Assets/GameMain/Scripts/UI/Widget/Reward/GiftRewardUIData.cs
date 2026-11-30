using System;
using UnityEngine;

namespace Lokas
{
    /// <summary>Presentation and callbacks only; the owner commits the reward.</summary>
    public sealed class GiftRewardUIData
    {
        public int GiftIndex;
        public Sprite[] Icons;
        // Optional quantities, aligned with Icons. Omitted entries keep their icon-only display.
        public int[] Amounts;
        public Func<string> Message;
        public Func<bool> IsCurrent;
        public Func<bool> TryCollect;
        public Action<bool> OnClosed;
    }
}
