using System;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

public partial class GameClient : MonoBehaviour
{
    public string serverIP = "127.0.0.1";
    public int serverPort = 7777;

    private TcpClient socket;
    private NetworkStream stream;
    public readonly System.Collections.Generic.Queue<LobbyChatMessage> ChatHistory = new System.Collections.Generic.Queue<LobbyChatMessage>();
    public NetworkMessage LatestLobbyState { get; private set; }
    private bool isConnected = false;
    private bool isConnecting = false;
    private int playerId = -1;


    private ServerGameState pendingGameState;

    public event Action<int> OnConnected;
    public event Action<string> OnConnectionFailed;
    public event Action OnDisconnected;
    public event Action<NetworkMessage> OnMessageReceived;
    public event Action<ServerGameState> OnGameStateReceived;

    private static GameClient instance;
    public static GameClient Instance => instance;

    void Awake()
    {
        if (instance == null)
        {
            instance = this;
            Application.runInBackground = true;
            DontDestroyOnLoad(gameObject);
        }
        else Destroy(gameObject);
    }

    

    // Keep ownership of each attempt separate so Back can safely cancel it.
    public async void ConnectToServer(string ip = null)
    {
        if (isConnected || isConnecting) return;
        if (!string.IsNullOrEmpty(ip)) serverIP = ip;
        MainThreadDispatcher.EnsureCreated();
        pendingGameState = null;
        isConnecting = true;
        TcpClient attempt = null;
        try
        {
            socket = attempt = new TcpClient();
            await attempt.ConnectAsync(serverIP, serverPort);
            if (socket != attempt) return;
            attempt.SendTimeout = 2000;
            var input = stream = attempt.GetStream();
            lastPulse = Time.realtimeSinceStartup;
            isConnected = true;
            isConnecting = false;
            var receiver = new Thread(() => ReceiveData(attempt, input)) { IsBackground = true };
            receiver.Start();
            SendMessage(new NetworkMessage { type = resumeKey == null ? "Connect" : "Resume", data = resumeKey ?? "{}" });
        }
        catch (Exception ex)
        {
            if (socket != attempt) return;
            socket = null;
            stream = null;
            attempt?.Close();
            isConnecting = isConnected = false;
            OnConnectionFailed?.Invoke(ex.Message);
        }
    }

    public void SendMessage(NetworkMessage message)
    {
        if (!isConnected || stream == null) return;
        try
        {
            string json = JsonUtility.ToJson(message) + "\n";
            byte[] data = Encoding.UTF8.GetBytes(json);
            stream.Write(data, 0, data.Length);
            stream.Flush();
        }
        catch (Exception ex)
        {
            Debug.LogError($"Ошибка отправки: {ex.Message}");
            var source = socket; EnqueueToMainThread(() => { if (socket == source) Disconnect(); });
        }
    }

    public void SendGameAction(GameActionMessage action)
    {
#if UNITY_EDITOR
        if (SandboxActive) { SandboxAction(action); return; }
#endif
        if (Paused || resumeKey != null) return;
        SendMessage(new NetworkMessage { type = "GameAction", data = JsonUtility.ToJson(action) });
    }

    public void SendAttack(string cardId, BoardPosition fromPos, BoardPosition targetPos)
    {
        var action = new GameActionMessage
        {
            actionType = "Attack",
            cardId = cardId,
            fromPos = fromPos,
            targetPosition = targetPos
        };
        SendGameAction(action);
    }

    public void SendMoveUnit(string cardId, BoardPosition fromPos, BoardPosition toPos)
    {
        var action = new GameActionMessage
        {
            actionType = "MoveUnit",
            cardId = cardId,
            fromPos = fromPos,
            toPos = toPos
        };
        SendGameAction(action);
    }

    public void SendReviveUnit(string cardId, BoardPosition position)
    {
        var action = new GameActionMessage
        {
            actionType = "ReviveUnit",
            cardId = cardId,
            position = position
        };
        SendGameAction(action);
    }

    public void SendReady(bool isReady)
    {
        SendMessage(new NetworkMessage
        {
            type = "Ready",
            data = JsonUtility.ToJson(new ReadyMessage { playerId = playerId, isReady = isReady })
        });
    }

    public void SendChangeRole(string newRole, int targetSlot)
    {
        SendMessage(new NetworkMessage
        {
            type = "ChangeRole",
            data = JsonUtility.ToJson(new ChangeRoleMessage { playerId = playerId, newRole = newRole, targetSlot = targetSlot })
        });
    }

    public void SendClassAction(string actionType, int classId, int slotIndex)
    {
        SendMessage(new NetworkMessage
        {
            type = "ClassAction",
            data = JsonUtility.ToJson(new ClassActionMessage { playerId = playerId, actionType = actionType, classId = classId, slotIndex = slotIndex })
        });
    }

    private void ReceiveData(TcpClient source, NetworkStream input)
    {
        var messageBuffer = new StringBuilder();
        var decoder = Encoding.UTF8.GetDecoder();
        char[] chars = new char[4097];
        byte[] buffer = new byte[4096];
        try
        {
            while (source.Connected)
            {
                int bytesRead = input.Read(buffer, 0, buffer.Length);
                if (bytesRead == 0) break;
                string receivedData = new string(chars, 0, decoder.GetChars(buffer, 0, bytesRead, chars, 0));
                messageBuffer.Append(receivedData);
                string[] messages = messageBuffer.ToString().Split('\n');
                for (int i = 0; i < messages.Length - 1; i++)
                {
                    string msg = messages[i].Trim();
                    if (!string.IsNullOrEmpty(msg))
                        ProcessServerMessage(msg, source);
                }
                messageBuffer.Clear();
                messageBuffer.Append(messages[messages.Length - 1]);
            }
        }
        catch (Exception ex) when (ex is System.IO.IOException || ex is ObjectDisposedException || ex is SocketException) { }
        finally { EnqueueToMainThread(() => { if (socket == source) Disconnect(); }); }
    }

    private void ProcessServerMessage(string jsonData, TcpClient source)
    {
        try
        {
            NetworkMessage message = JsonUtility.FromJson<NetworkMessage>(jsonData);
            EnqueueToMainThread(() => { if (socket == source) HandleServerMessage(message); });
        }
        catch (Exception ex) { Debug.LogError($"Ошибка парсинга: {ex.Message}"); }
    }

    private void HandleServerMessage(NetworkMessage message)
    {
        if (message.type == "LobbyState") LatestLobbyState = message;
        switch (message.type)
        {
            case "Presence":
                lastPulse = Time.realtimeSinceStartup;
                var pulse = JsonUtility.FromJson<Presence>(message.data);
                Paused = pulse.paused;
                Seconds = pulse.seconds;
                break;
            case "Resumed":
                ResumeAccepted(JsonUtility.FromJson<StartGameMessage>(message.data));
                break;
            case "ConnectionResult": HandleConnectionResult(message); break;
            case "Chat":
                if (ChatHistory.Count >= 60) ChatHistory.Dequeue();
                ChatHistory.Enqueue(JsonUtility.FromJson<LobbyChatMessage>(message.data));
                OnMessageReceived?.Invoke(message);
                break;
            case "LobbyState":
            case "PlayerDisconnected":
                OnMessageReceived?.Invoke(message);
                break;
            case "StartGame":
                Remember(JsonUtility.FromJson<StartGameMessage>(message.data));
                OnMessageReceived?.Invoke(message);
                break;
            case "GameState": HandleGameState(message); break;
        }
    }

    private void HandleConnectionResult(NetworkMessage message)
    {
        var result = JsonUtility.FromJson<ConnectionResultMessage>(message.data);
        if (result.success)
        {
            playerId = result.playerId;
            OnConnected?.Invoke(playerId);
        }
        else OnConnectionFailed?.Invoke(result.message);
    }

    private void HandleGameState(NetworkMessage message)
    {
        try
        {
            var state = JsonUtility.FromJson<ServerGameState>(message.data);
            if (state.Winner != 0) { Paused=false; ForgetMatch(); }
            pendingGameState = state;
            OnGameStateReceived?.Invoke(state);
        }
        catch (Exception ex) { Debug.LogError($"Ошибка десериализации: {ex.Message}"); }
    }

    public ServerGameState GetPendingGameState()
    {
        var state = pendingGameState;
        pendingGameState = null;
        return state;
    }

    private void EnqueueToMainThread(Action action)
    {
        var dispatcher = MainThreadDispatcher.Instance;
        if (dispatcher != null) dispatcher.Enqueue(action);
        else action();
    }

    public void Disconnect()
    {
#if UNITY_EDITOR
        if(SandboxActive) { SandboxActive=false; pendingGameState=null; return; }
#endif
        resumeKey = null;
        Paused = false;
        if (!isConnected && !isConnecting) return;
        isConnected = false;
        isConnecting = false;
        var previous = socket;
        socket = null;
        stream = null;
        pendingGameState = null;
        LatestLobbyState = null;
        ChatHistory.Clear();
        previous?.Close();
        playerId = -1;
        OnDisconnected?.Invoke();
    }

    void OnDestroy() { Disconnect(); if (instance == this) instance = null; }

#if UNITY_EDITOR
    public bool IsConnected => isConnected || SandboxActive;
#else
    public bool IsConnected => isConnected;
#endif
    public bool IsConnecting => isConnecting;
    public int PlayerId => playerId;
}

