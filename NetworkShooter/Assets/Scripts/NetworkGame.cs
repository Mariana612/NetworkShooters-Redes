using System;
using System.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class NetworkGame : MonoBehaviour
{
    public const int MaxPlayers = 6;
    public NetworkManager manager;
    public NetworkObject playerPrefab;
    public NetworkObject bulletPrefab;
    public NetworkObject[] pickupPrefabs;
    public Transform[] playerSpawns;
    public Transform[] pickupSpawns;
    public float pickupInterval = 15f;

    string address = "127.0.0.1";
    string portText = "7777";
    string status = "Sin conexión";
    Coroutine spawnRoutine;

    void Awake()
    {
        manager.NetworkConfig.ConnectionApproval = true;
        manager.ConnectionApprovalCallback += Approve;
        manager.OnClientConnectedCallback += OnConnected;
        manager.OnClientDisconnectCallback += OnDisconnected;
    }

    void OnDestroy()
    {
        if (manager == null) return;
        manager.ConnectionApprovalCallback -= Approve;
        manager.OnClientConnectedCallback -= OnConnected;
        manager.OnClientDisconnectCallback -= OnDisconnected;
    }

    void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        response.Approved = manager.ConnectedClients.Count < MaxPlayers;
        response.CreatePlayerObject = response.Approved;
        response.Reason = response.Approved ? string.Empty : "La sala está llena";
    }

    void OnConnected(ulong id)
    {
        status = $"Jugadores: {manager.ConnectedClients.Count}/{MaxPlayers}";
        if (!manager.IsServer || !manager.ConnectedClients.TryGetValue(id, out var client) || client.PlayerObject == null) return;
        if (playerSpawns.Length > 0)
            client.PlayerObject.transform.position = playerSpawns[(int)(id % (ulong)playerSpawns.Length)].position + Vector3.right * (int)(id / (ulong)playerSpawns.Length) * 1.5f;
    }

    void OnDisconnected(ulong id) => status = manager.IsListening
        ? $"Jugadores: {manager.ConnectedClients.Count}/{MaxPlayers}"
        : "Desconectado";

    void OnGUI()
    {
        GUILayout.BeginArea(new Rect(10, 10, 250, 155), GUI.skin.box);
        GUILayout.Label(status);
        if (!manager.IsListening)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("IP VPN", GUILayout.Width(55));
            address = GUILayout.TextField(address);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Puerto", GUILayout.Width(55));
            portText = GUILayout.TextField(portText);
            GUILayout.EndHorizontal();
            if (ushort.TryParse(portText, out var port) && port > 0)
            {
                if (GUILayout.Button("Crear sala"))
                {
                    manager.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", port, "0.0.0.0");
                    status = manager.StartHost() ? $"Sala abierta: {address}:{port}" : "No se pudo crear la sala";
                    if (manager.IsServer) spawnRoutine = StartCoroutine(SpawnPickups());
                }
                if (GUILayout.Button("Unirse"))
                {
                    manager.GetComponent<UnityTransport>().SetConnectionData(address.Trim(), port);
                    status = manager.StartClient() ? "Conectando..." : "No se pudo conectar";
                }
            }
        }
        else if (GUILayout.Button("Salir de la sala"))
        {
            if (spawnRoutine != null) StopCoroutine(spawnRoutine);
            manager.Shutdown();
            status = "Sin conexión";
        }
        GUILayout.EndArea();
    }

    IEnumerator SpawnPickups()
    {
        while (manager.IsServer)
        {
            yield return new WaitForSeconds(pickupInterval);
            if (pickupPrefabs.Length == 0 || pickupSpawns.Length == 0) continue;
            var prefab = pickupPrefabs[UnityEngine.Random.Range(0, pickupPrefabs.Length)];
            var point = pickupSpawns[UnityEngine.Random.Range(0, pickupSpawns.Length)];
            if (prefab == null || point == null) continue;
            var pickup = Instantiate(prefab, point.position, Quaternion.identity);
            pickup.Spawn();
        }
    }
}

public sealed class NetworkPlayer : NetworkBehaviour
{
    readonly NetworkVariable<float> health = new(100f);
    readonly NetworkVariable<bool> facingLeft = new(false);
    PlayerControl settings;
    Rigidbody2D body;
    Animator animator;
    SpriteRenderer sprite;
    GroundCheck ground;
    float horizontal;
    bool jumpRequested;
    bool fireRequested;
    int jumpsLeft;
    float nextFire;
    float rangeUntil, damageUntil, tripleUntil;

    void Awake()
    {
        settings = GetComponent<PlayerControl>();
        settings.enabled = false;
        body = GetComponent<Rigidbody2D>();
        animator = GetComponent<Animator>();
        sprite = GetComponent<SpriteRenderer>();
        ground = settings.groundCheck;
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            var game = FindAnyObjectByType<NetworkGame>();
            if (game != null && game.playerSpawns.Length > 0)
                transform.position = game.playerSpawns[(int)(OwnerClientId % (ulong)game.playerSpawns.Length)].position + Vector3.right * (int)(OwnerClientId / (ulong)game.playerSpawns.Length) * 1.5f;
        }
        body.simulated = IsServer;
        jumpsLeft = settings.maxJumps;
        health.OnValueChanged += HealthChanged;
        facingLeft.OnValueChanged += FacingChanged;
        HealthChanged(health.Value, health.Value);
        FacingChanged(facingLeft.Value, facingLeft.Value);
    }

    public override void OnNetworkDespawn()
    {
        health.OnValueChanged -= HealthChanged;
        facingLeft.OnValueChanged -= FacingChanged;
    }

    void HealthChanged(float previous, float current)
    {
        var h = GetComponent<Health>();
        if (h != null) h.SetNetworkHealth(current);
    }

    void FacingChanged(bool previous, bool current) => sprite.flipX = current;

    void Update()
    {
        if (!IsSpawned) return;
        if (IsOwner && Keyboard.current != null)
        {
            float x = (Keyboard.current.dKey.isPressed ? 1 : 0) - (Keyboard.current.aKey.isPressed ? 1 : 0);
            SubmitInputRpc(x, Keyboard.current.wKey.wasPressedThisFrame, Keyboard.current.spaceKey.wasPressedThisFrame);
        }
        animator.SetFloat("movimiento", Mathf.Abs(body.linearVelocity.x));
        animator.SetFloat("velocidadY", body.linearVelocity.y);
        if (ground != null) animator.SetBool("onGround", ground.IsGrounded);
    }

    [Rpc(SendTo.Server)]
    void SubmitInputRpc(float x, bool jump, bool fire)
    {
        horizontal = Mathf.Clamp(x, -1, 1);
        jumpRequested |= jump;
        fireRequested |= fire;
    }

    void FixedUpdate()
    {
        if (!IsSpawned || !IsServer || health.Value <= 0) return;
        if (ground != null && ground.IsGrounded && body.linearVelocity.y <= 0.1f)
            jumpsLeft = settings.maxJumps;
        if (jumpRequested && jumpsLeft > 0)
        {
            body.linearVelocity = new Vector2(body.linearVelocity.x, settings.jumpForce);
            jumpsLeft--;
        }
        jumpRequested = false;
        body.linearVelocity = new Vector2(horizontal * settings.speed, body.linearVelocity.y);
        if (horizontal != 0) facingLeft.Value = horizontal < 0;
        if (fireRequested && Time.time >= nextFire) Fire();
        fireRequested = false;
    }

    void Fire()
    {
        nextFire = Time.time + settings.fireRate;
        animator.SetTrigger("disparo");
        float direction = facingLeft.Value ? -1 : 1;
        Vector3 offset = settings.firePoint.localPosition;
        offset.x = Mathf.Abs(offset.x) * direction;
        SpawnBullet(direction, 0, offset);
        if (Time.time < tripleUntil)
        {
            SpawnBullet(direction, settings.tripleAngle, offset);
            SpawnBullet(direction, -settings.tripleAngle, offset);
        }
    }

    void SpawnBullet(float direction, float angle, Vector3 offset)
    {
        var prefab = FindAnyObjectByType<NetworkGame>().bulletPrefab;
        var objectInstance = Instantiate(prefab, transform.position + offset, Quaternion.identity);
        objectInstance.Spawn();
        objectInstance.GetComponent<NetworkBullet>().Launch(NetworkObjectId, direction, angle,
            Time.time < rangeUntil ? 2f : 1f, Time.time < damageUntil ? 2f : 1f);
    }

    public void Damage(float amount)
    {
        if (IsServer && health.Value > 0) health.Value = Mathf.Max(0, health.Value - amount);
    }

    public void GivePowerUp(PowerUp item)
    {
        if (!IsServer) return;
        float until = Time.time + item.duration;
        switch (item.type)
        {
            case PowerUpType.Largo: rangeUntil = until; break;
            case PowerUpType.Incrementar: damageUntil = until; break;
            case PowerUpType.Triple: tripleUntil = until; break;
        }
    }
}

public sealed class NetworkBullet : NetworkBehaviour
{
    Rigidbody2D body;
    Collider2D hitbox;
    Bullet settings;
    ulong shooter;
    float damage;
    bool finished;

    void Awake()
    {
        settings = GetComponent<Bullet>();
        settings.enabled = false;
        body = GetComponent<Rigidbody2D>();
        hitbox = GetComponent<Collider2D>();
    }

    public override void OnNetworkSpawn() => body.simulated = IsServer;

    public void Launch(ulong ownerId, float direction, float angle, float range, float boost)
    {
        if (!IsServer) return;
        shooter = ownerId;
        damage = settings.damage * boost;
        float radians = angle * Mathf.Deg2Rad;
        body.linearVelocity = new Vector2(direction * Mathf.Cos(radians), Mathf.Sin(radians)) * settings.speed;
        transform.rotation = Quaternion.Euler(0, 0, direction * angle);
        StartCoroutine(Expire(settings.lifeTime * range));
    }

    IEnumerator Expire(float seconds)
    {
        yield return new WaitForSeconds(seconds);
        if (IsSpawned) NetworkObject.Despawn();
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (!IsServer || finished || !IsSpawned) return;
        var player = other.GetComponentInParent<NetworkPlayer>();
        if (player != null && player.NetworkObjectId == shooter) return;
        if (other.GetComponent<NetworkBullet>() != null || other.GetComponent<NetworkPickup>() != null) return;
        finished = true;
        if (player != null) player.Damage(damage);
        NetworkObject.Despawn();
    }
}

public sealed class NetworkPickup : NetworkBehaviour
{
    PowerUp item;
    bool collected;

    void Awake()
    {
        item = GetComponent<PowerUp>();
        item.enabled = false;
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (!IsServer || collected) return;
        var player = other.GetComponentInParent<NetworkPlayer>();
        if (player == null) return;
        collected = true;
        player.GivePowerUp(item);
        NetworkObject.Despawn();
    }
}
