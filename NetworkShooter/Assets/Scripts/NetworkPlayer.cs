using System.Collections;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class NetworkPlayer : NetworkBehaviour
{
    readonly NetworkVariable<float> health = new(100f);
    readonly NetworkVariable<int> lives = new(3);
    readonly NetworkVariable<FixedString64Bytes> nickname = new(new FixedString64Bytes("Jugador"));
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
    Coroutine respawnRoutine;
    NetworkGame game;

    public bool HasLives => lives.Value > 0;
    public string DisplayName => nickname.Value.ToString();

    void Awake()
    {
        settings = GetComponent<PlayerControl>();
        settings.enabled = false;
        body = GetComponent<Rigidbody2D>();
        animator = GetComponent<Animator>();
        sprite = GetComponent<SpriteRenderer>();
        ground = settings.groundCheck;
        game = FindAnyObjectByType<NetworkGame>();
    }

    public override void OnNetworkSpawn()
    {
        body.simulated = false;
        jumpsLeft = settings.maxJumps;
        health.OnValueChanged += HealthChanged;
        facingLeft.OnValueChanged += FacingChanged;
        if (IsServer)
        {
            if (game != null)
            {
                transform.position = game.SpawnPositionFor(OwnerClientId);
                game.ApplyPlayerIdentity(OwnerClientId, this);
            }
            health.Value = GetComponent<Health>().maxHealth;
        }
        HealthChanged(health.Value, health.Value);
        FacingChanged(facingLeft.Value, facingLeft.Value);
    }

    public override void OnNetworkDespawn()
    {
        health.OnValueChanged -= HealthChanged;
        facingLeft.OnValueChanged -= FacingChanged;
        if (respawnRoutine != null) StopCoroutine(respawnRoutine);
    }

    public void Initialize(string playerName)
    {
        if (!IsServer) return;
        nickname.Value = new FixedString64Bytes(playerName);
    }

    public void PrepareForMatch()
    {
        if (!IsServer) return;
        if (respawnRoutine != null) StopCoroutine(respawnRoutine);
        respawnRoutine = null;
        body.simulated = false;
        body.linearVelocity = Vector2.zero;
        if (game != null) transform.position = game.SpawnPositionFor(OwnerClientId);
        lives.Value = 3;
        health.Value = GetComponent<Health>().maxHealth;
        horizontal = 0f;
        jumpRequested = fireRequested = false;
        jumpsLeft = settings.maxJumps;
        nextFire = rangeUntil = damageUntil = tripleUntil = 0f;
    }

    public void BeginMatch()
    {
        if (IsServer && lives.Value > 0) body.simulated = true;
    }

    public void PauseMatch()
    {
        if (!IsServer) return;
        body.linearVelocity = Vector2.zero;
        body.simulated = false;
        horizontal = 0f;
        jumpRequested = fireRequested = false;
    }

    void HealthChanged(float previous, float current)
    {
        var h = GetComponent<Health>();
        if (h != null) h.SetNetworkHealth(current);
    }

    void FacingChanged(bool previous, bool current) => sprite.flipX = current;

    void OnGUI()
    {
        if (!IsSpawned || Camera.main == null) return;
        Vector3 point = Camera.main.WorldToScreenPoint(transform.position + Vector3.up * 1.4f);
        if (point.z <= 0f) return;
        string label = $"{nickname.Value} · {lives.Value} vidas";
        GUI.Label(new Rect(point.x - 75f, Screen.height - point.y - 18f, 150f, 20f), label);
    }

    void Update()
    {
        if (!IsSpawned) return;
        if (IsOwner && game != null && game.IsPlaying && Keyboard.current != null && health.Value > 0f)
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
        if (game == null || !game.IsPlaying || health.Value <= 0f) return;
        horizontal = Mathf.Clamp(x, -1, 1);
        jumpRequested |= jump;
        fireRequested |= fire;
    }

    void FixedUpdate()
    {
        if (!IsSpawned || !IsServer || game == null || !game.IsPlaying || health.Value <= 0f) return;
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
        float direction = facingLeft.Value ? -1f : 1f;
        Vector3 offset = settings.firePoint.localPosition;
        offset.x = Mathf.Abs(offset.x) * direction;
        SpawnBullet(direction, 0f, offset);
        if (Time.time < tripleUntil)
        {
            SpawnBullet(direction, settings.tripleAngle, offset);
            SpawnBullet(direction, -settings.tripleAngle, offset);
        }
    }

    void SpawnBullet(float direction, float angle, Vector3 offset)
    {
        var game = FindAnyObjectByType<NetworkGame>();
        if (game == null || game.bulletPrefab == null) return;
        var objectInstance = Instantiate(game.bulletPrefab, transform.position + offset, Quaternion.identity);
        objectInstance.Spawn();
        objectInstance.GetComponent<NetworkBullet>().Launch(NetworkObjectId, direction, angle,
            Time.time < rangeUntil ? 2f : 1f, Time.time < damageUntil ? 2f : 1f);
    }

    public void Damage(float amount)
    {
        if (!IsServer || game == null || !game.IsPlaying || health.Value <= 0f || lives.Value <= 0) return;
        health.Value = Mathf.Max(0f, health.Value - amount);
        if (health.Value > 0f) return;

        lives.Value--;
        body.linearVelocity = Vector2.zero;
        horizontal = 0f;
        jumpRequested = false;
        fireRequested = false;
        if (lives.Value > 0) respawnRoutine = StartCoroutine(Respawn());
    }

    IEnumerator Respawn()
    {
        yield return new WaitForSeconds(GetComponent<Health>().deathDuration);
        if (!IsServer || !IsSpawned) yield break;
        if (game != null) transform.position = game.SpawnPositionFor(OwnerClientId);
        body.linearVelocity = Vector2.zero;
        body.simulated = true;
        jumpsLeft = settings.maxJumps;
        rangeUntil = damageUntil = tripleUntil = 0f;
        nextFire = 0f;
        health.Value = GetComponent<Health>().maxHealth;
        respawnRoutine = null;
    }

    public void GivePowerUp(PowerUp item)
    {
        if (!IsServer || game == null || !game.IsPlaying || health.Value <= 0f) return;
        float until = Time.time + item.duration;
        switch (item.type)
        {
            case PowerUpType.Largo: rangeUntil = until; break;
            case PowerUpType.Incrementar: damageUntil = until; break;
            case PowerUpType.Triple: tripleUntil = until; break;
        }
    }
}
