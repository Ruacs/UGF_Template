using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

namespace Lokas.Editor.Tests
{
    public sealed class SubGameResourceInitializationTests
    {
        private GameObject m_Object;
        private TestManager m_Manager;

        [SetUp]
        public void SetUp()
        {
            m_Object = new GameObject(nameof(SubGameResourceInitializationTests));
            m_Manager = m_Object.AddComponent<TestManager>();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(m_Object);

        [Test]
        public void SynchronousInitializationReturnsCompletedTask()
        {
            m_Manager.InitializeResourcesAsync().GetAwaiter().GetResult();
            m_Manager.InitializeResourcesAsync().GetAwaiter().GetResult();

            Assert.That(m_Manager.IsResourcesInitialized, Is.True);
            Assert.That(m_Manager.InitializationCount, Is.EqualTo(1));
        }

        [Test]
        public void ConcurrentRequestsSharePendingInitialization()
        {
            var pending = new UniTaskCompletionSource();
            m_Manager.Initialization = pending.Task;

            UniTask first = m_Manager.InitializeResourcesAsync();
            UniTask second = m_Manager.InitializeResourcesAsync();
            Assert.That(first.Status, Is.EqualTo(UniTaskStatus.Pending));
            Assert.That(second.Status, Is.EqualTo(UniTaskStatus.Pending));

            pending.TrySetResult();
            first.GetAwaiter().GetResult();
            second.GetAwaiter().GetResult();

            Assert.That(m_Manager.IsResourcesInitialized, Is.True);
            Assert.That(m_Manager.InitializationCount, Is.EqualTo(1));
        }

        private sealed class TestManager : SubGameManagerComponent
        {
            public override GameMode GameMode => GameMode.Game;
            public int InitializationCount { get; private set; }
            public UniTask Initialization { get; set; } = UniTask.CompletedTask;

            protected override void Awake() { }

            protected override UniTask OnInitializeResourcesAsync()
            {
                InitializationCount++;
                return Initialization;
            }
        }
    }
}
