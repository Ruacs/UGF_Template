using System;
using UnityEngine;

namespace Lokas.Activities.StageChallenge
{
    [CreateAssetMenu(fileName = "StageChallengeActivityDefinition",
        menuName = "GF/Activity/Stage Challenge/Definition")]
    public sealed class StageChallengeActivityDefinition : ActivityModuleDefinition
    {
        [SerializeField] private StageChallengeActivityConfig m_Config;

        public StageChallengeActivityConfig Config => m_Config;

        public override IActivityModule CreateModule()
        {
            if (m_Config == null)
                throw new InvalidOperationException("Stage Challenge definition has no configuration asset.");
            return new StageChallengeActivityModule(m_Config, GameIds)
            {
                ServerUnlockLevel = () => Ads.AdsServerConfig.Common.ChallengeUnlockLevel
            };
        }

#if UNITY_EDITOR
        public void SetInstallationData(StageChallengeActivityConfig config, string[] gameIds,
            ActivityPageDefinition[] pages)
        {
            m_Config = config;
            SetInstallation(StageChallengeActivityModule.Id, gameIds, pages);
        }
#endif
    }
}
