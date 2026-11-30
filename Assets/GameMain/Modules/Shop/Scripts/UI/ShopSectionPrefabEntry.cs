using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lokas
{
    /// <summary>UI 宿主为 Catalog 分区选择布局与共用商品卡片。</summary>
    [Serializable]
    public sealed class ShopSectionPrefabEntry
    {
        [Tooltip("对应 ShopCatalog 分区的 Section Id，区分大小写。")]
        public string sectionId;
        public ShopSectionView sectionPrefab;
        [Tooltip("本分区所有商品共用此卡片；商品配置决定内容和按钮表现。")]
        public ShopItemView cellPrefab;

        public static bool TryResolve(IReadOnlyList<ShopSectionPrefabEntry> entries, string id,
            out ShopSectionPrefabEntry match, out string reason)
        {
            match = null;
            reason = null;
            if (string.IsNullOrWhiteSpace(id)) { reason = "Shop section ID is empty."; return false; }
            if (entries != null) foreach (var entry in entries)
            {
                if (entry == null || !string.Equals(entry.sectionId, id, StringComparison.Ordinal)) continue;
                if (match != null) { reason = $"Duplicate shop section mapping: {id}."; return false; }
                match = entry;
            }
            if (match?.sectionPrefab == null || match.cellPrefab == null || match.sectionPrefab.CellRoot == null)
            { reason = $"Missing shop section mapping, prefab or CellRoot: {id}."; return false; }
            return true;
        }

        public static void Validate(IReadOnlyList<ShopSectionPrefabEntry> entries, UnityEngine.Object context)
        {
            if (entries == null) return;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                if (entry == null) { Debug.LogWarning("Empty shop section mapping.", context); continue; }
                if (ids.Add(entry.sectionId ?? string.Empty) && !TryResolve(entries, entry.sectionId, out _, out var reason))
                    Debug.LogWarning(reason, context);
            }
        }
    }
}
