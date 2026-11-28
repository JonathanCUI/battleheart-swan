using System;
using System.Collections.Generic;
using System.Linq;
using Battleheart;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

public static class PlazaWalkAreaBaker
{
    const string Path = "Assets/DryStonePlaza/KnightOrders/PlazaWalking.asset";

    [MenuItem("Battleheart/刷新当前广场的角色道路")]
    static void Refresh()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var orders = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<KnightOrders>()).SingleOrDefault();
        if (!orders) throw new InvalidOperationException("当前场景里没有骑士指挥组件。");
        Bake(orders);
        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();
    }

    public static void Bake(KnightOrders orders)
    {
        var data = new SerializedObject(orders);
        var board = (Transform)data.FindProperty("board").objectReferenceValue;
        var sources = new List<NavMeshBuildSource>();
        var floors = new List<Collider>();
        foreach (var f in board.GetComponentsInChildren<MeshFilter>())
        {
            var name = f.name.Replace(" ", "");
            bool ground = f.name == "Demo 原地面" || name.Contains("_Stone_D_") || name.Contains("_Stone_C_") ||
                name.Contains("_Stairs_") || name.Contains("_Carpet_");
            if (!ground && (!name.StartsWith("ZMOBA_", StringComparison.Ordinal) || name.Contains("_Grass_"))) continue;
            if (!f.sharedMesh) continue;
            sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Mesh, sourceObject = f.sharedMesh,
                transform = board.worldToLocalMatrix * f.transform.localToWorldMatrix, area = ground ? 0 : 1 });
            var collider = f.GetComponent<MeshCollider>();
            if (!collider && !f.GetComponent<Collider>())
            {
                collider = Undo.AddComponent<MeshCollider>(f.gameObject);
                collider.sharedMesh = f.sharedMesh;
            }
            if (ground) floors.Add(f.GetComponent<Collider>());
        }
        // All combatants can move. Baking their spawn positions would imprison
        // the supporting heroes and leave permanent holes after they moved away.
        var options = NavMesh.GetSettingsByIndex(0);
        options.agentRadius = .44f;
        options.agentHeight = 1.85f;
        options.agentClimb = .32f;
        options.agentSlope = 43f;
        options.overrideVoxelSize = true;
        options.voxelSize = .085f;
        options.minRegionArea = 1f;
        var bounds = new Bounds(Vector3.zero, new Vector3(55, 18, 45));
        var nav = AssetDatabase.LoadAssetAtPath<NavMeshData>(Path);
        if (!nav)
        {
            nav = NavMeshBuilder.BuildNavMeshData(options, sources, bounds, Vector3.zero, Quaternion.identity);
            if (!nav) throw new InvalidOperationException("骑士道路生成失败。");
            AssetDatabase.CreateAsset(nav, Path);
        }
        else if (!NavMeshBuilder.UpdateNavMeshData(nav, options, sources, bounds))
            throw new InvalidOperationException("骑士道路更新失败。");
        EditorUtility.SetDirty(nav);
        data.FindProperty("paths").objectReferenceValue = nav;
        var field = data.FindProperty("walkable");
        field.arraySize = floors.Count;
        for (int i = 0; i < floors.Count; i++) field.GetArrayElementAtIndex(i).objectReferenceValue = floors[i];
        data.ApplyModifiedProperties();
    }
}
