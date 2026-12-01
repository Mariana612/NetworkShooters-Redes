using Unity.Netcode;
using UnityEngine;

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
