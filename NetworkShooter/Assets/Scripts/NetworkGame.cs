using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

public enum MatchPhase : byte { Lobby, Countdown, Playing, Finished }

public sealed class NetworkGame : NetworkBehaviour
{
    public const int MaxPlayers = 6;
    public NetworkManager manager;
    public NetworkObject playerPrefab;
    public NetworkObject bulletPrefab;
    public NetworkObject[] pickupPrefabs;
    public Transform[] playerSpawns;
    public Transform[] pickupSpawns;
    public float pickupInterval = 15f;

    readonly Dictionary<ulong, int> slots = new();
    readonly Dictionary<ulong, string> names = new();
    readonly NetworkVariable<MatchPhase> phase = new(MatchPhase.Lobby);
    readonly NetworkVariable<double> countdownEnd = new(0);
    readonly NetworkVariable<FixedString64Bytes> winnerName = new(new FixedString64Bytes(""));
    GUIStyle centeredStyle;
    GUIStyle countdownStyle;
    string hostAddress = "";
    string nicknameText = "";
    string portText = "7777";
    string status = "Crea una sala o únete a la IP VPN del anfitrión.";
    ushort activePort;
    Coroutine spawnRoutine;

    public bool IsPlaying => IsSpawned && phase.Value == MatchPhase.Playing;
    public MatchPhase Phase => phase.Value;

    void Awake()
    {
        centeredStyle = new GUIStyle { alignment = TextAnchor.MiddleCenter, fontSize = 22 };
        centeredStyle.normal.textColor = Color.white;
        countdownStyle = new GUIStyle { alignment = TextAnchor.MiddleCenter, fontSize = 72, fontStyle = FontStyle.Bold };
        countdownStyle.normal.textColor = Color.white;
        manager.NetworkConfig.ConnectionApproval = true;
        manager.ConnectionApprovalCallback += Approve;
        manager.OnClientConnectedCallback += OnConnected;
        manager.OnClientDisconnectCallback += OnDisconnected;
    }

    public override void OnNetworkSpawn()
    {
        if (!IsServer) return;
        phase.Value = MatchPhase.Lobby;
        countdownEnd.Value = 0;
        winnerName.Value = new FixedString64Bytes("");
    }

    public override void OnDestroy()
    {
        base.OnDestroy();
        if (manager == null) return;
        manager.ConnectionApprovalCallback -= Approve;
        manager.OnClientConnectedCallback -= OnConnected;
        manager.OnClientDisconnectCallback -= OnDisconnected;
    }

    void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        if (phase.Value != MatchPhase.Lobby)
        {
            response.Approved = false;
            response.CreatePlayerObject = false;
            response.Reason = "La partida ya comenzó. Espera la siguiente sala.";
            response.Pending = false;
            return;
        }
        int slot = FirstAvailableSlot();
        response.Approved = slot >= 0;
        response.CreatePlayerObject = response.Approved;
        response.Reason = response.Approved ? string.Empty : "Sala llena: máximo seis jugadores.";
        response.Pending = false;
        if (!response.Approved) return;

        slots[request.ClientNetworkId] = slot;
        string requested = request.Payload == null ? "" : Encoding.UTF8.GetString(request.Payload);
        requested = requested.Replace("\n", "").Replace("\r", "").Trim();
        if (requested.Length > 16) requested = requested.Substring(0, 16);
        names[request.ClientNetworkId] = string.IsNullOrWhiteSpace(requested) ? $"Jugador {slot + 1}" : requested;
        response.Position = GetSpawnPosition(slot);
    }

    int FirstAvailableSlot()
    {
        for (int slot = 0; slot < MaxPlayers; slot++)
            if (!slots.ContainsValue(slot)) return slot;
        return -1;
    }

    Vector3 GetSpawnPosition(int slot)
    {
        if (playerSpawns == null || playerSpawns.Length == 0) return Vector3.zero;
        int index = slot % playerSpawns.Length;
        var anchor = playerSpawns[index];
        if (anchor == null) return Vector3.zero;
        return anchor.position + Vector3.right * (slot / playerSpawns.Length) * 1.5f;
    }

    public Vector3 SpawnPositionFor(ulong clientId) =>
        GetSpawnPosition(slots.TryGetValue(clientId, out int slot) ? slot : 0);

    public void ApplyPlayerIdentity(ulong clientId, NetworkPlayer player)
    {
        if (!manager.IsServer || player == null) return;
        player.Initialize(names.TryGetValue(clientId, out string name) ? name : "Jugador");
    }

    void OnConnected(ulong id)
    {
        if (manager.IsServer)
        {
            status = $"Sala abierta, puerto {activePort}. Jugadores: {manager.ConnectedClients.Count}/{MaxPlayers}.";
            if (manager.ConnectedClients.TryGetValue(id, out var client) && client.PlayerObject != null)
                ApplyPlayerIdentity(id, client.PlayerObject.GetComponent<NetworkPlayer>());
        }
        else
        {
            status = "Conectado al anfitrión.";
        }
    }

    void OnDisconnected(ulong id)
    {
        if (manager.IsServer)
        {
            slots.Remove(id);
            names.Remove(id);
            status = $"Sala abierta, puerto {activePort}. Jugadores: {manager.ConnectedClients.Count}/{MaxPlayers}.";
        }
        else
        {
            status = string.IsNullOrWhiteSpace(manager.DisconnectReason)
                ? "Conexión perdida. Revisa IP VPN, puerto y firewall UDP."
                : manager.DisconnectReason;
        }
    }

    public bool StartMatch()
    {
        if (!IsSpawned || !manager.IsHost || phase.Value != MatchPhase.Lobby) return false;
        var players = FindObjectsByType<NetworkPlayer>();
        if (players.Length < 2) return false;
        foreach (var player in players) player.PrepareForMatch();
        winnerName.Value = new FixedString64Bytes("");
        countdownEnd.Value = manager.ServerTime.Time + 3.0;
        phase.Value = MatchPhase.Countdown;
        return true;
    }

    public void ReturnToLobby()
    {
        if (!IsSpawned || !manager.IsHost || phase.Value != MatchPhase.Finished) return;
        phase.Value = MatchPhase.Lobby;
        winnerName.Value = new FixedString64Bytes("");
        foreach (var player in FindObjectsByType<NetworkPlayer>())
            player.PrepareForMatch();
    }

    void Update()
    {
        if (!IsSpawned || !IsServer) return;
        if (phase.Value == MatchPhase.Countdown && manager.ServerTime.Time >= countdownEnd.Value)
        {
            foreach (var player in FindObjectsByType<NetworkPlayer>())
                player.BeginMatch();
            phase.Value = MatchPhase.Playing;
        }
        else if (phase.Value == MatchPhase.Playing)
        {
            int alive = 0;
            NetworkPlayer survivor = null;
            foreach (var player in FindObjectsByType<NetworkPlayer>())
                if (player.IsSpawned && player.HasLives)
                {
                    alive++;
                    survivor = player;
                }
            if (alive <= 1)
            {
                winnerName.Value = new FixedString64Bytes(alive == 1 ? survivor.DisplayName : "Empate");
                phase.Value = MatchPhase.Finished;
                foreach (var player in FindObjectsByType<NetworkPlayer>())
                    player.PauseMatch();
            }
        }
    }

    public bool CreateRoom(ushort port, string nickname)
    {
        if (manager.IsListening) return false;
        activePort = port;
        manager.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(nickname ?? "");
        manager.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", port, "0.0.0.0");
        bool started = manager.StartHost();
        status = started
            ? $"Sala abierta, puerto {port}. Comparte tu IP de VPN, no 127.0.0.1."
            : "No se pudo abrir la sala.";
        if (started) spawnRoutine = StartCoroutine(SpawnPickups());
        return started;
    }

    public bool JoinRoom(string address, ushort port, string nickname)
    {
        if (manager.IsListening) return false;
        if (!IPAddress.TryParse(address, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork)
        {
            status = "Ingresa la IP de VPN del anfitrión.";
            return false;
        }
        manager.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(nickname ?? "");
        manager.GetComponent<UnityTransport>().SetConnectionData(address, port);
        bool started = manager.StartClient();
        status = started ? $"Conectando a {address}:{port}..." : "No se pudo iniciar la conexión.";
        return started;
    }

    public void LeaveRoom()
    {
        if (spawnRoutine != null) StopCoroutine(spawnRoutine);
        spawnRoutine = null;
        manager.Shutdown();
        slots.Clear();
        names.Clear();
        if (HUDManager.Instance != null) HUDManager.Instance.ClearAll();
        status = "Sin conexión.";
    }

    void OnGUI()
    {
        if (!manager.IsListening)
        {
            DrawBackdrop();
            GUILayout.BeginArea(new Rect((Screen.width - 420f) / 2f, (Screen.height - 310f) / 2f, 420f, 310f), GUI.skin.box);
            GUILayout.Label("NETWORK SHOOTER", centeredStyle);
            GUILayout.Label(status);
            GUILayout.Label("Apodo (máximo 16 caracteres)");
            nicknameText = GUILayout.TextField(nicknameText, 16);
            GUILayout.Label("IP de VPN del anfitrión (solo para unirse)");
            hostAddress = GUILayout.TextField(hostAddress);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Puerto", GUILayout.Width(50));
            portText = GUILayout.TextField(portText);
            GUILayout.EndHorizontal();
            if (ushort.TryParse(portText, out ushort port) && port > 0)
            {
                if (GUILayout.Button("Crear sala como anfitrión")) CreateRoom(port, nicknameText);
                if (GUILayout.Button("Unirse a la sala")) JoinRoom(hostAddress.Trim(), port, nicknameText);
            }
            else GUILayout.Label("Puerto inválido.");
            GUILayout.EndArea();
        }
        else if (phase.Value == MatchPhase.Lobby || !IsSpawned)
        {
            DrawBackdrop();
            GUILayout.BeginArea(new Rect((Screen.width - 420f) / 2f, (Screen.height - 370f) / 2f, 420f, 370f), GUI.skin.box);
            GUILayout.Label("SALA DE ESPERA", centeredStyle);
            GUILayout.Label(status);
            GUILayout.Space(10);
            GUILayout.Label("Jugadores conectados:");
            var players = new List<NetworkPlayer>(FindObjectsByType<NetworkPlayer>());
            players.Sort((a, b) => a.OwnerClientId.CompareTo(b.OwnerClientId));
            foreach (var player in players)
                GUILayout.Label($"• {player.DisplayName}" + (player.OwnerClientId == NetworkManager.ServerClientId ? " (anfitrión)" : ""));
            GUILayout.Space(10);
            if (manager.IsHost)
            {
                if (players.Count < 2) GUILayout.Label("Se necesitan al menos 2 jugadores para iniciar.");
                else if (GUILayout.Button("Iniciar partida")) StartMatch();
            }
            else GUILayout.Label("Esperando a que el anfitrión inicie...");
            if (GUILayout.Button("Salir de la sala")) LeaveRoom();
            GUILayout.EndArea();
        }
        else if (phase.Value == MatchPhase.Countdown)
        {
            DrawBackdrop();
            int seconds = Mathf.Clamp(Mathf.CeilToInt((float)(countdownEnd.Value - manager.ServerTime.Time)), 1, 3);
            GUI.Label(new Rect(0, Screen.height / 2f - 70, Screen.width, 140), seconds.ToString(), countdownStyle);
        }
        else if (phase.Value == MatchPhase.Playing)
        {
            GUILayout.BeginArea(new Rect(10, 10, 180, 35));
            if (GUILayout.Button("Salir de la sala")) LeaveRoom();
            GUILayout.EndArea();
        }
        else if (phase.Value == MatchPhase.Finished)
        {
            DrawBackdrop();
            GUILayout.BeginArea(new Rect((Screen.width - 420f) / 2f, (Screen.height - 220f) / 2f, 420f, 220f), GUI.skin.box);
            string result = winnerName.Value.ToString();
            GUILayout.Label(result == "Empate" ? "EMPATE" : $"Victoria de {result}", centeredStyle);
            if (manager.IsHost && GUILayout.Button("Volver a sala de espera")) ReturnToLobby();
            if (GUILayout.Button("Salir de la sala")) LeaveRoom();
            GUILayout.EndArea();
        }
    }

    static void DrawBackdrop()
    {
        Color previous = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.82f);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = previous;
    }

    IEnumerator SpawnPickups()
    {
        while (manager.IsServer)
        {
            yield return new WaitForSeconds(pickupInterval);
            if (!IsPlaying || pickupPrefabs.Length == 0 || pickupSpawns.Length == 0) continue;
            var prefab = pickupPrefabs[UnityEngine.Random.Range(0, pickupPrefabs.Length)];
            var point = pickupSpawns[UnityEngine.Random.Range(0, pickupSpawns.Length)];
            if (prefab == null || point == null) continue;
            var pickup = Instantiate(prefab, point.position, Quaternion.identity);
            pickup.Spawn();
        }
    }
}
