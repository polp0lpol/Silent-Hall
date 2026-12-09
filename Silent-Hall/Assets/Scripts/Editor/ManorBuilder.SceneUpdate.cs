using System.Linq;
using System.Text;
using SilentHall.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SilentHall.EditorTools
{
    public static partial class ManorBuilder
    {
        [MenuItem("Silent Hall/Update Forest In Saved Scene")]
        static void UpdateForestMenu() => Debug.Log(UpdateForest());

        /// <summary>
        /// Re-applies everything that follows the forest path (terrain trough, trees, grass, path dressing, invisible
        /// walls, spawn) to the saved Game scene without a full rebuild, so the house, the furnishing, hand edits and the
        /// lighting bake stay as they are. The values come from the same functions the full build uses.
        /// </summary>
        public static string UpdateForest()
        {
            var sb = new StringBuilder();
            var scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
            ResetState();
            s_Path = SamplePath();
            s_Terrain = Object.FindFirstObjectByType<Terrain>();
            var data = s_Terrain.terrainData;

            // ground: the trough follows the shortened path, the cut-off part is plain forest floor again
            WriteHeights(data);
            // surface: forest floor, dirt path, avenue gravel, paving (the saved splat map was all lawn, see BuildTerrain)
            WriteSurface(data);

            // trees and grass with the prototypes already on the terrain
            var protos = data.treePrototypes;
            int Proto(string rel)
            {
                string n = System.IO.Path.GetFileNameWithoutExtension(rel);
                int i = System.Array.FindIndex(protos, p => p.prefab != null && p.prefab.name == n);
                if (i < 0) throw new System.Exception("Terrain has no tree prototype " + n);
                return i;
            }
            var firIdx = k_Firs.Select(Proto).ToList();
            var deadIdx = k_Dead.Select(Proto).ToList();
            int treesBefore = data.treeInstanceCount;
            PlaceTrees(data, firIdx, deadIdx);
            PaintGrassMaps(data);
            EditorUtility.SetDirty(data);
            sb.AppendLine($"terrain: heights, splat maps and grass rewritten, trees {treesBefore} -> {data.treeInstanceCount}");

            // props along the path and the invisible walls
            var forest = scene.GetRootGameObjects().First(g => g.name == "Forest").transform;
            foreach (var name in new[] { "ForestDressing", "Boundaries" })
            {
                var t = forest.Find(name);
                if (t == null) continue;
                sb.AppendLine($"{name}: removed {t.childCount}");
                Object.DestroyImmediate(t.gameObject);
            }
            DressForest(forest);
            BuildBoundaries(forest);
            sb.AppendLine($"ForestDressing: built {forest.Find("ForestDressing").childCount}, Boundaries: built {forest.Find("Boundaries").childCount}");

            // player and spawn point
            ComputeSpawn();
            var rot = Quaternion.LookRotation(SpawnForward, Vector3.up);
            var fps = Object.FindFirstObjectByType<FirstPersonController>(FindObjectsInactive.Include);
            var boot = Object.FindFirstObjectByType<GameBootstrap>(FindObjectsInactive.Include);
            sb.AppendLine($"spawn {boot.spawnPoint.position.ToString("F2")} yaw {boot.spawnPoint.eulerAngles.y:0.0} -> {SpawnPosition.ToString("F2")} yaw {rot.eulerAngles.y:0.0}");
            fps.transform.SetPositionAndRotation(SpawnPosition, rot);
            boot.spawnPoint.SetPositionAndRotation(SpawnPosition, rot);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            sb.AppendLine($"path samples {s_Path.Count}, length {PathLength():0.0} m, spawn to gate {ForestWalk} m");
            return sb.ToString();
        }

        [MenuItem("Silent Hall/Update Mansion Roof In Saved Scene")]
        static void UpdateRoofMenu() => Debug.Log(UpdateRoof());

        /// <summary>
        /// Puts the rebuilt roof covering (ManorBuilder.Roof) on the mansion of the saved Game scene, replacing an earlier
        /// one, without a full rebuild. Bake the lighting afterwards: the roof is lightmapped architecture.
        /// </summary>
        public static string UpdateRoof()
        {
            var scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
            ResetState();
            var manor = scene.GetRootGameObjects().First(g => g.name == "Manor").transform;
            if (manor.Find("Mansion") == null) throw new System.Exception("Manor/Mansion not found");
            var old = manor.Find("MansionRoof");
            bool replaced = old != null;
            if (replaced) Object.DestroyImmediate(old.gameObject);
            var roof = BuildManorRoof(manor);
            roof.transform.SetSiblingIndex(manor.Find("Mansion").GetSiblingIndex() + 1);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            var mesh = roof.GetComponent<MeshFilter>().sharedMesh;
            return $"{(replaced ? "replaced" : "added")} Manor/MansionRoof: {mesh.vertexCount} vertices, {mesh.triangles.Length / 3} triangles, bounds {roof.GetComponent<MeshRenderer>().bounds}";
        }
    }
}
