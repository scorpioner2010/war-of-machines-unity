using FishNet.Managing;
using FishNet.Transporting;
using RAV.Scripts.API;
using RAV.Scripts.API.Endpoints;
using RAV.Scripts.Core.Services;
using RAV.Scripts.Diagnostics;
using RAV.Scripts.Networking.Lobby;
using RAV.Scripts.Player.Data;
using RAV.Scripts.Server;
using RAV.Scripts.Testing;
using RAV.Scripts.UI.Loading;
using RAV.Scripts.UI.Localization;
using System.Collections;
using RAV.Scripts.Networking;
using RAV.Scripts.Networking.Authentication;
using RAV.Scripts.MenuController;
using System.Net;
using System.Net.Sockets;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace RAV.Scripts.UI.Helpers
{
    public enum NetworkAutoStartMode
    {
        None,
        Client,
        Server,
    }

    public class StartServerButtons : MonoBehaviour
    {
        private const string UnityServerRegisterEndpoint = "/unity-server/register";
        private const string UnityServerHeartbeatEndpoint = "/unity-server/{0}/heartbeat";
        private const string UnityServerUnregisterEndpoint = "/unity-server/{0}/unregister";
        private const string ServerAddressArgument = "-serverAddress";
        private const string AdvertiseAddressArgument = "-advertiseAddress";
        private const string ServerPortArgument = "-serverPort";
        private const string GamePortArgument = "-gamePort";
        private const string PortArgument = "-port";

        public static string LastServerStatus { get; private set; } = "Server start not requested.";

        [SerializeField] private NetworkManager networkManager;
        [SerializeField] private Button connect;
        [SerializeField] private Button server;
        [SerializeField] private GameObject panel;
        [SerializeField] private NetworkAutoStartMode autoStartMode = NetworkAutoStartMode.None;
        [SerializeField] private bool hideControlsWhenAutoStarting = true;
        [SerializeField] private float autoStartDelaySeconds = 0.25f;
        [SerializeField] private float clientRetryDelaySeconds = 1f;
        [SerializeField] private int clientMaxStartAttempts = 30;
        [SerializeField] private float serverHeartbeatIntervalSeconds = 2f;
        [SerializeField] private bool requestClientServerAddressFromApi = true;
        [SerializeField] private int serverLookupTimeoutSeconds = 5;
        [SerializeField] private string advertisedServerAddress;
        [SerializeField] private bool applyRuntimeServerConfig = true;
        [SerializeField] private ClientMenuTestMode menuTestMode;

        [SerializeField] private BattleServerBrowser serverBrowser;
        private ServerLatencyProbe _latencyProbe;
        private bool _selectionUnavailable;
        private bool _joining;

        private LocalConnectionState _clientState = LocalConnectionState.Stopped;
        private LocalConnectionState _serverState = LocalConnectionState.Stopped;
        private bool _clientInfoRegistered;
        private bool _clientStartRequested;
        private bool _isStoppingConnections;
        private Coroutine _clientConnectCoroutine;
        private Coroutine _serverHeartbeatCoroutine;
        private bool _serverRegistered;

        private void Awake()
        {
            if (IsOfflineMenuTestEnabled() || IsEditorVehicleTestModeEnabled())
            {
                LastServerStatus = IsOfflineMenuTestEnabled()
                    ? "Offline menu test mode is active. Networking was not started."
                    : "Client vehicle test mode is active. Normal networking startup was skipped.";
                return;
            }

            ApplyRuntimeServerOverrides();
            if (autoStartMode == NetworkAutoStartMode.Client && requestClientServerAddressFromApi && serverBrowser != null)
            {
                serverBrowser.Initialize(serverLookupTimeoutSeconds);
            }

            if (connect != null && connect.transform.parent != null)
            {
                connect.transform.parent.gameObject.SetActive(true);
            }

            if (networkManager != null)
            {
                networkManager.ClientManager.OnClientConnectionState += OnClientConnectionState;
                networkManager.ServerManager.OnServerConnectionState += OnServerConnectionState;
            }

            if (connect != null)
            {
                connect.onClick.AddListener(OnConnectClicked);
            }

            if (server != null)
            {
                server.onClick.AddListener(OnServerClicked);
            }

            RefreshControls();

            if (autoStartMode != NetworkAutoStartMode.None)
            {
                StartCoroutine(AutoStart());
            }
        }

        private void OnDestroy()
        {
            if (IsOfflineMenuTestEnabled() || IsEditorVehicleTestModeEnabled())
            {
                return;
            }

            StopServerHeartbeat();
            _latencyProbe?.Dispose();
            StopNetworkConnections("destroy");

            if (connect != null)
            {
                connect.onClick.RemoveListener(OnConnectClicked);
            }

            if (server != null)
            {
                server.onClick.RemoveListener(OnServerClicked);
            }

            if (networkManager != null)
            {
                networkManager.ClientManager.OnClientConnectionState -= OnClientConnectionState;
                networkManager.ServerManager.OnServerConnectionState -= OnServerConnectionState;
            }
        }

        private void OnApplicationQuit()
        {
            if (IsOfflineMenuTestEnabled() || IsEditorVehicleTestModeEnabled())
            {
                return;
            }

            StopServerHeartbeat();
            _latencyProbe?.Dispose();
            StopNetworkConnections("application quit");
        }

        private IEnumerator AutoStart()
        {
            yield return null;

            if (IsEditorVehicleTestModeEnabled())
            {
                yield break;
            }

            if (autoStartDelaySeconds > 0f)
            {
                yield return new WaitForSeconds(autoStartDelaySeconds);
            }

            if (networkManager == null)
            {
                Debug.LogWarning("Cannot auto-start networking because NetworkManager is not assigned.");
                yield break;
            }

            if (autoStartMode == NetworkAutoStartMode.Client)
            {
                yield return AutoStartClient();
            }
            else if (autoStartMode == NetworkAutoStartMode.Server)
            {
                OnServerClicked();
            }
        }

        private IEnumerator AutoStartClient()
        {
            var delay = new WaitForSecondsRealtime(Mathf.Max(0.1f, clientRetryDelaySeconds));
            while (!_isStoppingConnections)
            {
                MenuLoadingScreenManager.SetConnectionStatus(ClientLocalizationRuntime.Translate("Login required before multiplayer connection"));
                while (!ClientAuthenticationState.HasAuthenticationSession)
                {
                    yield return delay;
                }

                _joining = true;
                _selectionUnavailable = false;
                int attempts = 0;
                bool interactive = serverBrowser != null && requestClientServerAddressFromApi;
                int maxAttempts = Mathf.Clamp(clientMaxStartAttempts, 1, interactive ? 3 : int.MaxValue);
                RegisterClientInfo();

                // Transport Started precedes the server's ticket validation.
                while (!networkManager.IsClientStarted && !_selectionUnavailable && !_isStoppingConnections)
                {
                    if (_clientState == LocalConnectionState.Stopped && _clientConnectCoroutine == null && !_clientStartRequested)
                    {
                        if (attempts >= maxAttempts || !ClientAuthenticationState.HasAuthenticationSession)
                        {
                            break;
                        }

                        attempts++;
                        MenuLoadingScreenManager.SetConnectionStatus(ClientLocalizationRuntime.Translate(
                            "Connection attempt " + attempts + " / " + maxAttempts));
                        OnConnectClicked();
                    }

                    yield return delay;
                }

                _joining = false;
                if (_isStoppingConnections || networkManager.IsClientStarted)
                {
                    yield break;
                }

                MenuLoadingScreenManager.HideConnectionLoading();
                string reason = ClientLocalizationRuntime.Translate(_selectionUnavailable
                    ? "Choose another server" : "Connection failed. Battle server is not responding");
                MenuLoadingScreenManager.SetConnectionStatus(reason);
                if (!interactive)
                {
                    yield break;
                }

                ClientAuthenticationState.Clear();
                MenuManager.CloseMenu(MenuType.MainMenu);
                MenuManager.OpenMenu(MenuType.Auth);
                Popup.ShowText(reason, Color.red);
            }
        }

        private void OnConnectClicked()
        {
            if (IsOfflineMenuTestEnabled() || IsEditorVehicleTestModeEnabled())
            {
                return;
            }

            if (networkManager == null)
            {
                return;
            }

            if (_clientState != LocalConnectionState.Stopped)
            {
                return;
            }

            if (_clientConnectCoroutine != null)
            {
                return;
            }

            if (_clientStartRequested)
            {
                return;
            }

            if (ClientAuthenticationState.HasAuthenticationSession == false)
            {
                LastServerStatus = "Client connection requires an authenticated HTTPS session.";
                Popup.ShowText(ClientLocalizationRuntime.Translate("Log in before connecting to the battle server."), Color.red);
                return;
            }

            _clientConnectCoroutine = StartCoroutine(StartClientConnection());
        }

        private IEnumerator StartClientConnection()
        {
            GameplayRuntimeDiagnostics.Record(
                "client_connection_start_requested",
                "api_discovery", requestClientServerAddressFromApi,
                "auto_start_mode", autoStartMode);
            if (connect != null)
            {
                connect.interactable = false;
            }

            _clientStartRequested = true;
            ClientAuthenticationState.ClearConnectionTicket();
            MenuLoadingScreenManager.ShowConnectionLoading(ClientLocalizationRuntime.Translate("Preparing multiplayer connection"));

            bool started;
            if (requestClientServerAddressFromApi)
            {
                BattleServerDirectory.Entry connectionInfo = null;
                string selectedId = serverBrowser != null ? serverBrowser.SelectedId : null;
                string selectedApi = serverBrowser != null ? serverBrowser.SelectedApi : null;
                MenuLoadingScreenManager.SetConnectionStatus(
                    ClientLocalizationRuntime.Translate("API: requesting multiplayer server address"));
                yield return BattleServerDirectory.Request(serverLookupTimeoutSeconds, (entries, api) =>
                {
                    if (entries == null)
                    {
                        return;
                    }

                    selectedApi = api;
                    connectionInfo = entries.Find(entry => selectedId == null || entry.serverId == selectedId);
                    _selectionUnavailable = selectedId != null && connectionInfo == null;
                }, selectedApi);

                if (connectionInfo == null)
                {
                    string reason = _selectionUnavailable ? "Choose another server" : "Server list unavailable";
                    GameplayRuntimeDiagnostics.Record("client_connection_failed", "reason", reason);
                    FailClientStart(ClientLocalizationRuntime.Translate(reason));
                    _clientConnectCoroutine = null;
                    yield break;
                }

                MenuLoadingScreenManager.SetConnectionStatus(ClientLocalizationRuntime.Translate(
                    "API: server address received " + connectionInfo.address + ":" + connectionInfo.port));
                bool ticketIssued = false;
                string ticketError = string.Empty;
                yield return RequestConnectionTicket(connectionInfo.serverId, selectedApi, (success, message) =>
                {
                    ticketIssued = success;
                    ticketError = message;
                });

                if (ticketIssued == false)
                {
                    GameplayRuntimeDiagnostics.Record("client_connection_failed", "reason", "ticket_request", "message", ticketError);
                    FailClientStart("Connection ticket request failed. " + ticketError);
                    _clientConnectCoroutine = null;
                    yield break;
                }

                MenuLoadingScreenManager.SetConnectionStatus(ClientLocalizationRuntime.Translate(
                    "Dedicated server: connecting to " + connectionInfo.address + ":" + connectionInfo.port));
                started = networkManager.ClientManager.StartConnection(connectionInfo.address, (ushort)connectionInfo.port);
            }
            else
            {
                MenuLoadingScreenManager.SetConnectionStatus(ClientLocalizationRuntime.Translate("Dedicated server: connecting"));
                started = networkManager.ClientManager.StartConnection();
            }

            if (started == false)
            {
                GameplayRuntimeDiagnostics.Record("client_connection_failed", "reason", "fishnet_start_returned_false");
                FailClientStart("Connection failed. Client could not start");
            }
            else
            {
                GameplayRuntimeDiagnostics.Record("client_connection_start_called", "started", true);
            }

            _clientConnectCoroutine = null;
        }

        private IEnumerator RequestConnectionTicket(string serverId, string api, System.Action<bool, string> onComplete)
        {
            if (string.IsNullOrWhiteSpace(serverId) || ClientAuthenticationState.HasAuthenticationSession == false)
            {
                onComplete(false, "Authenticated session or server ID is missing.");
                yield break;
            }

            bool accessTokenReady = false;
            string accessTokenError = string.Empty;
            yield return ClientAuthenticationState.EnsureValidAccessToken((success, message) =>
            {
                accessTokenReady = success;
                accessTokenError = message;
            });
            if (!accessTokenReady)
            {
                onComplete(false, accessTokenError);
                yield break;
            }

            var payload = new ConnectionTicketRequest { serverId = serverId };
            byte[] body = Encoding.UTF8.GetBytes(JsonUtility.ToJson(payload));
            string lastError = string.Empty;
            // A refreshed token can be retried once, only with the registry that supplied this endpoint.
            for (int attempt = 0; attempt < 2; attempt++)
            {
                using (UnityWebRequest request = new UnityWebRequest(api + "/connection-tickets", UnityWebRequest.kHttpVerbPOST))
                {
                    request.uploadHandler = new UploadHandlerRaw(body);
                    request.downloadHandler = new DownloadHandlerBuffer();
                    request.timeout = GetApiRequestTimeoutSeconds(api);
                    request.SetRequestHeader("Content-Type", "application/json");
                    request.SetRequestHeader("Authorization", "Bearer " + ClientAuthenticationState.AccessToken);

                    yield return request.SendWebRequest();
                    if (request.result == UnityWebRequest.Result.Success)
                    {
                        ConnectionTicketResponse response;
                        try
                        {
                            response = JsonUtility.FromJson<ConnectionTicketResponse>(request.downloadHandler.text);
                        }
                        catch (System.ArgumentException)
                        {
                            response = null;
                        }

                        if (response == null || response.serverId != serverId || string.IsNullOrWhiteSpace(response.ticket))
                        {
                            lastError = "Backend returned an invalid connection ticket.";
                            break;
                        }

                        ClientAuthenticationState.SetConnectionTicket(response.serverId, response.ticket);
                        onComplete(true, string.Empty);
                        yield break;
                    }

                    lastError = FormatApiRequestError(api, request);
                    if (request.responseCode == 404)
                    {
                        _selectionUnavailable = true;
                    }
                    if (request.responseCode != 401 || attempt != 0)
                    {
                        break;
                    }
                }

                yield return ClientAuthenticationState.EnsureValidAccessToken((success, message) =>
                {
                    accessTokenReady = success;
                    accessTokenError = message;
                }, forceRefresh: true);

                if (!accessTokenReady)
                {
                    lastError = accessTokenError;
                    break;
                }
            }

            onComplete(false, lastError);
        }

        private int GetApiRequestTimeoutSeconds(string apiBase)
        {
            int timeoutSeconds = Mathf.Max(1, serverLookupTimeoutSeconds);
            if (HttpLink.IsLocalBase(apiBase))
            {
                return Mathf.Min(timeoutSeconds, 2);
            }

            return timeoutSeconds;
        }

        private static string FormatApiRequestError(string apiBase, UnityWebRequest request)
        {
            return HttpLink.FormatApiFailure(request);
        }

        private static string NormalizeConnectionAddress(string address)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                return string.Empty;
            }

            string value = address.Trim();
            if (HttpLink.IsLocal)
            {
                if (string.Equals(value, "localhost", System.StringComparison.OrdinalIgnoreCase)
                    || string.Equals(value, "::1", System.StringComparison.OrdinalIgnoreCase)
                    || string.Equals(value, "0:0:0:0:0:0:0:1", System.StringComparison.OrdinalIgnoreCase))
                {
                    return "127.0.0.1";
                }

                if (IPAddress.TryParse(value, out IPAddress ipAddress))
                {
                    if (IPAddress.IsLoopback(ipAddress))
                    {
                        return "127.0.0.1";
                    }
                }
            }

            return value;
        }

        private void FailClientStart(string statusText)
        {
            _clientStartRequested = false;
            MenuLoadingScreenManager.SetConnectionStatus(statusText);
            MenuLoadingScreenManager.HideConnectionLoading();

            if (connect != null)
            {
                connect.interactable = true;
            }

            RefreshControls();
        }

        private void OnServerClicked()
        {
            if (IsOfflineMenuTestEnabled() || IsEditorVehicleTestModeEnabled())
            {
                LastServerStatus = IsOfflineMenuTestEnabled()
                    ? "Offline menu test mode is active. Networking was not started."
                    : "Client vehicle test mode is active. Normal networking startup was skipped.";
                return;
            }

            if (networkManager == null)
            {
                LastServerStatus = "Cannot start server: NetworkManager is not assigned.";
                return;
            }

            ApplyRuntimeServerOverrides();

            if (_serverState != LocalConnectionState.Stopped)
            {
                LastServerStatus = "Server start skipped: current state is " + _serverState + ".";
                return;
            }

            if (server != null)
            {
                server.interactable = false;
            }

            if (IsServerPortAvailable() == false)
            {
                LastServerStatus = "Cannot start server: UDP port " + GetServerPort() + " is already in use.";
                Debug.LogWarning(LastServerStatus + " Use Connect in this window, or stop the other server first.");
                if (server != null)
                {
                    server.interactable = true;
                }
                return;
            }

            if (networkManager.ServerManager.StartConnection() == false)
            {
                LastServerStatus = "ServerManager.StartConnection returned false.";
                if (server != null)
                {
                    server.interactable = true;
                }

                return;
            }

            LastServerStatus = "Server start requested.";
        }

        private void OnClientConnectionState(ClientConnectionStateArgs args)
        {
            _clientState = args.ConnectionState;
            GameplayRuntimeDiagnostics.Record(
                "client_connection_state",
                "state", args.ConnectionState,
                "authenticated", ClientAuthenticationState.IsAuthenticated,
                "fishnet_client_started", networkManager != null && networkManager.IsClientStarted);

            if (_clientState == LocalConnectionState.Started)
            {
                _clientStartRequested = false;
                RegisterClientInfo();
                MenuLoadingScreenManager.SetConnectionStatus(ClientLocalizationRuntime.Translate("Dedicated server: connected"));
                MenuLoadingScreenManager.HideConnectionLoading();
            }
            else if (_clientState == LocalConnectionState.Stopped)
            {
                if (connect != null)
                {
                    connect.interactable = true;
                }

                if (_joining && !_isStoppingConnections)
                {
                    _clientStartRequested = false;
                    MenuLoadingScreenManager.ShowConnectionLoading(ClientLocalizationRuntime.Translate("Connection failed. Retrying"));
                }
                else
                {
                    bool failedConnect = _clientStartRequested && !_isStoppingConnections;
                    _clientStartRequested = false;
                    MenuLoadingScreenManager.SetConnectionStatus(ClientLocalizationRuntime.Translate(
                        failedConnect
                            ? "Connection failed. Battle server is not responding"
                            : "Connection stopped"));
                    MenuLoadingScreenManager.HideConnectionLoading();
                }
            }

            RefreshControls();
        }

        private void OnServerConnectionState(ServerConnectionStateArgs args)
        {
            _serverState = args.ConnectionState;
            LastServerStatus = "Server state: " + _serverState + ".";

            if (_serverState == LocalConnectionState.Started)
            {
                LastServerStatus = "Server started.";
                StartServerHeartbeat();
                try
                {
                    _latencyProbe?.Dispose();
                    _latencyProbe = new ServerLatencyProbe(GetServerPort());
                }
                catch (SocketException error)
                {
                    Debug.LogWarning($"Server ping unavailable on UDP {ServerLatencyProbe.QueryPort(GetServerPort())}: {error.SocketErrorCode}");
                }
                if (server != null)
                {
                    server.interactable = false;
                }
            }
            else if (_serverState == LocalConnectionState.Stopped)
            {
                LastServerStatus = "Server stopped.";
                _latencyProbe?.Dispose();
                _latencyProbe = null;
                StopServerHeartbeat();
                if (_serverRegistered)
                {
                    StartCoroutine(UnregisterDedicatedServer());
                }
                if (server != null)
                {
                    server.interactable = true;
                }
            }

            RefreshControls();
        }

        private void StartServerHeartbeat()
        {
            if (_serverHeartbeatCoroutine != null)
            {
                return;
            }

            _serverHeartbeatCoroutine = StartCoroutine(ServerHeartbeatLoop());
        }

        private void StopServerHeartbeat()
        {
            if (_serverHeartbeatCoroutine == null)
            {
                return;
            }

            StopCoroutine(_serverHeartbeatCoroutine);
            _serverHeartbeatCoroutine = null;
        }

        private IEnumerator ServerHeartbeatLoop()
        {
            float interval = Mathf.Max(0.1f, serverHeartbeatIntervalSeconds);
            WaitForSeconds wait = new WaitForSeconds(interval);

            while (networkManager != null && networkManager.IsServerStarted)
            {
                if (_serverRegistered == false)
                {
                    yield return RegisterDedicatedServer();
                }

                if (_serverRegistered)
                {
                    yield return SendServerHeartbeat();
                }

                yield return wait;
            }

            _serverHeartbeatCoroutine = null;
        }

        private IEnumerator SendServerHeartbeat()
        {
            if (DedicatedServerIdentity.TryGetServerCredentials(out string serverId, out string credential) == false)
            {
                yield break;
            }

            string address = GetAdvertisedServerAddress();
            ushort port = GetServerPort();
            UnityServerStatusPayload payload = new UnityServerStatusPayload
            {
                status = "ready",
                playersOnline = GetPlayersOnline(),
                maxPlayers = GetMaxPlayers(),
                activeMatches = GetActiveMatches(),
                address = address,
                port = port,
                message = "Unity server running"
            };

            string json = JsonUtility.ToJson(payload);
            byte[] body = Encoding.UTF8.GetBytes(json);
            string[] apiBases = HttpLink.GetBaseCandidates();
            string lastError = string.Empty;

            for (int i = 0; i < apiBases.Length; i++)
            {
                string apiBase = apiBases[i];
                string url = apiBase + string.Format(UnityServerHeartbeatEndpoint, UnityWebRequest.EscapeURL(serverId));

                using (UnityWebRequest request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPUT))
                {
                    request.uploadHandler = new UploadHandlerRaw(body);
                    request.downloadHandler = new DownloadHandlerBuffer();
                    request.timeout = GetApiRequestTimeoutSeconds(apiBase);
                    request.SetRequestHeader("Content-Type", "application/json");
                    SetDedicatedServerHeaders(request, serverId, credential);

                    yield return request.SendWebRequest();

                    if (request.result == UnityWebRequest.Result.Success)
                    {
                        HttpLink.SetResolvedBase(apiBase);
                        yield break;
                    }

                    lastError = FormatApiRequestError(apiBase, request);
                }
            }

            Debug.LogWarning("Unity server heartbeat failed: " + lastError);
        }

        private IEnumerator UnregisterDedicatedServer()
        {
            if (DedicatedServerIdentity.TryGetServerCredentials(out string serverId, out string credential) == false)
            {
                _serverRegistered = false;
                yield break;
            }

            string[] apiBases = HttpLink.GetBaseCandidates();
            for (int i = 0; i < apiBases.Length; i++)
            {
                string apiBase = apiBases[i];
                string url = apiBase + string.Format(UnityServerUnregisterEndpoint, UnityWebRequest.EscapeURL(serverId));

                using (UnityWebRequest request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST))
                {
                    request.downloadHandler = new DownloadHandlerBuffer();
                    request.timeout = GetApiRequestTimeoutSeconds(apiBase);
                    SetDedicatedServerHeaders(request, serverId, credential);

                    yield return request.SendWebRequest();
                    if (request.result == UnityWebRequest.Result.Success || request.responseCode == 404)
                    {
                        HttpLink.SetResolvedBase(apiBase);
                        break;
                    }
                }
            }

            _serverRegistered = false;
        }

        private IEnumerator RegisterDedicatedServer()
        {
            if (DedicatedServerIdentity.TryGetServerCredentials(out string serverId, out string credential) == false)
            {
                LastServerStatus = "Dedicated server registration requires RAV_SERVER_ID and RAV_SERVER_CREDENTIAL.";
                yield break;
            }

            string address = GetAdvertisedServerAddress();
            ushort port = GetServerPort();
            if (string.IsNullOrWhiteSpace(address) || port == 0)
            {
                LastServerStatus = "Dedicated server registration requires a valid advertised address and port.";
                yield break;
            }

            var payload = new UnityServerRegistrationPayload
            {
                region = GetServerRegion(),
                address = address,
                port = port,
                maxPlayers = GetMaxPlayers()
            };

            byte[] body = Encoding.UTF8.GetBytes(JsonUtility.ToJson(payload));
            string[] apiBases = HttpLink.GetBaseCandidates();
            string lastError = string.Empty;

            for (int i = 0; i < apiBases.Length; i++)
            {
                string apiBase = apiBases[i];
                using (UnityWebRequest request = new UnityWebRequest(apiBase + UnityServerRegisterEndpoint, UnityWebRequest.kHttpVerbPOST))
                {
                    request.uploadHandler = new UploadHandlerRaw(body);
                    request.downloadHandler = new DownloadHandlerBuffer();
                    request.timeout = GetApiRequestTimeoutSeconds(apiBase);
                    request.SetRequestHeader("Content-Type", "application/json");
                    SetDedicatedServerHeaders(request, serverId, credential);

                    yield return request.SendWebRequest();

                    if (request.result == UnityWebRequest.Result.Success)
                    {
                        _serverRegistered = true;
                        LastServerStatus = "Dedicated server registered.";
                        HttpLink.SetResolvedBase(apiBase);
                        yield break;
                    }

                    lastError = FormatApiRequestError(apiBase, request);
                }
            }

            _serverRegistered = false;
            Debug.LogWarning("Dedicated server registration failed: " + lastError);
        }

        private static void SetDedicatedServerHeaders(UnityWebRequest request, string serverId, string credential)
        {
            request.SetRequestHeader("X-Server-Id", serverId);
            request.SetRequestHeader("X-Server-Credential", credential);
        }

        private static string GetServerRegion()
        {
            string region = GetEnvironmentValue("RAV_SERVER_REGION", "WOM_SERVER_REGION");
            return string.IsNullOrWhiteSpace(region) ? "default" : region.Trim();
        }

        private int GetPlayersOnline()
        {
            if (networkManager == null || networkManager.ServerManager == null)
            {
                return 0;
            }

            int count = 0;
            foreach (var connection in networkManager.ServerManager.Clients.Values)
            {
                if (connection != null && connection.IsAuthenticated)
                {
                    count++;
                }
            }
            return count;
        }

        private static int GetMaxPlayers()
        {
            int maxPlayers = 0;

            foreach (ServerRoom room in LobbyRooms.Rooms.Values)
            {
                if (room != null && room.maxPlayers > 0)
                {
                    maxPlayers += room.maxPlayers;
                }
            }

            if (maxPlayers > 0)
            {
                return maxPlayers;
            }

            return ServerSettings.GetMaxPlayersForFindRoom();
        }

        private static int GetActiveMatches()
        {
            int activeMatches = 0;

            foreach (ServerRoom room in LobbyRooms.Rooms.Values)
            {
                if (room != null && room.IsActiveMatch)
                {
                    activeMatches++;
                }
            }

            return activeMatches;
        }

        private void RegisterClientInfo()
        {
            if (_clientInfoRegistered)
            {
                return;
            }

            if (ServiceLocator.IsRegistered<IPlayerClientInfo>() == false)
            {
                ServiceLocator.TryRegister<IPlayerClientInfo>(new PlayerClientInfo());
            }

            _clientInfoRegistered = true;
        }

        private bool IsOfflineMenuTestEnabled()
        {
            return menuTestMode != null && menuTestMode.IsOfflineMenuTestEnabled;
        }

        private bool IsEditorVehicleTestModeEnabled()
        {
#if UNITY_EDITOR
            return ClientVehicleTestMode.IsEnabled;
#else
            return false;
#endif
        }

        private void RefreshControls()
        {
            if (autoStartMode != NetworkAutoStartMode.None && hideControlsWhenAutoStarting)
            {
                SetControlsActive(false, false, false);
                return;
            }

            bool roleSelected = _clientState == LocalConnectionState.Started || _serverState == LocalConnectionState.Started;
            bool showConnect = roleSelected == false;
            bool showServer = roleSelected == false;

            SetControlsActive(showConnect, showServer, showConnect || showServer);
        }

        private void SetControlsActive(bool showConnect, bool showServer, bool showPanel)
        {
            if (connect != null)
            {
                connect.gameObject.SetActive(showConnect);
            }

            if (server != null)
            {
                server.gameObject.SetActive(showServer);
            }

            if (panel != null)
            {
                panel.gameObject.SetActive(showPanel);
            }
        }

        private bool IsServerPortAvailable()
        {
            ushort port = GetServerPort();

            try
            {
                using (UdpClient udpClient = new UdpClient(AddressFamily.InterNetwork))
                {
                    udpClient.ExclusiveAddressUse = true;
                    udpClient.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, false);
                    udpClient.Client.Bind(new IPEndPoint(IPAddress.Any, port));
                }

                return true;
            }
            catch (SocketException)
            {
                return false;
            }
        }

        private ushort GetServerPort()
        {
            return networkManager.TransportManager.Transport.GetPort();
        }

        private string GetAdvertisedServerAddress()
        {
            string runtimeAddress = GetRuntimeServerAddress();
            if (string.IsNullOrWhiteSpace(runtimeAddress) == false)
            {
                return NormalizeConnectionAddress(runtimeAddress);
            }

            if (string.IsNullOrWhiteSpace(advertisedServerAddress) == false)
            {
                return NormalizeConnectionAddress(advertisedServerAddress);
            }

            if (HttpLink.IsLocal)
            {
                return "127.0.0.1";
            }

            return string.Empty;
        }

        private void ApplyRuntimeServerOverrides()
        {
            if (applyRuntimeServerConfig == false)
            {
                return;
            }

            if (autoStartMode != NetworkAutoStartMode.Server && server == null)
            {
                return;
            }

            if (networkManager == null || networkManager.TransportManager == null || networkManager.TransportManager.Transport == null)
            {
                return;
            }

            ushort port = GetRuntimeServerPort();
            if (port == 0)
            {
                return;
            }

            networkManager.TransportManager.Transport.SetPort(port);
        }

        private static string GetRuntimeServerAddress()
        {
            string value = DedicatedServerIdentity.GetCommandLineValue(ServerAddressArgument);
            if (string.IsNullOrWhiteSpace(value) == false)
            {
                return value;
            }

            value = DedicatedServerIdentity.GetCommandLineValue(AdvertiseAddressArgument);
            if (string.IsNullOrWhiteSpace(value) == false)
            {
                return value;
            }

            value = GetEnvironmentValue("RAV_SERVER_ADDRESS", "WOM_SERVER_ADDRESS");
            if (string.IsNullOrWhiteSpace(value) == false)
            {
                return value;
            }

            value = GetEnvironmentValue("SERVER_ADDRESS");
            if (string.IsNullOrWhiteSpace(value) == false)
            {
                return value;
            }

            value = GetEnvironmentValue("PUBLIC_IP");
            if (string.IsNullOrWhiteSpace(value) == false)
            {
                return value;
            }

            return GetEnvironmentValue("HOST_IP");
        }

        private static ushort GetRuntimeServerPort()
        {
            string value = DedicatedServerIdentity.GetCommandLineValue(ServerPortArgument);
            if (TryParsePort(value, out ushort port))
            {
                return port;
            }

            value = DedicatedServerIdentity.GetCommandLineValue(GamePortArgument);
            if (TryParsePort(value, out port))
            {
                return port;
            }

            value = DedicatedServerIdentity.GetCommandLineValue(PortArgument);
            if (TryParsePort(value, out port))
            {
                return port;
            }

            value = GetEnvironmentValue("RAV_SERVER_PORT", "WOM_SERVER_PORT");
            if (TryParsePort(value, out port))
            {
                return port;
            }

            value = GetEnvironmentValue("GAME_PORT");
            if (TryParsePort(value, out port))
            {
                return port;
            }

            value = GetEnvironmentValue("SERVER_PORT");
            if (TryParsePort(value, out port))
            {
                return port;
            }

#if !UNITY_EDITOR
            value = GetEnvironmentValue("PORT");
            if (TryParsePort(value, out port))
            {
                return port;
            }
#endif

            return 0;
        }

        private static string GetEnvironmentValue(string name, string legacyName)
        {
            string value = GetEnvironmentValue(name);
            if (!string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(legacyName))
            {
                return value;
            }

            return GetEnvironmentValue(legacyName);
        }

        private static string GetEnvironmentValue(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return string.Empty;
            }

            return System.Environment.GetEnvironmentVariable(name);
        }

        private static bool TryParsePort(string value, out ushort port)
        {
            port = 0;
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            if (ushort.TryParse(value.Trim(), out port) == false)
            {
                Debug.LogWarning("Ignored invalid server port value: " + value);
                port = 0;
                return false;
            }

            if (port == 0)
            {
                Debug.LogWarning("Ignored invalid server port value: " + value);
                return false;
            }

            return true;
        }

        private void StopNetworkConnections(string reason)
        {
            if (_isStoppingConnections || networkManager == null)
            {
                return;
            }

            _isStoppingConnections = true;

            if (networkManager.IsClientStarted)
            {
                networkManager.ClientManager.StopConnection();
            }

            if (networkManager.IsServerStarted)
            {
                networkManager.ServerManager.StopConnection(true);
            }

            LastServerStatus = "Network stopped on " + reason + ".";
        }

        [System.Serializable]
        private class UnityServerStatusPayload
        {
            public string status;
            public int playersOnline;
            public int maxPlayers;
            public int activeMatches;
            public string address;
            public int port;
            public string message;
        }

        [System.Serializable]
        private class UnityServerRegistrationPayload
        {
            public string region;
            public string address;
            public int port;
            public int maxPlayers;
        }

        [System.Serializable]
        private class ConnectionTicketRequest
        {
            public string serverId;
        }

        [System.Serializable]
        private class ConnectionTicketResponse
        {
            public string ticket;
            public string serverId;
            public string expiresAtUtc;
        }
    }
}
