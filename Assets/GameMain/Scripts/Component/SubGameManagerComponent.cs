using System;
using System.Globalization;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityGameFramework.Runtime;

namespace Lokas
{
    public abstract class SubGameManagerComponent : GameFrameworkComponent
    {
        [SerializeField] private GameState m_CurrentState = GameState.None;
        public GameResult CurrentResult { get; private set; }


        private bool m_IsResourcesInitialized;
        private UniTaskCompletionSource m_ResourceInitializationSource;
        private readonly string m_ActivityFactSessionId = Guid.NewGuid().ToString("N");
        private long m_ActivityFactSequence;

        public abstract GameMode GameMode { get; }
        public virtual string SceneConfigKey => null;
        public virtual Type GameProcedureType => null;
        public virtual int CurrentLevel => 0;
        public virtual int DisplayLevel => CurrentLevel;
        public event Action<int> ProgressChanged;
        protected void NotifyProgressChanged(int level) => ProgressChanged?.Invoke(level);
        public virtual void InitializeModule(SaveDataStore store) { }
        public virtual RewardDefinitionSO ResolveLegacyPropDefinition(PropType type) => null;

        public virtual bool ValidateQuantityRewards(System.Collections.Generic.IReadOnlyList<QuantityReward> rewards, int goldCost, out string reason)
        {
            reason = "This game has no quantity reward receiver.";
            return false;
        }

        public virtual bool TryGrantQuantityRewards(System.Collections.Generic.IReadOnlyList<QuantityReward> rewards, int goldCost, string grantId, out string reason)
        {
            reason = "This game has no quantity reward receiver.";
            return false;
        }

        public virtual bool CanGrantProp(PropType type) => false;
        public virtual bool TryGrantProp(PropType type, int count) => false;
        public virtual bool SupportsBlockCountSetting => false;
        public virtual bool ShowBlockCount { get => false; set { } }
        public virtual bool TryConsumeBlockCountHint() => false;

        public GameState CurrentState => m_CurrentState;
        public bool IsPlaying => m_CurrentState == GameState.Playing;
        public bool IsPaused => m_CurrentState == GameState.Paused;
        public bool IsGameOver => m_CurrentState == GameState.GameOver;
        public bool IsResourcesInitialized => m_IsResourcesInitialized;

        public UniTask InitializeResourcesAsync()
        {
            if (m_IsResourcesInitialized)
            {
                return UniTask.CompletedTask;
            }

            if (m_ResourceInitializationSource != null)
            {
                return m_ResourceInitializationSource.Task;
            }

            var source = new UniTaskCompletionSource();
            m_ResourceInitializationSource = source;
            InitializeResourcesInternalAsync(source).Forget();
            return source.Task;
        }

        protected virtual UniTask OnInitializeResourcesAsync()
        {
            return UniTask.CompletedTask;
        }

        private async UniTaskVoid InitializeResourcesInternalAsync(UniTaskCompletionSource source)
        {
            try
            {
                await OnInitializeResourcesAsync();
                m_IsResourcesInitialized = true;
                source.TrySetResult();
            }
            catch (Exception exception)
            {
                Log.Error("Initialize sub game '{0}' resources failed: {1}", GameMode, exception);
                source.TrySetException(exception);
            }
            finally
            {
                m_ResourceInitializationSource = null;
            }
        }

        public virtual void GameStart()
        {
            ChangeState(GameState.Playing);
        }

        public virtual void PauseGame()
        {
            if (m_CurrentState != GameState.Playing) return;
            ChangeState(GameState.Paused);
        }

        public virtual void ResumeGame()
        {
            if (m_CurrentState != GameState.Paused) return;
            ChangeState(GameState.Playing);
        }

        public virtual void GameOver()
        {
            if (m_CurrentState == GameState.None) return;
            ChangeState(GameState.GameOver);
        }

        public virtual void ReturnMenu()
        {
            if (m_CurrentState == GameState.None) return;
            if (m_CurrentState == GameState.Playing || m_CurrentState == GameState.Paused)
                PublishLevelCompletedFacts(false);
            ChangeState(GameState.Menu);
        }

        public virtual void Restart()
        {
            if (m_CurrentState == GameState.None) return;
            if (m_CurrentState == GameState.Playing || m_CurrentState == GameState.Paused)
                PublishLevelCompletedFacts(false);
            ChangeState(GameState.Restart);
        }

        public virtual void ResetGame()
        {
            ChangeState(GameState.None);
        }

        protected void ChangeState(GameState newState)
        {
            if (m_CurrentState == newState) return;

            GameState previous = m_CurrentState;
            m_CurrentState = newState;

            GameEntry.GameManager?.HandleLevelStateChanged(GameMode, previous, newState);
            GameEntry.Event.Fire(this, GameStateChangedEventArgs.Create(previous, newState));
        }


        public virtual void GameWin()
        {
            if (m_CurrentState == GameState.None || m_CurrentState == GameState.GameOver) return;
            CurrentResult = GameResult.Win;
            PublishLevelCompletedFacts(true);
            GameOver();
        }

        private void PublishLevelCompletedFacts(bool won)
        {
            if (GameEntry.Event == null) return;

            long sequence = ++m_ActivityFactSequence;
            string gameId = GameMode.ToString();
            string levelId = CurrentLevel.ToString(CultureInfo.InvariantCulture);
            string factId = string.Concat(m_ActivityFactSessionId, ":", sequence.ToString(CultureInfo.InvariantCulture));
            var fact = new ActivityLevelCompletedFact(factId, gameId, m_ActivityFactSessionId, sequence,
                DateTimeOffset.UtcNow, levelId, won);
            GameEntry.Event.Fire(this, ActivityGameFactEventArgs.Create(fact));

            // 兼容现有任务系统；它此前只有编辑器快捷键会发出通关事件。
            if (won) GameEntry.Event.Fire(this, LevelPassedEventArgs.Create(levelId));
        }

        public virtual void GameFail()
        {
            if (m_CurrentState == GameState.None || m_CurrentState == GameState.GameOver) return;
            CurrentResult = GameResult.Fail;
            PublishLevelCompletedFacts(false);
            GameOver();
        }
    }
}
