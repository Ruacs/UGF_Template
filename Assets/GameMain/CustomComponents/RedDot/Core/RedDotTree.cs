using System;
using System.Collections.Generic;
using System.Linq;

namespace Lokas
{
    public sealed class RedDotTree
    {
        private readonly RedDotNode m_Root = new(string.Empty, string.Empty, null);
        private readonly Dictionary<string, RedDotNode> m_Nodes = new();
        private readonly HashSet<RedDotNode> m_DirtyNodes = new();
        private bool m_IsRefreshing;
        public event Action<RedDotChange> Changed;

        // 统一使用点号；兼容商城已有的斜杠路径，二者定位同一节点。
        public static string NormalizePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Red dot path can not be empty.", nameof(path));
            var segments = path.Replace('/', '.').Split('.').Select(s => s.Trim()).ToArray();
            if (segments.Any(string.IsNullOrEmpty)) throw new ArgumentException($"Invalid red dot path: {path}", nameof(path));
            return string.Join(".", segments);
        }

        public RedDotNode GetOrCreate(string path)
        {
            path = NormalizePath(path);
            if (m_Nodes.TryGetValue(path, out var cached)) return cached;
            var current = m_Root;
            foreach (string segment in path.Split('.'))
            {
                current = current.GetOrAddChild(segment);
                m_Nodes[current.Path] = current;
            }
            return current;
        }
        public bool TryGet(string path, out RedDotNode node)
        {
            node = null;
            return !string.IsNullOrWhiteSpace(path) && m_Nodes.TryGetValue(NormalizePath(path), out node);
        }
        public int GetCount(string path) => TryGet(path, out var node) ? node.TotalCount : 0;
        public bool IsActive(string path) => GetCount(path) > 0;
        public void SetCount(string path, int count)
        {
            var node = GetOrCreate(path);
            if (node.SetSelfCount(count)) m_DirtyNodes.Add(node);
        }
        public void Clear(string path) => SetCount(path, 0);
        public void ClearAll()
        {
            foreach (var node in m_Nodes.Values)
                if (node.SetSelfCount(0)) m_DirtyNodes.Add(node);
        }
        public void Refresh()
        {
            if (m_IsRefreshing) return;
            m_IsRefreshing = true;
            try
            {
                while (m_DirtyNodes.Count > 0)
                {
                    var affected = new HashSet<RedDotNode>();
                    foreach (var dirty in m_DirtyNodes)
                        for (var node = dirty; node != null && !string.IsNullOrEmpty(node.Path); node = node.Parent)
                            affected.Add(node);
                    m_DirtyNodes.Clear();
                    var ordered = affected.OrderByDescending(GetDepth).ToArray();
                    var changes = new List<RedDotChange>();
                    // 先更新整批父子总数，再通知 UI，回调读取父节点时不会拿到半更新状态。
                    foreach (var node in ordered)
                    {
                        int previous = node.TotalCount;
                        int current = node.RecalculateTotalCount();
                        if (previous != current) changes.Add(new RedDotChange(node.Path, previous, current));
                    }
                    // 回调内产生的新写入留给下一轮，避免递归刷新和集合修改异常。
                    foreach (var change in changes) Changed?.Invoke(change);
                }
            }
            finally { m_IsRefreshing = false; }
        }
        public IEnumerable<RedDotNode> GetAllNodes() => m_Nodes.Values;
        private static int GetDepth(RedDotNode node)
        {
            int depth = 0;
            for (var current = node; current != null; current = current.Parent) depth++;
            return depth;
        }
    }
}
