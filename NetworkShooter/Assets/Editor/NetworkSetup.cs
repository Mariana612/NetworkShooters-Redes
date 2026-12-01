using System;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class NetworkSetup
{
    const string ScenePath = "Assets/Scenes/SampleScene.unity";

    [MenuItem("Tools/NetworkShooter/Configurar multijugador")]
    public static void Run()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath || scene.isDirty)
            throw new InvalidOperationException("Abra SampleScene y guarde cualquier cambio antes de configurar la red.");

        var player = PreparePrefab<NetworkPlayer>("Assets/Prefabs/Player.prefab");
        var bullet = PreparePrefab<NetworkBullet>("Assets/Prefabs/Bullet.prefab");
        var largo = PreparePrefab<NetworkPickup>("Assets/Prefabs/Largo.prefab");
        var incrementar = PreparePrefab<NetworkPickup>("Assets/Prefabs/Incrementar.prefab");
        var triple = PreparePrefab<NetworkPickup>("Assets/Prefabs/Triple.prefab");

        var existing = GameObject.Find("Player");
        if (existing != null) existing.SetActive(false);
        var oldSpawner = GameObject.Find("PowerUpSpawner")?.GetComponent<PowerUpSpawner>();
        if (oldSpawner != null) oldSpawner.enabled = false;

        var managerObject = GameObject.Find("NetworkManager") ?? new GameObject("NetworkManager");
        var transport = managerObject.GetComponent<UnityTransport>() ?? managerObject.AddComponent<UnityTransport>();
        var manager = managerObject.GetComponent<NetworkManager>() ?? managerObject.AddComponent<NetworkManager>();
        manager.NetworkConfig.NetworkTransport = transport;
        manager.NetworkConfig.PlayerPrefab = player.gameObject;
        manager.NetworkConfig.ConnectionApproval = true;

        var gameObject = GameObject.Find("NetworkGame") ?? new GameObject("NetworkGame");
        if (gameObject.GetComponent<NetworkObject>() == null) gameObject.AddComponent<NetworkObject>();
        var game = gameObject.GetComponent<NetworkGame>() ?? gameObject.AddComponent<NetworkGame>();
        game.manager = manager;
        game.playerPrefab = player;
        game.bulletPrefab = bullet;
        game.pickupPrefabs = new[] { largo, incrementar, triple };
        game.playerSpawns = new[] { GameObject.Find("Spawn1")?.transform,
            GameObject.Find("Spawn2")?.transform, GameObject.Find("Spawn3")?.transform };
        if (oldSpawner != null)
        {
            game.pickupSpawns = oldSpawner.spawnPoints;
            game.pickupInterval = oldSpawner.interval;
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        Debug.Log("NetworkShooter: escena y prefabs de red configurados.");
    }

    static NetworkObject PreparePrefab<T>(string path) where T : NetworkBehaviour
    {
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            GameObjectUtility.RemoveMonoBehavioursWithMissingScript(root);
            if (root.GetComponent<NetworkObject>() == null) root.AddComponent<NetworkObject>();
            if (root.GetComponent<NetworkTransform>() == null) root.AddComponent<NetworkTransform>();
            if (root.GetComponent<T>() == null) root.AddComponent<T>();
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        return AssetDatabase.LoadAssetAtPath<NetworkObject>(path);
    }
}
