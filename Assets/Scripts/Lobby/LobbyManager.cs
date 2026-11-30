using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;
using PurrNet.Lobby;
using PurrNet.UI;
using Unity.Cinemachine;
using DwarfSimulator.UI;
using DwarfSimulator.Audio;

namespace DwarfSimulator.Lobby
{
    public class LobbyManager : MonoBehaviour
    {
        [SerializeField] private GameOrchestrator _orchestrator;
        [SerializeField] private ViewStack _stack;
        [SerializeField] private MenuTheme _menuTheme;
        [SerializeField] private RectTransform _settingsBoard;

        [SerializeField] private GameObject _mainMenuContent;
        [SerializeField] private GameObject _joinMenuContent;
        [SerializeField] private GameObject _customiseMenuContent;
        [SerializeField] private TMP_InputField _codeField;
        [SerializeField] private string _lobbyName = "Dwarf_Simulator";
        [SerializeField] private int _maxPlayer = 4;
        [SerializeField] private CinemachineSplineDolly _splineDolly;
        [SerializeField] private int _dollyDotSettings = 0;
        [SerializeField] private int _dollyDotMain = 2;
        [SerializeField] private int _dollyDotLobby = 4;
        [SerializeField] private float _dollySpeed = 1;
        private float _cameraTargetPosition;

        private LobbyView lobbyView;

        private bool _cancelling;
        private bool _failed;
        private bool _unsubscribed;
        private MatchmakingTicket? _currentTicket;

        private LobbyProvider _subscribedProvider;
        private MatchmakingProvider _matchMakingProvider;
        private Task _initializationTask;
        private bool _lobbyOperationInProgress;
        private GameSettingsPanel _settings;
        private bool _settingsOpen;
        private float _settingsReturnPosition;

        internal MenuTheme Theme => _menuTheme;
        internal bool IsMovingToLobby => lobbyView.lobby != null &&
            !Mathf.Approximately(_splineDolly.CameraPosition, _dollyDotLobby);

        void Awake()
        {
            if (TryGetComponent<AudioSource>(out _) && !TryGetComponent<AudioCategoryVolume>(out _))
                gameObject.AddComponent<AudioCategoryVolume>();
            _orchestrator.Activate();
            lobbyView = GetComponent<LobbyView>();
            _cameraTargetPosition = _dollyDotMain;
            showMainMenu();
            if (_menuTheme && _settingsBoard)
            {
                _settings = GameSettingsPanel.ShowOnBoard(_settingsBoard, _menuTheme, GetComponent<AudioSource>(), () =>
                {
                    _settingsOpen = false;
                    _cameraTargetPosition = _settingsReturnPosition;
                }, () => BackInput.TryConsume());
            }
        }

        private void Start()
        {
            Initialize();
        }

        private void OnDestroy()
        {
            if (_settings)
                Destroy(_settings.gameObject);

            UnsubscribeExternalJoin();
            if (_codeField)
                _codeField.onSubmit.RemoveListener(OnCodeSubmit);

            if (_matchMakingProvider)
            {
                _matchMakingProvider.onStatusChanged -= OnStatusChanged;
                _matchMakingProvider.onMatchFound -= OnMatchFound;
                _matchMakingProvider.onMatchmakingError -= OnMatchmakingError;
            }
        }

        public void Initialize()
        {
            _codeField.onSubmit.RemoveListener(OnCodeSubmit);
            _codeField.text = "";
            _codeField.ActivateInputField();
            _codeField.onSubmit.AddListener(OnCodeSubmit);

            if (_matchMakingProvider)
            {
                _matchMakingProvider.onStatusChanged -= OnStatusChanged;
                _matchMakingProvider.onMatchFound -= OnMatchFound;
                _matchMakingProvider.onMatchmakingError -= OnMatchmakingError;
            }
            _matchMakingProvider = _orchestrator.matchmakingProvider;
            if (_matchMakingProvider) 
            {
                _matchMakingProvider.onStatusChanged += OnStatusChanged;
                _matchMakingProvider.onMatchFound += OnMatchFound;
                _matchMakingProvider.onMatchmakingError += OnMatchmakingError;
            }

            InitializeAsync().Forget("[LobbyManager] Initialize failed");
        }

        public Task InitializeAsync()
        {
            if (_initializationTask is { IsFaulted: true } or { IsCanceled: true })
                _initializationTask = null;
            return _initializationTask ??= InitializeProvidersAsync();
        }

        private async Task InitializeProvidersAsync()
        {
            bool returningFromGame = _orchestrator.lastExitReason != GameExitReason.None;
            if (_orchestrator.sessionProvider)
            {
                if (!returningFromGame || !_orchestrator.sessionProvider.isLoggedIn)
                    await _orchestrator.sessionProvider.Login(_stack);
                if (!_orchestrator.sessionProvider.isLoggedIn)
                    throw new InvalidOperationException(
                        $"Session provider '{_orchestrator.sessionProvider.name}' did not produce a logged-in EOS user.");
            }

            if (_orchestrator.lobbyProvider)
                await _orchestrator.lobbyProvider.Initialize();

            if (_orchestrator.matchmakingProvider)
                await _orchestrator.matchmakingProvider.Initialize();

            if (_orchestrator.gameAllocator)
                await _orchestrator.gameAllocator.Initialize();

            if (!this)
                return;

            SubscribeExternalJoin();
            if (returningFromGame && _orchestrator.activeLobby?.localPlayer != null)
                lobbyView.Setup(_orchestrator.activeLobby, _orchestrator, _orchestrator.previousGameConnection);
            if (_orchestrator.lastExitReason == GameExitReason.ConnectionLost)
                Toaster.PushError("Connection lost", "Could not connect to the game.");
            _orchestrator.lastExitReason = GameExitReason.None;
            _orchestrator.previousGameConnection = null;
        }

        // Update is called once per frame
        void Update()
        {
            if (_settingsOpen && !GameLoadingScreen.Current && BackInput.WasBackPressed() && BackInput.TryConsume())
                _settings.Back();

            _splineDolly.CameraPosition = Mathf.MoveTowards(
                _splineDolly.CameraPosition,
                _cameraTargetPosition,
                _dollySpeed * Time.deltaTime
            );
        }

        public void showJoinMenu()
        {
            _customiseMenuContent.SetActive(false);
            _mainMenuContent.SetActive(false);
            _joinMenuContent.SetActive(true);
        }

        public void showMainMenu()
        {
            _customiseMenuContent.SetActive(false);
            _joinMenuContent.SetActive(false);
            _mainMenuContent.SetActive(true);
        }

        public void showCustomiseMenu()
        {
            _customiseMenuContent.SetActive(true);
            _mainMenuContent.SetActive(false);
            _joinMenuContent.SetActive(false);

            Canvas.ForceUpdateCanvases();

            RectTransform rect = _customiseMenuContent.GetComponent<RectTransform>();
            LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
        }

        public void GoToSettings()
        {
            if (!_settings || _settingsOpen)
                return;

            _settingsReturnPosition = _cameraTargetPosition;
            _cameraTargetPosition = _dollyDotSettings;
            _settingsOpen = true;
            _settings.FocusBoard();
        }

        public void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void GoToMainMenu()
        {
            if (_settingsOpen)
                _settings.Close();
            _cameraTargetPosition = _dollyDotMain;
        }

        public void GoToLobby()
        {
            if (_settingsOpen)
                _settings.Close();
            _cameraTargetPosition = _dollyDotLobby;
        }

        public void CreateLobby()
        {

            // UiTask.Run(CreateLobbyAsync, "Lobby Creation Failed", _loadingOverlay, closeGuard: _closeParentView);
            UiTask.Run(() => RunLobbyOperation(CreateLobbyAsync), "Lobby Creation Failed");
        }

        private async Task RunLobbyOperation(Func<Task> operation)
        {
            if (_lobbyOperationInProgress)
                return;

            _lobbyOperationInProgress = true;
            try
            {
                await InitializeAsync();
                if (this)
                    await operation();
            }
            finally
            {
                _lobbyOperationInProgress = false;
            }
        }

        private async Task CreateLobbyAsync()
        {
            if (lobbyView.lobby != null || _currentTicket.HasValue)
                return;
            var lobbySettings = new LobbySettings
            {
                maxPlayers = _maxPlayer,
                visibility = LobbyVisibility.Private,
                name = _lobbyName,
                metadata = new Dictionary<string, string> { [LobbyView.LOBBY_PUBLIC] = "0" }
            };

            var response = await _orchestrator.lobbyProvider.CreateLobby(lobbySettings);
            
            if (!this)
            {
                response.lobby?.LeaveLobby();
                return;
            }

            if (!response.success)
            {
                // Toaster.Push("Lobby Creation Failed", response.error, true);
                Debug.LogError($"Lobby Creation Failed: {response.error}");
                return;
            }

            lobbyView.Setup(response.lobby, _orchestrator);
        }
        private void SubscribeExternalJoin()
        {
            UnsubscribeExternalJoin();

            if (_orchestrator.lobbyProvider)
            {
                _subscribedProvider = _orchestrator.lobbyProvider;
                _subscribedProvider.onExternalJoinRequested += OnExternalJoinRequested;
            }
        }

        private void UnsubscribeExternalJoin()
        {
            if (_subscribedProvider)
                _subscribedProvider.onExternalJoinRequested -= OnExternalJoinRequested;
            _subscribedProvider = null;
        }

        private void OnExternalJoinRequested(string lobbyId)
        {
            RunLobbyOperation(() => JoinExternalAsync(lobbyId)).Forget("[LobbyManager] External join failed");
        }

        /// <summary>
        /// Handles a platform join request (e.g. an accepted Steam overlay invite):
        /// leaves the current lobby if any, joins the requested one behind a loading
        /// view, and opens the lobby screen.
        /// </summary>
        private async Task JoinExternalAsync(string lobbyId)
        {
            var provider = _orchestrator.lobbyProvider;
            if (!provider || string.IsNullOrEmpty(lobbyId))
                return;

            if (!provider.capabilities.Has(LobbyCapabilities.JoinLobbyById))
                return;

            if (_orchestrator.activeLobby?.id == lobbyId)
                return;

            lobbyView.LeaveLobby();

            var loadingView = _stack.Push<LoadingView>();
            loadingView.Setup("Joining lobby ...");

            try
            {
                var response = await provider.JoinLobby(lobbyId);

                if (!this)
                {
                    response.lobby?.LeaveLobby();
                    return;
                }

                if (!response.success)
                {
                    Toaster.PushError("Failed to join lobby", response.error);
                    return;
                }

                lobbyView.Setup(response.lobby, _orchestrator);
            }
            catch (Exception e)
            {
                Toaster.PushError("Failed to join lobby", e);
                Debug.LogException(e);
            }
            finally
            {
                if (loadingView)
                    loadingView.PopMe();
            }
        }

        #region Join with code

        private void OnCodeSubmit(string text)
        {
            CodeSubmit();
        }

        public void CodeSubmit()
        {
            UiTask.Run(() => RunLobbyOperation(CodeSubmitAsync), "Join Failed");
        }

        private async Task CodeSubmitAsync()
        {
            if (lobbyView.lobby != null || _currentTicket.HasValue || string.IsNullOrWhiteSpace(_codeField.text))
                return;

            var code = _codeField.text.Trim();
            // New EOS codes use uppercase letters; keep older full ids usable.
            if (code.Length <= 8)
                code = code.ToUpperInvariant();
            var response = await _orchestrator.lobbyProvider.JoinLobbyByCode(code);

            if (!this)
            {
                response.lobby?.LeaveLobby();
                return;
            }

            if (!response.success)
            {
                // Toaster.Push("Join Failed", response.error, true);
                Debug.LogError($"Join Failed: {response.error}");
                return;
            }

            if (response.lobby.isOwner)
            {
                Debug.LogWarning($"[Lobby] Join by code returned the owner identity: EOS={response.lobby.localPlayer?.id}. " +
                    "If another instance created this lobby, compare its local EOS id: both instances may be using the same EOS account.", this);
            }

            lobbyView.Setup(response.lobby, _orchestrator);
        }

        #endregion

        #region Matchmaking

        public void MatchMaking()
        {
            UiTask.Run(() => RunLobbyOperation(() => StartMatchmakingAsync(new MatchmakingRequest
            {
                // A non-empty gameMode makes the generic matchmaker require its
                // own matchmaking markers, excluding manually created public rooms.
                gameMode = string.Empty,
                attributes = new Dictionary<string, string> { [LobbyView.LOBBY_PUBLIC] = "1" }
            })), "Matchmaking Failed");
        }

        private async Task StartMatchmakingAsync(MatchmakingRequest request)
        {
            if (lobbyView.lobby != null || _currentTicket.HasValue)
                return;
            if (!_matchMakingProvider)
                throw new InvalidOperationException("No matchmaking provider is configured.");

            _failed = false;
            _cancelling = false;
            var response = await _matchMakingProvider.StartMatchmaking(request);

            if (!this)
            {
                if (response.success)
                    await _matchMakingProvider.CancelMatchmaking(response.ticket);
                return;
            }

            if (!response.success)
            {
                Debug.LogError("Matchmaking failed " + response.error);
                // PopMe();
            }
            else if (!_failed && lobbyView.lobby == null && !_cancelling)
            {
                _currentTicket = response.ticket;
            }
        }

        private void OnMatchFound(MatchmakingTicket ticket, MatchResult result)
        {
            _currentTicket = null;
            _cancelling = false;
            if (result.lobby != null)
            {
                lobbyView.Setup(result.lobby, _orchestrator);
                return;
            }

            StartGameFromMatch(result).Forget("[MatchmakingView] StartGameFromMatch failed");
        }

        private async Task StartGameFromMatch(MatchResult result)
        {
            _orchestrator.activeLobby = null;
            var allocator = _orchestrator.gameAllocator;
            var screen = GameLoadingScreen.Show(_menuTheme, "Preparing the game...");

            try
            {
                await screen.WaitUntilCoveredAsync();
                var response = await allocator.AllocateGame(result);

                if (!response.success)
                    throw new Exception(response.error);

                screen.SetStatus("Loading the world...");
                await allocator.LoadGame(result);
                if (!GameSession.TryGet(SceneManager.GetActiveScene(), out var session) || !session.isExiting)
                {
                    screen.SetStatus("Connecting to the game...");
                    allocator.Connect(response.connection, result.isHost);
                }
            }
            catch (Exception e)
            {
                Toaster.PushError("Failed to start game", e);
                Debug.LogException(e, allocator);
                GameSceneFlow.HandleLaunchFailure(screen);
            }
        }

        public void Cancel()
        {
            if (_cancelling)
                return;

            if (!_currentTicket.HasValue)
            {
                Debug.LogError("Failed to cancel");
                return;
            }

            _cancelling = true;
            CancelAsync(_currentTicket.Value).Forget("[MatchmakingView] CancelMatchmaking failed");
        }

        private async Task CancelAsync(MatchmakingTicket ticket)
        {
            var response = await _matchMakingProvider.CancelMatchmaking(ticket);

            if (!this)
                return;

            _cancelling = false;
            if (!response.success)
                Debug.LogError("Failed to cancel");
                //  Toaster.Push($"Failed to cancel", response.error, true);
        }

        private void OnStatusChanged(MatchmakingTicket ticket, MatchmakingStatus status)
        {
            if (status == MatchmakingStatus.Searching)
                _currentTicket = ticket;
            else if (status == MatchmakingStatus.Found || status == MatchmakingStatus.Cancelled ||
                     status == MatchmakingStatus.Failed)
                _currentTicket = null;

            // TODO : 
            // _message.text = $"Matchmaking: {status}";

            if (status is MatchmakingStatus.Failed && !_failed)
            {
                _failed = true;
                Debug.LogError("Matchmaking failed");
            }
        }

        private void OnMatchmakingError(MatchmakingTicket ticket, string error)
        {
            if (_failed)
                return;

            _failed = true;
            _currentTicket = null;
            Debug.LogError("Matchmaking failed : " + error);
        }

        #endregion
    }
}
