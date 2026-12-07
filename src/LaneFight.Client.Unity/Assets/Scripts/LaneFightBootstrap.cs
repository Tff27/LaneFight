using UnityEngine;

namespace LaneFight.UnityClient
{
    /// <summary>
    /// Spawns the client root in any scene so the milestone scaffold does not
    /// depend on hand-edited scene objects. Replace this with an explicit scene
    /// setup when the lobby and arena become real scenes.
    /// </summary>
    internal static class LaneFightBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (LaneFightGame.Instance != null)
            {
                return;
            }

            GameObject root = new GameObject("LaneFight");
            Object.DontDestroyOnLoad(root);

            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), LaneFightSelfTest.CommandLineFlag) >= 0)
            {
                root.AddComponent<LaneFightSelfTest>();
                return;
            }

            root.AddComponent<LaneFightGame>();
            root.AddComponent<LaneFightLobbyUI>();
            root.AddComponent<LaneFightArenaView>();
        }
    }
}
