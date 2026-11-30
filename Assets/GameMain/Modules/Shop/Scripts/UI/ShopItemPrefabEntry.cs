using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lokas
{
    /// <summary>UI 宿主持有的商品卡片映射，不放入商品 SO。</summary>
    [Serializable]
    public sealed class ShopItemPrefabEntry
    {
        public ShopItemViewType viewType;
        public ShopItemView prefab;

        public static bool TryResolve(IReadOnlyList<ShopItemPrefabEntry> entries, ShopItemViewType type,
            out ShopItemView prefab, out string reason)
        {
            prefab = null;
            reason = null;
            if (type == ShopItemViewType.None || !Enum.IsDefined(typeof(ShopItemViewType), type))
            {
                reason = $"Invalid shop view type: {type}.";
                return false;
            }
            ShopItemPrefabEntry match = null;
            if (entries != null) foreach (var entry in entries)
            {
                if (entry == null || entry.viewType != type) continue;
                if (match != null)
                {
                    reason = $"Duplicate shop prefab mapping: {type}.";
                    return false;
                }
                match = entry;
            }
            if (match?.prefab == null)
            {
                reason = $"Missing shop prefab mapping or prefab: {type}.";
                return false;
            }
            prefab = match.prefab;
            return true;
        }

        public static void Validate(IReadOnlyList<ShopItemPrefabEntry> entries, UnityEngine.Object context)
        {
            if (entries == null) return;
            var checkedTypes = new HashSet<ShopItemViewType>();
            foreach (var entry in entries)
            {
                if (entry == null) { Debug.LogWarning("Empty shop prefab mapping.", context); continue; }
                if (checkedTypes.Add(entry.viewType) && !TryResolve(entries, entry.viewType, out _, out var reason))
                    Debug.LogWarning(reason, context);
            }
        }
    }
}
