using System.Collections;
using Unity.Netcode;
using UnityEngine;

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
