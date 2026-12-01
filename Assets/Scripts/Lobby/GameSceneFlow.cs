using System;
using System.Threading.Tasks;
using DwarfSimulator.UI;
using PurrNet;
using PurrNet.Lobby;
using PurrNet.Transports;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DwarfSimulator.Lobby
{
    [DefaultExecutionOrder(-100)]
    [RequireComponent(typeof(GameSession), typeof(NetworkManager))]
    public sealed class GameSceneFlow : MonoBehaviour
    {
        private const float ConnectionTimeout = 30f;
        [SerializeField] private MenuTheme _theme;

        private GameSession _session;
        private NetworkManager _network;

        private void Awake()
        {
            _session = GetComponent<GameSession>();
            _network = GetComponent<NetworkManager>();
#if !UNITY_SERVER
            _session.LoadMenuAsync = ReturnToMenuAsync;
#endif
        }

        private void Start()
        {
            if (_session.isExiting)
                return;

            var screen = GameLoadingScreen.Current;
            if (!screen && _network.shouldAutoStartClient)
                screen = GameLoadingScreen.Show(_theme, "Connecting to the game...", startCovered: true);
            if (screen)
                WaitForPlayerAsync(screen).Forget("[GameSceneFlow] Waiting for the player failed");
        }

        private async Task WaitForPlayerAsync(GameLoadingScreen screen)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + ConnectionTimeout;
            while (this && screen && !_session.isExiting)
            {
                if (_network.clientState == ConnectionState.Connected)
                {
                    if (Player.Player.TryGetLocal(out var player) && player.isOwner && Camera.main &&
                        player.TryGetComponent<Player.CameraSync>(out var camera) && camera.IsFollowingPlayer)
                    {
                        var intro = Player.JourneyCinematic.BeginIntro(player, camera);
                        screen.Dismiss();
                        while (this && screen && !_session.isExiting)
                            await Awaitable.NextFrameAsync();
                        while (this && intro && !_session.isExiting)
                            await Awaitable.NextFrameAsync();
                        if (this && !_session.isExiting && camera)
                            camera.TryCaptureCursor();
                        return;
                    }
                    screen.SetStatus("Waiting for your dwarf...");
                }

                if (Time.realtimeSinceStartupAsDouble >= deadline)
                {
                    _session.ConnectionFailed();
                    return;
                }
                await Awaitable.NextFrameAsync();
            }
        }

        private async Task ReturnToMenuAsync(string sceneName, bool returnToLobby)
        {
            var screen = GameLoadingScreen.Show(_theme, returnToLobby ? "Returning to the lobby..." : "Returning to the menu...");
            try
            {
                await screen.WaitUntilCoveredAsync();
                var operation = SceneManager.LoadSceneAsync(sceneName) ??
                    throw new InvalidOperationException($"Could not load scene '{sceneName}'.");
                await operation;

                var menu = FindAnyObjectByType<LobbyManager>();
                if (!menu)
                    return;

                var initialization = menu.InitializeAsync();
                double deadline = Time.realtimeSinceStartupAsDouble + ConnectionTimeout;
                while (menu && (!initialization.IsCompleted || menu.IsMovingToLobby) &&
                       Time.realtimeSinceStartupAsDouble < deadline)
                    await Awaitable.NextFrameAsync();
                if (initialization.IsCompleted)
                    await initialization;
            }
            finally
            {
                if (screen)
                    screen.Dismiss();
            }
        }

        internal static void HandleLaunchFailure(GameLoadingScreen screen)
        {
            if (GameSession.TryGet(SceneManager.GetActiveScene(), out var session))
                session.ConnectionFailed();
            else if (screen)
                screen.Dismiss();
        }
    }
}
