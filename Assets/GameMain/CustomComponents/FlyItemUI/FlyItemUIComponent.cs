using System;
using System.Collections.Generic;
using GameFramework.ObjectPool;
using UnityEngine;
using ProjectEntry = Lokas.GameEntry;

namespace UnityGameFramework.Runtime
{
    /// <summary>Variant pools. Visible instances are always parented to a GF UIForm.</summary>
    public class FlyItemUIComponent : GameFrameworkComponent
    {
        [Serializable]
        private class StylePrefab { public FlyItemStyle style; public FlyItemUI prefab; }
        [SerializeField] private StylePrefab[] m_Styles;
        [SerializeField] private Transform root;
        [SerializeField] private int capacity = 64;
        private readonly Dictionary<FlyItemUI, IObjectPool<PoolObject<FlyItemUI>>> m_Pools = new();
        private readonly Dictionary<FlyItemUI, IObjectPool<PoolObject<FlyItemUI>>> m_Active = new();
        private readonly HashSet<FlyItemFlight> m_Flights = new();
        public int ActiveCount => m_Active.Count;

        public FlyItemUI GetPrefab(FlyItemStyle style)
        {
            if (m_Styles != null)
                foreach (var entry in m_Styles)
                    if (entry != null && entry.style == style && entry.prefab != null) return entry.prefab;
            throw new InvalidOperationException("Missing FlyItem prefab for " + style);
        }
        private FlyItemUI Spawn(FlyItemStyle style, RectTransform parent)
        {
            var prefab = GetPrefab(style);
            if (!m_Pools.TryGetValue(prefab, out var pool))
            {
                pool = ProjectEntry.ObjectPool.CreateSingleSpawnObjectPool<PoolObject<FlyItemUI>>(
                    "FlyItem." + GetInstanceID() + "." + prefab.GetInstanceID(), capacity);
                m_Pools.Add(prefab, pool);
            }
            var pooled = pool.Spawn();
            var view = pooled != null ? (FlyItemUI)pooled.Target : Instantiate(prefab, root);
            if (pooled == null) pool.Register(PoolObject<FlyItemUI>.Create(view), true);
            m_Active.Add(view, pool);
            view.transform.SetParent(parent, false);
            view.OnSpawn();
            return view;
        }
        internal void Recycle(FlyItemUI view)
        {
            if (view == null || !m_Active.TryGetValue(view, out var pool)) return;
            m_Active.Remove(view);
            view.OnRecycle();
            view.transform.SetParent(root, false);
            pool.Unspawn(view);
        }
        public FlyItemFlight Play(FlyItemUIData data, RectTransform parent, Camera uiCamera)
        {
            if (data == null || parent == null) throw new ArgumentNullException(nameof(data));
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, data.startPos, uiCamera, out var start);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, data.endPos, uiCamera, out var end);
            int count = Mathf.Clamp(data.count, 1, 30);
            float stagger = Mathf.Max(0, data.stagger);
            bool standardReward = data.animation?.move is Lokas.RewardArcMoveSettings;
            bool revealBatch = standardReward && count > 1 && data.batchRevealHold > 0;
            Rect area = revealBatch ? Lokas.RewardArcMoveSettings.GetCoinSpawnArea(start, parent.rect) : default;
            Vector2[] origins = revealBatch ? Lokas.RewardArcMoveSettings.SampleCoinOrigins(area, count) : null;
            Vector2? bendSide = standardReward
                ? Lokas.RewardArcMoveSettings.GetBendSide(revealBatch ? area.center : start, end, parent.rect)
                : null;
            float batchStagger = stagger * (count - 1);
            float departureDelay = revealBatch ? batchStagger + data.batchRevealHold : 0f;
            var flight = new FlyItemFlight(this, count, data.onFirstArrived, batchStagger);
            m_Flights.Add(flight);
            try
            {
                for (int i = 0; i < count; i++)
                {
                    var item = Spawn(data.style, parent);
                    flight.Add(item);
                    float staggerDelay = stagger * i;
                    Vector2 origin = revealBatch ? origins[i] : start;
                    item.Play(data, origin, end, data.delay + staggerDelay, () =>
                    {
                        try { data.onItemArrived?.Invoke(); }
                        finally { flight.Arrive(item); }
                    }, i == 0 ? data.onFirstFlightStarted : null, appearanceStarted: () => data.onItemAppeared?.Invoke(
                        RectTransformUtility.WorldToScreenPoint(uiCamera, parent.TransformPoint(origin))),
                        departureDelay: departureDelay, bendSide: bendSide);
                }
            }
            catch { flight.Dispose(); throw; }
            return flight;
        }

        internal void Release(FlyItemFlight flight) => m_Flights.Remove(flight);
        private void OnDisable()
        {
            foreach (var flight in new List<FlyItemFlight>(m_Flights)) flight.Dispose();
        }
        private void OnDestroy()
        {
            OnDisable();
            if (ProjectEntry.ObjectPool != null)
                foreach (var pool in m_Pools.Values) ProjectEntry.ObjectPool.DestroyObjectPool(pool);
            m_Pools.Clear();
        }
    }

    public sealed class FlyItemFlight : IDisposable
    {
        private readonly FlyItemUIComponent m_Owner;
        private readonly List<FlyItemUI> m_Items = new();
        private readonly Action<float> m_FirstArrived;
        private readonly float m_ArrivalSpan;
        private int m_Remaining;
        private bool m_First;
        public bool IsDone { get; private set; }
        public bool Succeeded { get; private set; }
        internal FlyItemFlight(FlyItemUIComponent owner, int count, Action<float> first, float span)
        { m_Owner = owner; m_Remaining = count; m_FirstArrived = first; m_ArrivalSpan = span; }
        internal void Add(FlyItemUI view) => m_Items.Add(view);
        internal void Arrive(FlyItemUI view)
        {
            if (IsDone) return;
            m_Items.Remove(view);
            m_Owner.Recycle(view);
            m_Remaining--;
            if (!m_First)
            {
                m_First = true;
                try { m_FirstArrived?.Invoke(m_ArrivalSpan); }
                catch (Exception e) { Debug.LogException(e); }
            }
            if (!IsDone && m_Remaining == 0) { Succeeded = true; Dispose(); }
        }
        public void Dispose()
        {
            if (IsDone) return;
            IsDone = true;
            foreach (var item in m_Items) m_Owner.Recycle(item);
            m_Items.Clear();
            m_Owner.Release(this);
        }
    }
}
