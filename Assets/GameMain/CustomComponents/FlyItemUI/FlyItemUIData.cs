using System;
using DG.Tweening;
using UnityEngine;
using Lokas;

namespace UnityGameFramework.Runtime
{
    public enum FlyItemStyle { IconOnly, Vertical, Horizontal }
    public enum FlyItemAppear { PopFade, Fade, Scale, None }

    /// <summary>飞行表现参数，不负责奖励入账；起终点使用屏幕像素坐标。</summary>
    [Serializable]
    public class FlyItemUIData
    {
        /// <summary>飞行图标；为空时隐藏图标。</summary>
        public Sprite sprite;
        /// <summary>图标宽高，单位为 Canvas 本地 UI 单位；两轴均大于 0 时覆盖，否则使用预制体尺寸。不改变文本布局。</summary>
        public Vector2 size = Vector2.zero;
        // 金币栏等目标图标的实际显示尺寸，优先于固定 size。
        [NonSerialized] internal RectTransform sizeReference;
        // Applies after resolving either the target, explicit size, or prefab size.
        [NonSerialized] internal float iconScale = 1f;
        [NonSerialized] internal bool isGold;
        [NonSerialized] internal bool cornerQuantity;
        /// <summary>随图标显示的文字，仅带文本的样式生效。</summary>
        public string text;
        /// <summary>预制体样式：纯图标、上下图文或左右图文。</summary>
        public FlyItemStyle style;
        /// <summary>可复用的出现、停留及运动配置；播放时不修改。</summary>
        public FlyItemAnimationSettings animation = new FlyItemAnimationSettings();
        /// <summary>起点，屏幕像素坐标。</summary>
        public Vector2 startPos;
        /// <summary>终点，屏幕像素坐标。</summary>
        public Vector2 endPos;
        /// <summary>本批生成的飞行对象数量，播放时限制为 1–30。</summary>
        public int count = 1;
        /// <summary>首个对象开始出现前的延迟（秒）。</summary>
        public float delay;
        /// <summary>相邻对象开始播放的间隔（秒）。</summary>
        public float stagger = 0.04f;
        /// <summary>
        /// 可选出现动画工厂，优先于 animation.appear.preset。每个实例必须返回新的、未播放的 Tween/Sequence，
        /// 并立即设置初始状态。传入出现时长；含循环/延迟的总时长不得超过它，不足部分等待补齐。
        /// 只动画 Rect 的缩放/旋转和 Fade；位置由运动方式持有。最终应恢复缩放 1、透明度 1。
        /// 返回动画由组件接管，取消时一起 Kill；不支持无限循环。仅运行时代码赋值。
        /// </summary>
        [NonSerialized] public Func<FlyItemUI, float, Tween> customAppear;
        /// <summary>首个对象到达时调用一次；参数为首个到最后一个的计划到达间隔（秒）。中途取消不触发。</summary>
        public Action<float> onFirstArrived;
        [NonSerialized] internal Action onFirstFlightStarted;
        [NonSerialized] internal Action<Vector2> onItemAppeared;
        [NonSerialized] internal Action onItemArrived;
        // Extra hold after the last icon finishes appearing.
        [NonSerialized] internal float batchRevealHold;
    }
}
