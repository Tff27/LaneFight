using System.Globalization;
using LaneFight.Core.Snapshots;
using UnityEngine;

namespace LaneFight.UnityClient
{
    /// <summary>
    /// Debug lobby built with IMGUI so the milestone has a working host/join
    /// flow without authored UI assets. Replace with a uGUI or UI Toolkit lobby
    /// when the visual direction lands; the <see cref="LaneFightGame"/> API stays.
    /// </summary>
    public sealed class LaneFightLobbyUI : MonoBehaviour
    {
        private string _lobbyInput = string.Empty;
        private string _notice = string.Empty;

        private void OnGUI()
        {
            LaneFightGame game = LaneFightGame.Instance;
            if (game == null)
            {
                return;
            }

            GUILayout.BeginArea(new Rect(16f, 16f, 400f, Screen.height - 32f), GUI.skin.box);
            GUILayout.Label("LaneFight " + Application.version);
            GUILayout.Label("Steam: " + game.LocalName);
            GUILayout.Space(8f);

            switch (game.Mode)
            {
                case LaneFightMode.Offline:
                    DrawMenu(game);
                    break;
                case LaneFightMode.Hosting:
                    DrawHosting(game);
                    break;
                case LaneFightMode.Connecting:
                case LaneFightMode.Playing:
                    DrawClient(game);
                    break;
            }

            GUILayout.Space(8f);
            GUILayout.Label("Status: " + game.Status);

            if (_notice.Length > 0)
            {
                GUILayout.Label(_notice);
            }

            GUILayout.EndArea();

            if (game.LatestSnapshot != null)
            {
                DrawScoreboard(game.LatestSnapshot);
            }
        }

        private void DrawMenu(LaneFightGame game)
        {
            if (!game.SteamReady)
            {
                if (GUILayout.Button("Retry Steam"))
                {
                    game.TryInitializeSteam();
                }
            }

            GUI.enabled = game.SteamReady;

            if (GUILayout.Button("Host a lobby"))
            {
                _notice = string.Empty;
                game.Host();
            }

            GUILayout.Space(8f);
            GUILayout.Label("Join by lobby id");
            _lobbyInput = GUILayout.TextField(_lobbyInput ?? string.Empty, 32);

            if (GUILayout.Button("Join lobby"))
            {
                _notice = string.Empty;
                game.Join(_lobbyInput);
            }

            GUI.enabled = true;
        }

        private void DrawHosting(LaneFightGame game)
        {
            GUILayout.Label("Lobby id");
            GUILayout.TextField(game.LobbyId.ToString(CultureInfo.InvariantCulture), 32);

            if (GUILayout.Button("Copy lobby id"))
            {
                GUIUtility.systemCopyBuffer = game.LobbyId.ToString(CultureInfo.InvariantCulture);
                _notice = "Lobby id copied to the clipboard.";
            }

            GUILayout.Label("Connected players: " + game.ConnectedPlayers + " / " + game.Config.ExpectedHeroCount);
            GUILayout.Label("You are player " + game.LocalPlayerId);
            GUILayout.Label("Tick: " + game.Tick);
            GUILayout.Label("WASD move, Space attack, Q/E abilities");

            if (GUILayout.Button("Leave lobby"))
            {
                game.Leave();
                _notice = string.Empty;
            }
        }

        private void DrawClient(LaneFightGame game)
        {
            GUILayout.Label("Lobby id: " + game.LobbyId.ToString(CultureInfo.InvariantCulture));

            if (game.Mode == LaneFightMode.Playing)
            {
                GUILayout.Label("Player id: " + game.LocalPlayerId);
                GUILayout.Label("Tick: " + game.Tick + "  snapshots: " + game.SnapshotsReceived);
                GUILayout.Label("WASD move, Space attack, Q/E abilities");
            }
            else
            {
                GUILayout.Label("Waiting for the host to assign a player slot...");
            }

            if (GUILayout.Button("Leave lobby"))
            {
                game.Leave();
                _notice = string.Empty;
            }
        }

        private static void DrawScoreboard(MatchSnapshot snapshot)
        {
            GUILayout.BeginArea(
                new Rect(Screen.width - 260f, 16f, 244f, Screen.height - 32f),
                GUI.skin.box);
            GUILayout.Label("Heroes (tick " + snapshot.Tick + ")");

            for (int i = 0; i < snapshot.Heroes.Length; i++)
            {
                HeroSnapshot hero = snapshot.Heroes[i];
                GUILayout.Label(
                    "P" + hero.Id
                    + "  team " + hero.Team
                    + "  hp " + hero.Health.ToString("0", CultureInfo.InvariantCulture)
                    + "  k/d " + hero.Kills + "/" + hero.Deaths);
            }

            GUILayout.EndArea();
        }
    }
}
