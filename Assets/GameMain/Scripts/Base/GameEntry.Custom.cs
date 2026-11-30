using UnityEngine;
using UnityGameFramework.Runtime;

namespace Lokas
{
    public partial class GameEntry : MonoBehaviour
    {
        public static CustomConfigComponent CustomConfig { get; private set; }
        public static SaveDataComponent SaveData { get; private set; }
        public static FlyItemUIComponent FlyItem { get; private set; }
        public static FloatingTextComponent FloatingText { get; private set; }
        public static TaskComponent Task { get; private set; }
        public static TMPFontComponent TMPFont { get; private set; }
        public static RedDotComponent RedDot { get; private set; }
        public static ShopComponent Shop { get; private set; }
        public static RankComponent Rank { get; private set; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
        public static TestModeComponent TestMode { get; private set; }
#endif
        public static ActivityComponent Activity { get; private set; }

        public static DefaultGameManagerComponent DefaultGameManager { get; private set; }

        public static SubGameRuntimeRegistry SubGames => GameManager != null ? GameManager.SubGames : null;

        private static void InitCustomComponents()
        {
            CustomConfig = UnityGameFramework.Runtime.GameEntry.GetComponent<CustomConfigComponent>();
            SaveData = UnityGameFramework.Runtime.GameEntry.GetComponent<SaveDataComponent>();
            if (SaveData == null)
                throw new System.InvalidOperationException("[GameEntry] SaveDataComponent is missing from the launcher scene.");

            GameManager.InitializeSubGames(SaveData.Store);
            SaveData.Initialize();

            FlyItem = UnityGameFramework.Runtime.GameEntry.GetComponent<FlyItemUIComponent>();
            FloatingText = UnityGameFramework.Runtime.GameEntry.GetComponent<FloatingTextComponent>();
            Task = UnityGameFramework.Runtime.GameEntry.GetComponent<TaskComponent>();
            TMPFont = UnityGameFramework.Runtime.GameEntry.GetComponent<TMPFontComponent>();
            TMPFont?.Configure(new TMPFontProjectHost());
            RedDot = UnityGameFramework.Runtime.GameEntry.GetComponent<RedDotComponent>();
            Shop = UnityGameFramework.Runtime.GameEntry.GetComponent<ShopComponent>();
            Rank = UnityGameFramework.Runtime.GameEntry.GetComponent<RankComponent>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
            TestMode = UnityGameFramework.Runtime.GameEntry.GetComponent<TestModeComponent>();
#endif
            Activity = UnityGameFramework.Runtime.GameEntry.GetComponent<ActivityComponent>();

            DefaultGameManager = UnityGameFramework.Runtime.GameEntry.GetComponent<DefaultGameManagerComponent>();
            InitActivities();
        }
    }
}

