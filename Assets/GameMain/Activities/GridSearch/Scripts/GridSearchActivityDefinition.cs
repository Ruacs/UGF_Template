using System;
using UnityEngine;

namespace Lokas.Activities.GridSearch
{
    [CreateAssetMenu(fileName = "GridSearchActivityDefinition", menuName = "GF/Activity/GridSearch/Definition")]
    public sealed class GridSearchActivityDefinition : ActivityModuleDefinition
    {
        [SerializeField] private GridSearchActivityConfig m_Config;

        public GridSearchActivityConfig Config => m_Config;

        public override IActivityModule CreateModule()
        {
            if (m_Config == null)
                throw new InvalidOperationException("GridSearch definition has no configuration asset.");
            return new GridSearchActivityModule(m_Config)
            {
                ServerUnlockLevel = () => Ads.AdsServerConfig.Common.GridSearchUnlockLevel
            };
        }

#if UNITY_EDITOR
        public void SetInstallationData(GridSearchActivityConfig config, string[] gameIds,
            ActivityPageDefinition[] pages)
        {
            m_Config = config;
            SetInstallation(GridSearchActivityModule.Id, gameIds, pages);
        }
#endif
    }
}
