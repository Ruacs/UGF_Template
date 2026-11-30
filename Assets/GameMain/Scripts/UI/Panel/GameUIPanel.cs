using Ads;
using TMPro;
using UnityEngine;

namespace Lokas
{
    public class GameUIPanel : UGuiForm
    {
        [SerializeField] private TMP_Text m_levelTMP;

        protected override void OnOpen(object userData)
        {
            var gameManager = GameEntry.GameManager;
            m_levelTMP.text = "LEVEL " + (gameManager.SubGames.Get(gameManager.PrimaryGameMode)?.DisplayLevel ?? 0);
            base.OnOpen(userData);
            AdsAnalytics.EventWithName("游戏页面_打开");
        }

        protected override void OnClose(bool isShutdown, object userData)
        {
            AdsAnalytics.EventWithName("游戏页面_关闭");
            base.OnClose(isShutdown, userData);
        }
    }
}
