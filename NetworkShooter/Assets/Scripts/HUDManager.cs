using System.Collections.Generic;
using UnityEngine;

public class HUDManager : MonoBehaviour
{
    public static HUDManager Instance;

    public PlayerHUD hudPrefab;
    public Transform container;
    public Color[] playerColors;
    public Sprite[] portraits;

    readonly Dictionary<Health, int> slots = new();
    readonly List<PlayerHUD> huds = new();

    void Awake() => Instance = this;

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void RegisterPlayer(Health player)
    {
        if (player == null || slots.ContainsKey(player)) return;
        int index = huds.FindIndex(hud => hud == null);
        if (index < 0) index = huds.Count;
        if (index >= NetworkGame.MaxPlayers) return;

        PlayerHUD hud = Instantiate(hudPrefab, container);
        Color color = index < playerColors.Length ? playerColors[index] : Color.white;
        Sprite portrait = index < portraits.Length ? portraits[index] : null;
        hud.Setup(player, color, portrait);
        if (player.TryGetComponent(out PlayerControl control)) control.SetColor(color);

        if (index == huds.Count) huds.Add(hud);
        else huds[index] = hud;
        slots[player] = index;
    }

    public void UnregisterPlayer(Health player)
    {
        if (!slots.TryGetValue(player, out int index)) return;
        slots.Remove(player);
        if (huds[index] != null) Destroy(huds[index].gameObject);
        huds[index] = null;
    }

    public void ClearAll()
    {
        foreach (var hud in huds)
            if (hud != null) Destroy(hud.gameObject);
        huds.Clear();
        slots.Clear();
    }
}
