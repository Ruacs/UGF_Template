using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lokas
{
    internal static class ActivityStartPage
    {
        private const string StorageKey = "startPage";

        public static async UniTask<ActivityUiOpenResult> OpenAsync(IActivityContext context, string pageKey,
            object module, Func<ActivityPeriod?> getOpenPeriod, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ActivityPeriod? period = getOpenPeriod();
            if (!period.HasValue) return new ActivityUiOpenResult(ActivityUiOpenStatus.Unavailable);

            string periodKey = GetPeriodKey(period.Value);
            var shown = await context.Storage.ReadAsync(StorageKey, cancellationToken);
            if ((shown.Status == ActivityStorageReadStatus.Found && shown.Payload == periodKey) || !IsCurrent())
                return new ActivityUiOpenResult(ActivityUiOpenStatus.Unavailable);

            var arguments = new ActivityStartPageArguments(module, IsCurrent,
                () => context.Storage.WriteAsync(StorageKey, periodKey, 1));
            return await context.UI.OpenAsync(new ActivityPageRequest(pageKey, arguments: arguments), cancellationToken);

            bool IsCurrent()
            {
                if (cancellationToken.IsCancellationRequested || context.LifetimeToken.IsCancellationRequested)
                    return false;
                ActivityPeriod? current = getOpenPeriod();
                return current.HasValue && GetPeriodKey(current.Value) == periodKey;
            }
        }

        private static string GetPeriodKey(ActivityPeriod period) => period.Key ??
            $"fixed/{period.StartUtc.ToUnixTimeSeconds()}/{period.EndUtc.ToUnixTimeSeconds()}";
    }

    /// <summary>自动开始页在自身 OnOpen 确认；仅发起加载或加载失败时不写入期次。</summary>
    internal sealed class ActivityStartPageArguments
    {
        public object Module { get; }
        private readonly Func<bool> m_IsCurrent;
        private readonly Func<UniTask> m_Save;

        public ActivityStartPageArguments(object module, Func<bool> isCurrent, Func<UniTask> save)
        {
            Module = module;
            m_IsCurrent = isCurrent;
            m_Save = save;
        }

        public static ActivityStartPageArguments FromUserData(object userData) =>
            (userData as ActivityPageUserData)?.Request.Arguments as ActivityStartPageArguments;

        public async UniTask<bool> TryConfirmShownAsync()
        {
            if (!m_IsCurrent()) return false;
            await m_Save();
            return true;
        }

        public async UniTask ConfirmShownAsync(UGuiForm form)
        {
            if (await TryConfirmShownAsync()) return;
            // GF 还在执行 OnOpen；等窗口完成入栈后再关掉过期的加载结果。
            int serialId = form.UIForm.SerialId;
            await UniTask.NextFrame();
            if (form != null && form.Available && form.UIForm.SerialId == serialId) form.Close(false);
        }
    }
}
