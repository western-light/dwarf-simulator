using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using PurrNet.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using PurrNet.Lobby;
using PurrNet;
using PurrNet.Transports;
using DwarfSimulator.Player;
using DwarfSimulator.UI;
using PurrNet.Voice;

#if !EOS_DISABLE
using Epic.OnlineServices;
using Epic.OnlineServices.Lobby;
using PlayEveryWare.EpicOnlineServices;
#endif

namespace DwarfSimulator.Lobby
{
    [DefaultExecutionOrder(1000)]
    public class LobbyView : MonoBehaviour
    {
        private const string CUSTOM_KEY = "CUSTOM";

        public const string LOBBY_STATUS_STRING = "LOBBY_STATUS_STRING";
        public const string LOBBY_STATUS_DETAILS_STRING = "LOBBY_STATUS_DETAILS_STRING";
        public const string LOBBY_CONN_INFO = GameStartKeys.ConnInfo;
        public const string LOBBY_PUBLIC = "LOBBY_PUBLIC";

        [SerializeField, Range(1, JourneyTeams.PlayerCount)] private int _minPlayerCount = 2;
        [Space]

        [SerializeField] private List<GameObject> _rocks;
        [SerializeField] private GameObject _prefabPerso;
        [SerializeField] private Vector3 _persoOffset;
        [SerializeField] private Vector3 _persoScale;
        [SerializeField] private TMP_InputField _lobbyCode;
        [SerializeField] private Button _copyCodeButton;
        [SerializeField] private Button _visibilityButton;
        [SerializeField] private TMP_Text _visibilityLabel;
        [SerializeField] private Image _visibilityIcon;
        [SerializeField] private Sprite _publicIcon;
        [SerializeField] private Sprite _privateIcon;
        [SerializeField] private GameObject _startButton;
        [Space]


        [SerializeField] private LobbyManager _lobbyManager;

        [Space]
        [SerializeField] private TMP_Text _lobbyStatus;
        [SerializeField] private TMP_Text _lobbyStatusDetails;
        [Space]
        [SerializeField] private bool _connectToPurrnetInLobby = true;
        [SerializeField] private LobbyConnectionProvider _lobbyConnection;
        [SerializeField] private NetworkManager _networkManager;

        private TMP_InputField _seedField;
        private ILobby _lobby;
        private bool _lobbyConnected;
        private bool _gameStarted;
        private bool _loadingGame;
        private bool _closingLobby;
        private string _localPlayerId;
        private bool _readyStateInitialized;
        private bool _wasReady = true;
        private bool _lobbyEventsUnsubscribed;
        private string _connectedHostId;
        private bool _isPublic;
        private ILobby _visibilityChangeLobby;
        private string _previousGameConnection;

        private GameOrchestrator _orchestrator;

        public ILobby lobby => _lobby;
        private readonly Dictionary<IPlayer, GameObject> _uiPlayerEntry = new();


        public void Setup(ILobby lobby, GameOrchestrator orchestrator, string previousGameConnection = null)
        {
            if (lobby == null || !orchestrator)
                throw new ArgumentException("A lobby and an orchestrator are required.");

            if (_lobby != null && !ReferenceEquals(_lobby, lobby))
                LeaveLobby();

            UnsubscribeLobbyEvents();
            DisconnectFromLobby();
            ClearPlayerEntries();

            _orchestrator = orchestrator;
            _readyStateInitialized = false;
            _lobbyEventsUnsubscribed = false;
            _gameStarted = false;
            _loadingGame = false;
            _closingLobby = false;
            _localPlayerId = lobby?.localPlayer?.id;
            _previousGameConnection = previousGameConnection;
            _lobby = lobby;
            ResetStatusLabels();
            _orchestrator.activeLobby = lobby;
            _isPublic = ReadPublicVisibility(lobby);
            RefreshLobbyCode();
            RefreshOwnerControls();

            // Destruction is terminal and replays on subscription. Observe it before
            // replaying player joins, which can otherwise start a transient connection
            // to a lobby that was already destroyed while this view was loading.
            _lobby.onLobbyDestroyed += OnLobbyDestroyed;
            if (_closingLobby)
                return;

            _lobby.onPlayerLeft += OnPlayerLeft;
            _lobby.onPlayerUpdated += OnPlayerUpdated;
            _lobby.onOwnerChanged += OnOwnerChanged;
            _lobby.onPlayerJoined += OnPlayerJoined;

            _lobby.lobbyData.onDataChanged += OnMetadata;

            PublishLocalCustomisation();
            showRock();
            RenderPlayerList(lobby);
            ConnectToLobby(lobby);
            _lobbyManager.GoToLobby();

            if (previousGameConnection != null && _lobby.isOwner)
            {
                _lobby.lobbyData.SetData(LOBBY_STATUS_STRING, _lobbyStatus.text);
                _lobby.lobbyData.SetData(LOBBY_STATUS_DETAILS_STRING, _lobbyStatusDetails.text);
            }
            else if (previousGameConnection == null)
            {
                if (_lobby.lobbyData.TryGetData(LOBBY_STATUS_STRING, out var lobbyStatus))
                    OnMetadata(LOBBY_STATUS_STRING, lobbyStatus);
                if (_lobby.lobbyData.TryGetData(LOBBY_STATUS_DETAILS_STRING, out var lobbyStatusDetails))
                    OnMetadata(LOBBY_STATUS_DETAILS_STRING, lobbyStatusDetails);
            }
            if (_lobby.lobbyData.TryGetData(LOBBY_CONN_INFO, out var lobbyConnInfo))
                OnMetadata(LOBBY_CONN_INFO, lobbyConnInfo);

        }

        void OnEnable()
        {
            RefreshLobbyCode();
            RefreshOwnerControls();
        }

        private void LateUpdate()
        {
            if (_lobby?.localPlayer == null || _closingLobby)
                return;

            string localId = _lobby.localPlayer.id;
            foreach (var entry in _uiPlayerEntry)
            {
                if (!entry.Value || !entry.Value.TryGetComponent(out VoiceMouth mouth))
                    continue;

                PurrVoicePlayer voice = null;
                foreach (var endpoint in LobbyVoiceEndpoint.Active)
                {
                    bool isMatch = entry.Key.id == localId ? endpoint.isOwner :
                        !endpoint.isOwner && endpoint.MemberId == entry.Key.id;
                    if (!isMatch)
                        continue;
                    voice = endpoint.Voice;
                    break;
                }
                mouth.SetSource(voice);
            }
        }

        private void OnDestroy()
        {
            // The game scene keeps membership in the shared orchestrator.
            _closingLobby = true;
            UnsubscribeLobbyEvents();
            DisconnectFromLobby();
            if (!_loadingGame)
            {
                ClearActiveLobby();
                _lobby?.LeaveLobby();
            }
            _lobby = null;
            ClearPlayerEntries();
        }


        public void ButtonStartGame()
        {
            StartGame();
        }

        private bool CanStartGame()
        {
            return _lobby != null && !_closingLobby && !_gameStarted &&
                   _lobby.isOwner && HasValidPlayerCount(_lobby.players.Count);
        }

        // Between the minimum set in the inspector and the 8 seats of the journey (4 teams of 2).
        private bool HasValidPlayerCount(int count)
        {
            return count >= Mathf.Clamp(_minPlayerCount, 1, JourneyTeams.PlayerCount) && count <= JourneyTeams.PlayerCount;
        }

        private void SetLoadingStatus()
        {
            if (_lobby.isOwner)
            {
                _lobbyStatusDetails.text = "LOADING ...";
                _lobby.lobbyData.SetData(LOBBY_STATUS_DETAILS_STRING, _lobbyStatusDetails.text);
            }
        }

        public void CopyLobbyCodeToClipboard()
        {
            var code = _lobby?.joinCode;
            if (!_closingLobby && !string.IsNullOrEmpty(code))
                GUIUtility.systemCopyBuffer = code;
        }

        private void RefreshLobbyCode()
        {
            string code = _closingLobby ? string.Empty : _lobby?.joinCode ?? string.Empty;
            _lobbyCode.SetTextWithoutNotify(code);
            _copyCodeButton.interactable = code.Length > 0;
        }

        public void ToggleVisibility()
        {
            if (CanChangeVisibility())
                ChangeVisibilityAsync(_lobby, !_isPublic).Forget("[Lobby] Visibility change failed");
        }

        private bool CanChangeVisibility()
        {
            return _lobby?.isOwner == true && !_closingLobby && !_gameStarted &&
                   !ReferenceEquals(_visibilityChangeLobby, _lobby);
        }

        private void RefreshVisibilityButton()
        {
            _visibilityButton.interactable = CanChangeVisibility();
            _visibilityLabel.text = _isPublic ? "Public" : "Private";
            _visibilityIcon.sprite = _isPublic ? _publicIcon : _privateIcon;
        }

        private void RefreshOwnerControls()
        {
            bool isOwner = _lobby?.isOwner == true && !_closingLobby;
            RefreshVisibilityButton();
            if (!_seedField)
                CreateSeedField();
            _seedField.interactable = isOwner && !_gameStarted;
            SetOwnerControlState(_startButton, isOwner);
            RefreshStartButton();
        }

        private void CreateSeedField()
        {
            var codeRect = (RectTransform)_lobbyCode.transform;
            var row = (RectTransform)codeRect.parent;
            _seedField = Instantiate(_lobbyCode, row.parent);
            _seedField.name = "World Seed";
            _seedField.transform.SetSiblingIndex(row.GetSiblingIndex() + 1);
            var rect = (RectTransform)_seedField.transform;
            rect.sizeDelta = new Vector2(row.sizeDelta.x, codeRect.sizeDelta.y);
            _seedField.readOnly = false;
            _seedField.contentType = TMP_InputField.ContentType.IntegerNumber;
            _seedField.characterLimit = 11;
            _seedField.SetTextWithoutNotify(string.Empty);

            var text = _seedField.textComponent;
            var placeholder = Instantiate(text, text.transform.parent);
            placeholder.name = "Seed Placeholder";
            placeholder.text = "World seed (blank = random)";
            placeholder.alpha = .65f;
            _seedField.placeholder = placeholder;
        }

        private void RefreshStartButton()
        {
            if (_startButton && _startButton.TryGetComponent<Button>(out var button))
                button.interactable = CanStartGame();
        }

        private static void SetOwnerControlState(GameObject control, bool isOwner)
        {
            if (!control)
                return;

            if (!control.TryGetComponent<CanvasGroup>(out var group))
                group = control.AddComponent<CanvasGroup>();
            group.alpha = isOwner ? 1f : 0.4f;
            group.interactable = isOwner;
            group.blocksRaycasts = isOwner;
        }

        private static bool ReadPublicVisibility(ILobby lobby)
        {
#if !EOS_DISABLE
            var api = EOSManager.Instance.GetEOSLobbyInterface();
            if (api != null)
            {
                var options = new CopyLobbyDetailsHandleOptions
                {
                    LobbyId = lobby.id,
                    LocalUserId = EOSManager.Instance.GetProductUserId()
                };
                if (api.CopyLobbyDetailsHandle(ref options, out var details) == Result.Success)
                {
                    try
                    {
                        var infoOptions = new LobbyDetailsCopyInfoOptions();
                        if (details.CopyInfo(ref infoOptions, out var info) == Result.Success && info.HasValue)
                            return info.Value.PermissionLevel == LobbyPermissionLevel.Publicadvertised;
                    }
                    finally
                    {
                        details.Release();
                    }
                }
            }
#endif
            return lobby.lobbyData.GetData(LOBBY_PUBLIC) == "1";
        }

        private async Task ChangeVisibilityAsync(ILobby targetLobby, bool isPublic)
        {
            _visibilityChangeLobby = targetLobby;
            // Display the confirmed value until EOS accepts the change.
            RefreshVisibilityButton();
            try
            {
                await SetEOSVisibilityAsync(targetLobby, isPublic);
                if (!this || _closingLobby || !ReferenceEquals(_lobby, targetLobby))
                    return;

                _isPublic = isPublic;
                targetLobby.lobbyData.SetData(LOBBY_PUBLIC, isPublic ? "1" : "0");
            }
            finally
            {
                if (ReferenceEquals(_visibilityChangeLobby, targetLobby))
                    _visibilityChangeLobby = null;
                if (this && ReferenceEquals(_lobby, targetLobby))
                    RefreshVisibilityButton();
            }
        }

        private static async Task SetEOSVisibilityAsync(ILobby lobby, bool isPublic)
        {
#if !EOS_DISABLE
            var api = EOSManager.Instance.GetEOSLobbyInterface();
            var options = new UpdateLobbyModificationOptions
            {
                LobbyId = lobby.id,
                LocalUserId = EOSManager.Instance.GetProductUserId()
            };
            if (api == null)
                throw new InvalidOperationException("EOS lobbies are not initialized.");

            var result = api.UpdateLobbyModification(ref options, out var modification);
            if (result != Result.Success)
                throw new InvalidOperationException($"Cannot edit lobby visibility: {result}");

            try
            {
                var permission = new LobbyModificationSetPermissionLevelOptions
                {
                    PermissionLevel = isPublic ? LobbyPermissionLevel.Publicadvertised : LobbyPermissionLevel.Inviteonly
                };
                result = modification.SetPermissionLevel(ref permission);
                if (result != Result.Success)
                    throw new InvalidOperationException($"Cannot set lobby visibility: {result}");

                var completion = new TaskCompletionSource<Result>();
                var update = new UpdateLobbyOptions { LobbyModificationHandle = modification };
                api.UpdateLobby(ref update, null, (ref UpdateLobbyCallbackInfo info) =>
                {
                    if (Common.IsOperationComplete(info.ResultCode))
                        completion.TrySetResult(info.ResultCode);
                });
                result = await completion.Task;
                if (result != Result.Success)
                    throw new InvalidOperationException($"EOS rejected the visibility change: {result}");
            }
            finally
            {
                modification.Release();
            }
#else
            throw new NotSupportedException("EOS is disabled; lobby visibility cannot be changed.");
#endif
        }

        public void LeaveLobby()
        {
            if (_closingLobby)
                return;

            var lobby = _lobby;
            CloseLobbyView();
            lobby?.LeaveLobby();
        }

        private void showRock()
        {
            for (int i = 0; i < _rocks.Count; i++)
            {
                if (_rocks[i])
                    _rocks[i].SetActive(i < _lobby.maxPlayers);
            }
        }

        private void UnsubscribeLobbyEvents()
        {
            if (_lobbyEventsUnsubscribed || _lobby == null)
                return;

            _lobbyEventsUnsubscribed = true;
            _lobby.onPlayerJoined -= OnPlayerJoined;
            _lobby.onPlayerLeft -= OnPlayerLeft;
            _lobby.onPlayerUpdated -= OnPlayerUpdated;
            _lobby.onLobbyDestroyed -= OnLobbyDestroyed;
            _lobby.onOwnerChanged -= OnOwnerChanged;
            _lobby.lobbyData.onDataChanged -= OnMetadata;
        }

        private void DisconnectFromLobby()
        {
            // Clear this first because stopping the transport can synchronously
            // invoke lobby/provider callbacks.
            bool wasConnected = _lobbyConnected;
            _lobbyConnected = false;
            _connectedHostId = null;

            var manager = ResolveNetworkManager();
            // EOS StopListening clears its host-loopback flag. Stop the local
            // client first, while Disconnect can still recognise that loopback.
            if (manager && manager.transport)
                manager.StopClient();

            // LeftLobby also cancels the provider's pending automatic restarts.
            if (wasConnected && _lobby != null && _lobbyConnection)
                _lobbyConnection.LeftLobby(_lobby);

            if (manager && manager.transport)
            {
                if (manager.serverState != ConnectionState.Disconnected &&
                    manager.serverState != ConnectionState.Disconnecting)
                    manager.StopServer();
            }
        }

        private NetworkManager ResolveNetworkManager()
        {
            if (!_networkManager && _lobbyConnection)
            {
                _networkManager = _lobbyConnection.GetComponent<NetworkManager>();
                if (!_networkManager)
                    _networkManager = _lobbyConnection.GetComponentInParent<NetworkManager>();
            }
            return _networkManager;
        }

        private void OnMetadata(string key, string value)
        {
            if (_lobby == null || _closingLobby)
                return;

            if (key == LOBBY_PUBLIC)
            {
                _isPublic = value == "1";
                RefreshVisibilityButton();
                return;
            }

            if (_lobby.isOwner)
                return;

            switch (key)
            {
                case LOBBY_STATUS_STRING:
                {
                    _lobbyStatus.text = value;
                    break;
                }
                case LOBBY_STATUS_DETAILS_STRING:
                {
                    _lobbyStatusDetails.text = value;
                    break;
                }
                case LOBBY_CONN_INFO:
                {
                    JoinGame(value);
                    break;
                }
            }
        }

        public void StartGame()
        {
            if (!CanStartGame())
                return;

            string input = _seedField.text.Trim();
            int seed;
            if (input.Length == 0)
                seed = BitConverter.ToInt32(Guid.NewGuid().ToByteArray(), 0);
            else if (!int.TryParse(input, NumberStyles.Integer, CultureInfo.InvariantCulture, out seed))
            {
                Toaster.PushError("Invalid world seed", "Enter a whole number from -2147483648 to 2147483647.");
                return;
            }

            _gameStarted = true;
            RefreshOwnerControls();
            SetLoadingStatus();
            var startingLobby = _lobby;
            LaunchGame(async screen =>
            {
                if (!HasValidPlayerCount(startingLobby.players.Count))
                    throw new InvalidOperationException(
                        $"The journey needs {_minPlayerCount} to {JourneyTeams.PlayerCount} players.");

                var orchestrator = _orchestrator;
                var joinInfo = await orchestrator.gameAllocator.AllocateGame(startingLobby);
                if (!this || _closingLobby || !ReferenceEquals(_lobby, startingLobby))
                    return;

                if (!joinInfo.success)
                    throw new Exception(joinInfo.error);

                joinInfo.connection.worldSeed = seed.ToString(CultureInfo.InvariantCulture);
                GameStartKeys.PublishConnectionInfo(startingLobby, joinInfo.connection);

                screen.SetStatus("Loading the world...");
                _loadingGame = true;
                DisconnectFromLobby();
                await orchestrator.gameAllocator.LoadGame(startingLobby);
                if (ReferenceEquals(orchestrator.activeLobby, startingLobby))
                {
                    screen.SetStatus("Connecting to the game...");
                    BuildJourney(seed);
                    orchestrator.gameAllocator.Connect(joinInfo.connection, true);
                }
            }).Forget("[LobbyView] StartGame failed");
        }

        private void JoinGame(string rawConnectionInfo)
        {
            if (_gameStarted || _closingLobby || _lobby == null || string.IsNullOrEmpty(rawConnectionInfo) ||
                string.Equals(rawConnectionInfo, _previousGameConnection, StringComparison.Ordinal))
                return;

            _gameStarted = true;
            var joiningLobby = _lobby;
            LaunchGame(async screen =>
            {
                if (!GameStartKeys.TryReadConnectionInfo(rawConnectionInfo, out var info) ||
                    !int.TryParse(info.worldSeed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int seed))
                    throw new Exception("Received malformed connection info from the lobby.");

                screen.SetStatus("Loading the world...");
                var orchestrator = _orchestrator;
                _loadingGame = true;
                DisconnectFromLobby();
                await orchestrator.gameAllocator.LoadGame(joiningLobby);
                if (ReferenceEquals(orchestrator.activeLobby, joiningLobby))
                {
                    screen.SetStatus("Connecting to the game...");
                    BuildJourney(seed);
                    orchestrator.gameAllocator.Connect(info, false);
                }
            }).Forget("[LobbyView] JoinGame failed");
        }

        private static void BuildJourney(int seed)
        {
            var world = FindAnyObjectByType<ProceduralJourney>();
            if (!world)
                throw new InvalidOperationException("The procedural journey scene is missing its world generator.");
            world.Generate(seed);
        }

        private async Task LaunchGame(Func<GameLoadingScreen, Task> flow)
        {
            var screen = GameLoadingScreen.Show(_lobbyManager.Theme, "Preparing the game...");
            try
            {
                await screen.WaitUntilCoveredAsync();
                if (this && !_closingLobby)
                    await flow(screen);
            }
            catch (Exception e)
            {
                Toaster.PushError("Failed to start game", e);
                Debug.LogException(e, _orchestrator.gameAllocator);
                if (this && !_closingLobby)
                    ResetStartState();
                GameSceneFlow.HandleLaunchFailure(screen);
            }
            finally
            {
                if (this && screen)
                    screen.Dismiss();
            }
        }

        private void ResetStartState()
        {
            _gameStarted = false;
            ResetStatusLabels();
            _loadingGame = false;
            if (_lobby?.isOwner == true)
            {
                _lobby.lobbyData.RemoveData(LOBBY_CONN_INFO);
                _lobby.lobbyData.SetData(LOBBY_STATUS_DETAILS_STRING, _lobbyStatusDetails.text);
            }
            ConnectToLobby(_lobby);
            OnOwnerChanged(_lobby?.owner);
            // _lobby?.localPlayer?.SetReady(false);
        }

        private void OnLobbyDestroyed()
        {
            CloseLobbyView();
        }

        private void CloseLobbyView()
        {
            if (_closingLobby)
                return;

            _closingLobby = true;
            UnsubscribeLobbyEvents();
            ClearActiveLobby();
            DisconnectFromLobby();
            _lobby = null;
            _localPlayerId = null;
            _isPublic = false;
            RefreshLobbyCode();
            RefreshOwnerControls();
            ClearPlayerEntries();
            if (_lobbyManager)
            {
                _lobbyManager.showMainMenu();
                _lobbyManager.GoToMainMenu();
            }
        }

        private void ClearActiveLobby()
        {
            if (_orchestrator != null && _orchestrator.activeLobby == _lobby)
                _orchestrator.activeLobby = null;
        }

        private void OnPlayerJoined(IPlayer player)
        {
            if (_closingLobby || _lobby == null)
                return;
            var localPlayer = _lobby?.localPlayer;
            if (localPlayer != null)
                _localPlayerId = localPlayer.id;

            ConnectToLobby(_lobby);

            if (_lobbyConnected)
                _lobbyConnection.OnPlayerRegistered(player);

            PublishLocalCustomisation();
            RenderPlayerList(_lobby);
        }

        private void OnPlayerLeft(IPlayer player)
        {
            if (_closingLobby || _lobby == null)
                return;
            if (player != null && !string.IsNullOrEmpty(_localPlayerId) && player.id == _localPlayerId)
            {
                CloseLobbyView();
                return;
            }

            if (_uiPlayerEntry.Remove(player, out var entry) && entry)
            {
                entry.SetActive(false);
                UnityProxy.DestroyDirectly(entry);
            }

            RenderPlayerList(_lobby);

            if (_lobbyConnected)
                _lobbyConnection.OnPlayerUnregistered(player);
        }

        private void ConnectToLobby(ILobby lobby)
        {
            if (!_closingLobby && !_loadingGame && _connectToPurrnetInLobby && lobby?.localPlayer != null &&
                !_lobbyConnected && _lobbyConnection)
            {
                // Mark connected first because provider setup can synchronously replay
                // a terminal event and ask this view to disconnect again.
                _lobbyConnected = true;
                try
                {
                    _lobbyConnection.JoinedLobby(lobby);
                    // Membership can become available after the owner event was
                    // replayed. Bootstrap explicitly once both are known.
                    OnOwnerChanged(lobby.owner);
                }
                catch
                {
                    _lobbyConnected = false;
                    throw;
                }
            }
        }

        private void OnPlayerUpdated(IPlayer player)
        {
            if (_closingLobby || _lobby == null)
                return;

            if (_uiPlayerEntry.TryGetValue(player, out var entry) && entry)
            {
                var pseudoText = entry.GetComponentInChildren<TMP_Text>(true);
                if (pseudoText != null)
                    pseudoText.text = player.displayName;
            }

            RefreshPlayerCustomisation(player);
            UpdateLocalPlayerData(_lobby);
        }

        private void UpdateLocalPlayerData(ILobby lobby)
        {
            bool localPlayerReady = lobby.localPlayer?.isReady == true;
            string localName = lobby.localPlayer?.displayName;
            if (!string.IsNullOrWhiteSpace(localName))
                DwarfSimulator.Player.Player.LocalDisplayName = localName;

            if (!_readyStateInitialized || _wasReady != localPlayerReady)
            {
                // TODO : 
                // _readyButtonText.text = localPlayerReady ? "Unready" : "Ready";
                // var color = localPlayerReady ? _readyColor : _unreadyColor;
                // ThemeColors.Set(_readyButton, color,
                //     localPlayerReady ? _readyHover : _unreadyHover,
                //     localPlayerReady ? _readyColorTone : _unreadyColorTone,
                //     localPlayerReady ? _readyHoverTone : _unreadyHoverTone);
                // ThemeColors.Set(_readyButtonText, localPlayerReady ? _readyTextColor : _unreadyTextColor);
                _wasReady = localPlayerReady;
                _readyStateInitialized = true;
            }
        }

        private void OnOwnerChanged(IPlayer host)
        {
            RefreshOwnerControls();
            if (_closingLobby || _loadingGame || host == null || !_lobbyConnected || !_lobbyConnection ||
                _connectedHostId == host.id)
                return;

            _connectedHostId = host.id;
            var manager = ResolveNetworkManager();
            if (manager && manager.transport)
                manager.StopClient();

            // The provider stops the server next. Do not replay this for the same
            // owner: doing so tears down a host which has just started listening.
            _lobbyConnection.OnHostChanged(_lobby, host, host.id == _lobby.localPlayer?.id);
        }

        private void ResetStatusLabels()
        {
            _lobbyStatus.SetText("WAITING FOR PLAYERS");
            RefreshPlayerCount();
        }

        private void RenderPlayerList(ILobby lobby)
        {
            int i = 0;
            foreach (var player in lobby.players)
            {
                if (i >= _rocks.Count)
                    break;
                if (!_uiPlayerEntry.TryGetValue(player, out var entry) || !entry)
                    CreatePlayerEntry(player, i);
                else
                    entry.transform.SetParent(_rocks[i].transform, false);
                i++;
            }

            RefreshPlayerCount();
            UpdateLocalPlayerData(lobby);
            RefreshStartButton();
        }

        private void RefreshPlayerCount()
        {
            if (_lobby != null && !_gameStarted)
                _lobbyStatusDetails.SetText($"{_lobby.players.Count}/{JourneyTeams.PlayerCount} players (min {_minPlayerCount}) · teams of {JourneyTeams.PlayersPerTeam}");
        }

        private void CreatePlayerEntry(IPlayer player, int index)
        {
            // These are local roster decorations. Normal Instantiate is rewritten
            // by PurrNet and can spawn/reject/despawn this registered player prefab.
            var entry = UnityProxy.InstantiateDirectly(_prefabPerso, _rocks[index].transform);
            foreach (var identity in entry.GetComponentsInChildren<NetworkIdentity>(true))
            {
                identity.skipSceneAutoSpawning = true;
                identity.enabled = false;
            }
            foreach (var voiceSettings in entry.GetComponentsInChildren<PlayerVoiceSettings>(true))
                voiceSettings.enabled = false;
            if (!entry.TryGetComponent<VoiceMouth>(out _))
                entry.AddComponent<VoiceMouth>();
            entry.transform.localPosition = Vector3.zero + _persoOffset;
            entry.transform.localScale = _persoScale;

            TMP_Text pseudoText = entry.GetComponentInChildren<TMP_Text>(true);

            if (pseudoText != null)
            {
                pseudoText.text = player.displayName;
            }
            
            _uiPlayerEntry[player] = entry;

            var loader = entry.GetComponent<PlayerCustomisationLoader>();

            if (loader == null)
            {
                Debug.LogError("[CUSTOM] Loader introuvable !");
                return;
            }

            if (player.id == _lobby.localPlayer.id)
            {
                loader.ApplyCustomisation(
                    PlayerCustomisationLoader.LoadLocal()
                );
            }
            else
            {
                // Autres personnages : données réseau
                RefreshPlayerCustomisation(player);
            }
        }
        
        private void ClearPlayerEntries()
        {
            foreach (var entry in _uiPlayerEntry.Values)
            {
                if (entry)
                {
                    entry.SetActive(false);
                    UnityProxy.DestroyDirectly(entry);
                }
            }
            _uiPlayerEntry.Clear();
        }
        
        #region Player Customisation

        private void PublishLocalCustomisation()
        {
            if (_lobby?.localPlayer == null)
                return;

            PlayerCustomisation data =
                PlayerCustomisationLoader.LoadLocal();

            string json = JsonUtility.ToJson(data);

            _lobby.localPlayer.userData.SetData(
                CUSTOM_KEY,
                json
            );
        }

        private void RefreshPlayerCustomisation(IPlayer player)
        {
            if (player == null || _lobby == null)
                return;

            if (!_uiPlayerEntry.TryGetValue(player, out var entry) || !entry)
                return;

            if (!player.userData.TryGetData(CUSTOM_KEY, out string json) || string.IsNullOrEmpty(json))
                return;

            PlayerCustomisation data =
                JsonUtility.FromJson<PlayerCustomisation>(json);

            var loader = entry.GetComponent<PlayerCustomisationLoader>();

            if (loader == null)
            {
                Debug.LogError("[CUSTOM] PlayerCustomisationLoader introuvable !");
                return;
            }

            loader.ApplyCustomisation(data);
        }

        #endregion
    }
}
