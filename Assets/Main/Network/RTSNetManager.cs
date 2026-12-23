using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.SceneManagement;

public class RTSNetManager : MonoBehaviour
{
    public const int DiscoveryPort = 47777;
    public const int DefaultGamePort = 47778;
    private const string NickPrefKey = "RTS_PlayerNickname";
    private const string LastIpPrefKey = "RTS_LastConnectIp";

    public static RTSNetManager Instance { get; private set; }

    public enum NetRole
    {
        None,
        Host,
        Client,
    }

    [Serializable]
    public class DiscoveredRoom
    {
        public string roomId;
        public string gameName;
        public string hostName;
        public string mapName;
        public int tcpPort;
        public int currentPlayers;
        public int maxPlayers;
        public string hostIp;
        public float lastSeenTime;
    }

    [Serializable]
    public class LobbyStatePayload
    {
        public string gameName;
        public string mapName;
        public string mapScene;
        public string hostRawNick;
        public string clientRawNick;
        public string hostDisplayNick;
        public string clientDisplayNick;
        public int hostRaceIndex;
        public int clientRaceIndex;
        public bool clientConnected;
    }

    [Serializable]
    private class NetEnvelope
    {
        public string type;
        public string data;
    }

    [Serializable]
    private class HelloPayload
    {
        public string nickname;
        public int raceIndex;
    }

    [Serializable]
    private class RaceChangePayload
    {
        public int raceIndex;
    }

    [Serializable]
    private class ChatPayload
    {
        public string sender;
        public string text;
    }

    [Serializable]
    private class StartMatchPayload
    {
        public string mapScene;
        public string hostNick;
        public string clientNick;
        public int hostRaceIndex;
        public int clientRaceIndex;
    }

    [Serializable]
    private class PingPayload
    {
        public long ticks;
    }

    public NetRole Role { get; private set; } = NetRole.None;
    public bool IsMultiplayer => Role != NetRole.None;
    public bool IsHost => Role == NetRole.Host;
    public bool IsClient => Role == NetRole.Client;
    public bool IsInBattle { get; private set; }
    public bool IsRemoteConnected => peerClient != null && peerClient.Connected;
    public int LocalPlayerId => Role == NetRole.Client ? 1 : 0;
    public int ActiveTcpPort { get; private set; } = DefaultGamePort;
    public int CurrentPingMs { get; private set; }

    public LobbyStatePayload Lobby { get; private set; } = new LobbyStatePayload();
    public IReadOnlyList<DiscoveredRoom> DiscoveredRooms => discoveredRooms;

    public event Action RoomsUpdated;
    public event Action LobbyUpdated;
    public event Action<string, string> ChatReceived;
    public event Action<string> StatusNotice;
    public event Action<string> Disconnected;
    public event Action<string, string> BattlePacketReceived;

    private TcpListener tcpListener;
    private TcpClient peerClient;
    private NetworkStream peerStream;
    private readonly object sendLock = new();
    private Thread acceptThread;
    private Thread readThread;
    private volatile bool running;

    private UdpClient discoveryListener;
    private UdpClient discoveryBroadcaster;
    private Thread discoveryThread;
    private volatile bool discoveryRunning;
    private string currentRoomId = "";
    private float broadcastTimer;
    private float pingTimer;

    private readonly ConcurrentQueue<Action> mainThreadQueue = new();
    private readonly List<DiscoveredRoom> discoveredRooms = new();

    public static RTSNetManager EnsureInstance()
    {
        if (Instance != null) return Instance;
        GameObject go = new GameObject("RTSNetManager");
        return go.AddComponent<RTSNetManager>();
    }

    public static string SavedNickname
    {
        get => SanitizeNickname(PlayerPrefs.GetString(NickPrefKey, "Commander"));
        set => PlayerPrefs.SetString(NickPrefKey, SanitizeNickname(value));
    }

    public static string SavedLastIp
    {
        get => PlayerPrefs.GetString(LastIpPrefKey, "127.0.0.1");
        set => PlayerPrefs.SetString(LastIpPrefKey, string.IsNullOrWhiteSpace(value) ? "127.0.0.1" : value.Trim());
    }

    public static string SanitizeNickname(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "Player";
        string cleaned = raw.Trim().Replace("\r", "").Replace("\n", "");
        if (cleaned.Length > 18) cleaned = cleaned.Substring(0, 18).Trim();
        return string.IsNullOrEmpty(cleaned) ? "Player" : cleaned;
    }

    public static string[] ResolveUniqueNicknames(params string[] rawNames)
    {
        if (rawNames == null || rawNames.Length == 0) return Array.Empty<string>();

        string[] sanitized = new string[rawNames.Length];
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < rawNames.Length; i++)
        {
            sanitized[i] = SanitizeNickname(rawNames[i]);
            counts.TryGetValue(sanitized[i], out int c);
            counts[sanitized[i]] = c + 1;
        }

        string[] resolved = new string[rawNames.Length];
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < sanitized.Length; i++)
        {
            string baseName = sanitized[i];
            if (counts[baseName] > 1)
            {
                seen.TryGetValue(baseName, out int idx);
                idx++;
                seen[baseName] = idx;
                resolved[i] = $"{baseName} ({idx})";
            }
            else
            {
                resolved[i] = baseName;
            }
        }

        return resolved;
    }

    public static string GetLocalIPv4()
    {
        try
        {
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                foreach (UnicastIPAddressInformation ip in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ip.Address.AddressFamily == AddressFamily.InterNetwork &&
                        !IPAddress.IsLoopback(ip.Address))
                    {
                        return ip.Address.ToString();
                    }
                }
            }
        }
        catch
        {
        }

        return "127.0.0.1";
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        Application.runInBackground = true;
    }

    private void OnDestroy()
    {
        StopDiscovery();
        ShutdownConnection(false);
        if (Instance == this) Instance = null;
    }

    private void OnApplicationQuit()
    {
        StopDiscovery();
        ShutdownConnection(false);
    }

    private void Update()
    {
        while (mainThreadQueue.TryDequeue(out Action action))
        {
            try
            {
                action?.Invoke();
            }
            catch (Exception ex)
            {
                Debug.LogError($"RTSNetManager main-thread error: {ex}");
            }
        }

        if (Role == NetRole.Host && !IsInBattle && running)
        {
            broadcastTimer -= Time.unscaledDeltaTime;
            if (broadcastTimer <= 0f)
            {
                broadcastTimer = 0.85f;
                SendDiscoveryBeacon();
            }
        }

        if (discoveryRunning)
        {
            bool removed = false;
            float now = Time.unscaledTime;
            for (int i = discoveredRooms.Count - 1; i >= 0; i--)
            {
                if (now - discoveredRooms[i].lastSeenTime > 3.5f)
                {
                    discoveredRooms.RemoveAt(i);
                    removed = true;
                }
            }

            if (removed) RoomsUpdated?.Invoke();
        }

        if (IsRemoteConnected)
        {
            pingTimer -= Time.unscaledDeltaTime;
            if (pingTimer <= 0f)
            {
                pingTimer = 2f;
                SendEnvelope("PING", JsonUtility.ToJson(new PingPayload { ticks = DateTime.UtcNow.Ticks }));
            }
        }
    }

    public void StartDiscovery()
    {
        if (discoveryRunning) return;
        discoveredRooms.Clear();
        discoveryRunning = true;

        try
        {
            discoveryListener = new UdpClient();
            discoveryListener.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            discoveryListener.ExclusiveAddressUse = false;
            discoveryListener.Client.Bind(new IPEndPoint(IPAddress.Any, DiscoveryPort));

            discoveryThread = new Thread(DiscoveryListenLoop) { IsBackground = true };
            discoveryThread.Start();
        }
        catch (Exception ex)
        {
            discoveryRunning = false;
            Debug.LogWarning($"RTSNetManager: UDP discovery unavailable ({ex.Message}). Direct IP still works.");
        }
    }

    public void StopDiscovery()
    {
        discoveryRunning = false;
        try { discoveryListener?.Close(); } catch { }
        discoveryListener = null;
        discoveredRooms.Clear();
    }

    private void DiscoveryListenLoop()
    {
        while (discoveryRunning)
        {
            try
            {
                IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                byte[] bytes = discoveryListener.Receive(ref remote);
                string json = Encoding.UTF8.GetString(bytes);
                DiscoveredRoom room = JsonUtility.FromJson<DiscoveredRoom>(json);
                if (room == null || string.IsNullOrEmpty(room.roomId)) continue;
                if (room.roomId == currentRoomId && Role == NetRole.Host) continue;

                string ip = remote.Address.ToString();
                if (ip == "::1") ip = "127.0.0.1";
                room.hostIp = ip;

                mainThreadQueue.Enqueue(() => UpsertDiscoveredRoom(room));
            }
            catch
            {
                if (!discoveryRunning) break;
            }
        }
    }

    private void UpsertDiscoveredRoom(DiscoveredRoom incoming)
    {
        incoming.lastSeenTime = Time.unscaledTime;
        for (int i = 0; i < discoveredRooms.Count; i++)
        {
            if (discoveredRooms[i].roomId == incoming.roomId)
            {
                discoveredRooms[i] = incoming;
                RoomsUpdated?.Invoke();
                return;
            }
        }

        discoveredRooms.Add(incoming);
        RoomsUpdated?.Invoke();
    }

    private void SendDiscoveryBeacon()
    {
        try
        {
            if (discoveryBroadcaster == null)
            {
                discoveryBroadcaster = new UdpClient();
                discoveryBroadcaster.EnableBroadcast = true;
            }

            DiscoveredRoom beacon = new DiscoveredRoom
            {
                roomId = currentRoomId,
                gameName = Lobby.gameName,
                hostName = Lobby.hostDisplayNick,
                mapName = Lobby.mapName,
                tcpPort = ActiveTcpPort,
                currentPlayers = Lobby.clientConnected ? 2 : 1,
                maxPlayers = 2,
            };

            byte[] data = Encoding.UTF8.GetBytes(JsonUtility.ToJson(beacon));
            discoveryBroadcaster.Send(data, data.Length, new IPEndPoint(IPAddress.Broadcast, DiscoveryPort));
            discoveryBroadcaster.Send(data, data.Length, new IPEndPoint(IPAddress.Loopback, DiscoveryPort));
        }
        catch
        {
        }
    }

    public bool HostGame(string hostNick, int hostRaceIndex, string mapName, string mapScene, string customGameName = "")
    {
        ShutdownConnection(false);

        string cleanNick = SanitizeNickname(hostNick);
        SavedNickname = cleanNick;

        TcpListener listener = null;
        int chosenPort = DefaultGamePort;
        for (int port = DefaultGamePort; port <= DefaultGamePort + 10; port++)
        {
            try
            {
                listener = new TcpListener(IPAddress.Any, port);
                listener.Start();
                chosenPort = port;
                break;
            }
            catch
            {
                listener = null;
            }
        }

        if (listener == null)
        {
            StatusNotice?.Invoke("Не удалось открыть TCP-порт для сервера (порты 47778–47788 заняты).");
            return false;
        }

        tcpListener = listener;
        ActiveTcpPort = chosenPort;
        Role = NetRole.Host;
        IsInBattle = false;
        running = true;
        currentRoomId = Guid.NewGuid().ToString("N");

        Lobby = new LobbyStatePayload
        {
            gameName = string.IsNullOrWhiteSpace(customGameName) ? $"Игра {cleanNick}" : customGameName.Trim(),
            mapName = mapName,
            mapScene = mapScene,
            hostRawNick = cleanNick,
            clientRawNick = "",
            hostDisplayNick = cleanNick,
            clientDisplayNick = "",
            hostRaceIndex = hostRaceIndex,
            clientRaceIndex = 0,
            clientConnected = false,
        };

        acceptThread = new Thread(AcceptLoop) { IsBackground = true };
        acceptThread.Start();

        broadcastTimer = 0f;
        LobbyUpdated?.Invoke();
        StatusNotice?.Invoke($"Сервер создан ({GetLocalIPv4()}:{ActiveTcpPort}). Ожидание игрока...");
        return true;
    }

    public void JoinGame(string ipAddress, int port, string clientNick, int clientRaceIndex)
    {
        ShutdownConnection(false);

        string cleanNick = SanitizeNickname(clientNick);
        SavedNickname = cleanNick;

        string targetIp = string.IsNullOrWhiteSpace(ipAddress) ? "127.0.0.1" : ipAddress.Trim();
        SavedLastIp = targetIp;

        Role = NetRole.Client;
        IsInBattle = false;
        running = true;
        ActiveTcpPort = port > 0 ? port : DefaultGamePort;

        StatusNotice?.Invoke($"Подключение к {targetIp}:{ActiveTcpPort}...");

        Thread connectThread = new Thread(() =>
        {
            try
            {
                TcpClient client = new TcpClient();
                IAsyncResult ar = client.BeginConnect(targetIp, ActiveTcpPort, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(4.5)))
                {
                    client.Close();
                    throw new TimeoutException("Таймаут подключения (сервер не отвечает).");
                }

                client.EndConnect(ar);
                client.NoDelay = true;

                peerClient = client;
                peerStream = client.GetStream();

                SendEnvelope("HELLO", JsonUtility.ToJson(new HelloPayload
                {
                    nickname = cleanNick,
                    raceIndex = clientRaceIndex,
                }));

                mainThreadQueue.Enqueue(() => StatusNotice?.Invoke("Подключено к серверу. Загрузка лобби..."));
                ReadLoop(client);
            }
            catch (Exception ex)
            {
                mainThreadQueue.Enqueue(() =>
                {
                    if (Role == NetRole.Client)
                    {
                        ShutdownConnection(false);
                        StatusNotice?.Invoke($"Ошибка подключения: {ex.Message}");
                        Disconnected?.Invoke(ex.Message);
                    }
                });
            }
        })
        { IsBackground = true };
        connectThread.Start();
    }

    public void SetLocalRace(int raceIndex)
    {
        if (Role == NetRole.Host)
        {
            Lobby.hostRaceIndex = raceIndex;
            BroadcastLobbyState();
        }
        else if (Role == NetRole.Client && IsRemoteConnected)
        {
            SendEnvelope("RACE", JsonUtility.ToJson(new RaceChangePayload { raceIndex = raceIndex }));
        }
    }

    public void SendLobbyChat(string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        string trimmed = message.Trim();
        if (trimmed.Length > 180) trimmed = trimmed.Substring(0, 180);

        if (Role == NetRole.Host)
        {
            string sender = Lobby.hostDisplayNick;
            ChatReceived?.Invoke(sender, trimmed);
            if (IsRemoteConnected)
            {
                SendEnvelope("CHAT", JsonUtility.ToJson(new ChatPayload { sender = sender, text = trimmed }));
            }
        }
        else if (Role == NetRole.Client && IsRemoteConnected)
        {
            SendEnvelope("CHAT", JsonUtility.ToJson(new ChatPayload { sender = Lobby.clientDisplayNick, text = trimmed }));
        }
    }

    public bool StartMultiplayerMatch()
    {
        if (Role != NetRole.Host || !Lobby.clientConnected || !IsRemoteConnected) return false;

        IsInBattle = true;
        StartMatchPayload payload = new StartMatchPayload
        {
            mapScene = string.IsNullOrEmpty(Lobby.mapScene) ? "BattleScene" : Lobby.mapScene,
            hostNick = Lobby.hostDisplayNick,
            clientNick = Lobby.clientDisplayNick,
            hostRaceIndex = Lobby.hostRaceIndex,
            clientRaceIndex = Lobby.clientRaceIndex,
        };

        SendEnvelope("START_MATCH", JsonUtility.ToJson(payload));
        ApplyMatchSetupAndLoad(payload);
        return true;
    }

    public void SendBattlePacket(string packetType, string jsonPayload)
    {
        if (!IsMultiplayer || !IsRemoteConnected) return;
        SendEnvelope(packetType, jsonPayload);
    }

    public void LeaveSession()
    {
        ShutdownConnection(false);
    }

    private void AcceptLoop()
    {
        while (running && tcpListener != null)
        {
            try
            {
                TcpClient incoming = tcpListener.AcceptTcpClient();
                incoming.NoDelay = true;

                if (IsInBattle || (peerClient != null && peerClient.Connected))
                {
                    incoming.Close();
                    continue;
                }

                peerClient = incoming;
                peerStream = incoming.GetStream();
                readThread = new Thread(() => ReadLoop(incoming)) { IsBackground = true };
                readThread.Start();
            }
            catch
            {
                if (!running) break;
            }
        }
    }

    private void ReadLoop(TcpClient client)
    {
        NetworkStream stream = client.GetStream();
        byte[] lenBuf = new byte[4];

        try
        {
            while (running && client.Connected)
            {
                if (!ReadExact(stream, lenBuf, 4)) break;
                int len = BitConverter.ToInt32(lenBuf, 0);
                if (len <= 0 || len > 4 * 1024 * 1024) break;

                byte[] payloadBuf = new byte[len];
                if (!ReadExact(stream, payloadBuf, len)) break;

                string json = Encoding.UTF8.GetString(payloadBuf);
                mainThreadQueue.Enqueue(() => HandleEnvelopeJson(json));
            }
        }
        catch
        {
        }

        mainThreadQueue.Enqueue(() => HandlePeerDropped(client));
    }

    private static bool ReadExact(NetworkStream stream, byte[] buffer, int count)
    {
        int offset = 0;
        while (offset < count)
        {
            int read = stream.Read(buffer, offset, count - offset);
            if (read <= 0) return false;
            offset += read;
        }
        return true;
    }

    private void SendEnvelope(string type, string data)
    {
        if (peerStream == null || peerClient == null || !peerClient.Connected) return;

        try
        {
            string json = JsonUtility.ToJson(new NetEnvelope { type = type, data = data });
            byte[] body = Encoding.UTF8.GetBytes(json);
            byte[] len = BitConverter.GetBytes(body.Length);

            lock (sendLock)
            {
                if (peerStream == null) return;
                peerStream.Write(len, 0, 4);
                peerStream.Write(body, 0, body.Length);
                peerStream.Flush();
            }
        }
        catch
        {
        }
    }

    private void HandleEnvelopeJson(string json)
    {
        NetEnvelope env = JsonUtility.FromJson<NetEnvelope>(json);
        if (env == null || string.IsNullOrEmpty(env.type)) return;

        switch (env.type)
        {
            case "PING":
                SendEnvelope("PONG", env.data);
                break;

            case "PONG":
            {
                PingPayload p = JsonUtility.FromJson<PingPayload>(env.data);
                if (p != null && p.ticks > 0)
                {
                    double ms = TimeSpan.FromTicks(DateTime.UtcNow.Ticks - p.ticks).TotalMilliseconds;
                    CurrentPingMs = Mathf.Clamp(Mathf.RoundToInt((float)ms), 1, 999);
                }
                break;
            }

            case "HELLO":
                if (Role == NetRole.Host)
                {
                    HelloPayload h = JsonUtility.FromJson<HelloPayload>(env.data);
                    string cNick = SanitizeNickname(h != null ? h.nickname : "Player");
                    Lobby.clientRawNick = cNick;
                    Lobby.clientRaceIndex = h != null ? h.raceIndex : 0;
                    Lobby.clientConnected = true;

                    string[] resolved = ResolveUniqueNicknames(Lobby.hostRawNick, Lobby.clientRawNick);
                    Lobby.hostDisplayNick = resolved[0];
                    Lobby.clientDisplayNick = resolved[1];

                    BroadcastLobbyState();
                    string joinMsg = $"{Lobby.clientDisplayNick} подключился к лобби.";
                    ChatReceived?.Invoke("Система", joinMsg);
                    SendEnvelope("CHAT", JsonUtility.ToJson(new ChatPayload { sender = "Система", text = joinMsg }));
                }
                break;

            case "LOBBY":
                if (Role == NetRole.Client)
                {
                    LobbyStatePayload s = JsonUtility.FromJson<LobbyStatePayload>(env.data);
                    if (s != null)
                    {
                        Lobby = s;
                        LobbyUpdated?.Invoke();
                    }
                }
                break;

            case "RACE":
                if (Role == NetRole.Host)
                {
                    RaceChangePayload r = JsonUtility.FromJson<RaceChangePayload>(env.data);
                    if (r != null)
                    {
                        Lobby.clientRaceIndex = r.raceIndex;
                        BroadcastLobbyState();
                    }
                }
                break;

            case "CHAT":
            {
                ChatPayload c = JsonUtility.FromJson<ChatPayload>(env.data);
                if (c != null && !string.IsNullOrEmpty(c.text))
                {
                    if (Role == NetRole.Host)
                    {
                        string sender = Lobby.clientDisplayNick;
                        ChatReceived?.Invoke(sender, c.text);
                        SendEnvelope("CHAT", JsonUtility.ToJson(new ChatPayload { sender = sender, text = c.text }));
                    }
                    else
                    {
                        ChatReceived?.Invoke(c.sender, c.text);
                    }
                }
                break;
            }

            case "START_MATCH":
                if (Role == NetRole.Client)
                {
                    StartMatchPayload start = JsonUtility.FromJson<StartMatchPayload>(env.data);
                    if (start != null)
                    {
                        IsInBattle = true;
                        ApplyMatchSetupAndLoad(start);
                    }
                }
                break;

            default:
                BattlePacketReceived?.Invoke(env.type, env.data);
                break;
        }
    }

    private void BroadcastLobbyState()
    {
        LobbyUpdated?.Invoke();
        if (IsRemoteConnected)
        {
            SendEnvelope("LOBBY", JsonUtility.ToJson(Lobby));
        }
    }

    private void ApplyMatchSetupAndLoad(StartMatchPayload payload)
    {
        StopDiscovery();
        FactionData hostFaction = RTSContentRegistry.GetFactionByIndex(payload.hostRaceIndex);
        FactionData clientFaction = RTSContentRegistry.GetFactionByIndex(payload.clientRaceIndex);

        GameSetup.SetFactions(hostFaction, clientFaction);
        GameSetup.SetPlayerNames(payload.hostNick, payload.clientNick);
        GameSetup.SetMultiplayerSession(true, LocalPlayerId);

        Time.timeScale = 1f;
        SceneManager.LoadScene(string.IsNullOrEmpty(payload.mapScene) ? "BattleScene" : payload.mapScene);
    }

    private void HandlePeerDropped(TcpClient dropped)
    {
        if (peerClient != dropped) return;

        try { peerStream?.Close(); } catch { }
        try { peerClient?.Close(); } catch { }
        peerStream = null;
        peerClient = null;
        CurrentPingMs = 0;

        if (Role == NetRole.Host && !IsInBattle)
        {
            string leftName = Lobby.clientDisplayNick;
            Lobby.clientConnected = false;
            Lobby.clientRawNick = "";
            Lobby.clientDisplayNick = "";
            Lobby.hostDisplayNick = Lobby.hostRawNick;
            LobbyUpdated?.Invoke();
            if (!string.IsNullOrEmpty(leftName))
            {
                ChatReceived?.Invoke("Система", $"{leftName} покинул лобби.");
            }
            return;
        }

        string msg = Role == NetRole.Host ? "Соперник отключился от матча." : "Соединение с сервером потеряно.";
        ShutdownConnection(false);
        Disconnected?.Invoke(msg);
    }

    private void ShutdownConnection(bool notify)
    {
        running = false;
        IsInBattle = false;
        CurrentPingMs = 0;
        currentRoomId = "";

        try { peerStream?.Close(); } catch { }
        try { peerClient?.Close(); } catch { }
        try { tcpListener?.Stop(); } catch { }
        try { discoveryBroadcaster?.Close(); } catch { }

        peerStream = null;
        peerClient = null;
        tcpListener = null;
        discoveryBroadcaster = null;

        NetRole prev = Role;
        Role = NetRole.None;
        Lobby = new LobbyStatePayload();

        GameSetup.SetMultiplayerSession(false, 0);

        if (notify && prev != NetRole.None)
        {
            Disconnected?.Invoke("Сетевая сессия завершена.");
        }
    }
}
