using System;
using System.Collections.Generic;
using UnityGameFramework.Runtime;

namespace Lokas
{
    /// <summary>游戏唯一红点入口；写入后同步聚合并通知受影响节点。</summary>
    public sealed class RedDotComponent : GameFrameworkComponent
    {
        private readonly RedDotTree m_Tree = new();
        private readonly RedDotRuleRegistry m_RuleRegistry = new();
        public event Action<RedDotChange> Changed;

        protected override void Awake()
        {
            base.Awake();
            m_Tree.Changed += OnTreeChanged;
        }

        public RedDotNode Register(string path) => m_Tree.GetOrCreate(path);
        public void SetActive(string path, bool active) => SetCount(path, active ? 1 : 0);
        public void SetCount(string path, int count)
        {
            m_Tree.SetCount(path, count);
            m_Tree.Refresh();
        }
        public void AddCount(string path, int delta = 1) => SetCount(path, checked(Register(path).SelfCount + delta));
        public void Clear(string path) => SetCount(path, 0);
        public void ClearAll()
        {
            m_Tree.ClearAll();
            m_Tree.Refresh();
        }
        public bool IsActive(string path) => GetCount(path) > 0;
        public int GetCount(string path) => m_Tree.GetCount(path);
        public RedDotNode GetNode(string path) => m_Tree.TryGet(path, out var node) ? node : null;

        public void RegisterRule(IRedDotRule rule, bool refreshImmediately = true)
        {
            m_RuleRegistry.Register(rule);
            if (refreshImmediately && rule != null) RefreshRule(rule.Path);
        }
        public void UnregisterRule(string path) => m_RuleRegistry.Unregister(path);
        public void RefreshRule(string path)
        {
            if (m_RuleRegistry.TryGet(path, out var rule)) SetCount(path, rule.EvaluateCount());
        }
        public void RefreshAllRules()
        {
            foreach (var rule in m_RuleRegistry.GetAll()) m_Tree.SetCount(rule.Path, rule.EvaluateCount());
            m_Tree.Refresh();
        }
        public IEnumerable<RedDotNode> GetAllNodes() => m_Tree.GetAllNodes();
        private void OnTreeChanged(RedDotChange change) => Changed?.Invoke(change);
        private void OnDestroy() => m_Tree.Changed -= OnTreeChanged;
    }
}
