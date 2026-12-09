using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace SilentHall.EditorTools
{
    /// <summary>What the Game scene asks the GPU to draw: terrain trees and details, realtime lights and shadow casters,
    /// the heaviest meshes. <c>-executeMethod SilentHall.EditorTools.RenderAudit.Run -shReport file</c></summary>
    public static class RenderAudit
    {
        static int Tris(Mesh m) => m == null ? 0 : Enumerable.Range(0, m.subMeshCount).Sum(i => (int)m.GetIndexCount(i)) / 3;

        static int PrefabTris(GameObject go, out bool lod)
        {
            lod = go.GetComponentInChildren<LODGroup>() != null;
            return go.GetComponentsInChildren<MeshFilter>(true).Sum(f => Tris(f.sharedMesh));
        }

        public static void Run() => BatchTasks.Guarded(() =>
        {
            EditorSceneManager.OpenScene(ManorBuilder.GameScenePath);
            var sb = new StringBuilder();
            foreach (var t in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
            {
                var d = t.terrainData;
                sb.AppendLine($"terrain {t.name} size {d.size} trees {d.treeInstanceCount} treeDistance {t.treeDistance} billboard {t.treeBillboardDistance} fullLOD {t.treeMaximumFullLODCount} detailDist {t.detailObjectDistance} density {t.detailObjectDensity} pixelError {t.heightmapPixelError} shadows {t.shadowCastingMode} instanced {t.drawInstanced}");
                var counts = d.treeInstances.GroupBy(i => i.prototypeIndex).ToDictionary(g => g.Key, g => g.Count());
                for (int i = 0; i < d.treePrototypes.Length; i++)
                {
                    var p = d.treePrototypes[i].prefab;
                    int tris = PrefabTris(p, out bool lod);
                    var mats = p.GetComponentsInChildren<Renderer>().SelectMany(r => r.sharedMaterials).Where(m => m != null).Select(m => m.shader.name + (m.renderQueue >= 2450 ? $"(q{m.renderQueue})" : "")).Distinct();
                    sb.AppendLine($"  tree {p.name}: {tris} tris, LODGroup {lod}, instances {(counts.TryGetValue(i, out var n) ? n : 0)}, shaders {string.Join(", ", mats)}");
                    var lg = p.GetComponentInChildren<LODGroup>();
                    if (lg != null)
                        foreach (var l in lg.GetLODs())
                            sb.AppendLine($"     LOD screen {l.screenRelativeTransitionHeight:0.###}: {l.renderers.Where(r => r != null).Sum(r => Tris(r.GetComponent<MeshFilter>()?.sharedMesh))} tris, shadows {string.Join("/", l.renderers.Where(r => r != null).Select(r => r.shadowCastingMode).Distinct())}");
                }
                for (int i = 0; i < d.detailPrototypes.Length; i++)
                {
                    var p = d.detailPrototypes[i];
                    sb.AppendLine($"  detail {(p.prototype != null ? p.prototype.name : p.prototypeTexture?.name)}: mesh {p.usePrototypeMesh} tris {(p.prototype != null ? PrefabTris(p.prototype, out _) : 2)} instanced {p.useInstancing} mode {p.renderMode} density {p.density}");
                }
            }
            var lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            sb.AppendLine($"lights: {lights.Length}");
            foreach (var g in lights.GroupBy(l => $"{l.type} {l.lightmapBakeType} shadows {l.shadows} {l.renderMode}"))
                sb.AppendLine($"  {g.Count()} x {g.Key}");
            foreach (var l in lights.Where(l => l.lightmapBakeType != LightmapBakeType.Baked))
                sb.AppendLine($"    {l.name} {l.type} {l.lightmapBakeType} range {l.range} shadows {l.shadows} at {l.transform.position:F1}");
            var rs = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            int casters = rs.Count(r => r.shadowCastingMode != ShadowCastingMode.Off);
            sb.AppendLine($"mesh renderers {rs.Length}, shadow casters {casters}, total tris {rs.Sum(r => Tris(r.GetComponent<MeshFilter>()?.sharedMesh))}");
            sb.AppendLine("heaviest renderers:");
            foreach (var r in rs.OrderByDescending(r => Tris(r.GetComponent<MeshFilter>()?.sharedMesh)).Take(40))
                sb.AppendLine($"  {Tris(r.GetComponent<MeshFilter>()?.sharedMesh),8} {r.name} (parent {r.transform.parent?.name}) shadows {r.shadowCastingMode} static {r.gameObject.isStatic} at {r.bounds.center:F1}");
            sb.AppendLine("by parent group (top level):");
            foreach (var g in rs.GroupBy(r => r.transform.root.name + "/" + (r.transform.parent != null && r.transform.parent.parent != null ? r.transform.root.GetChild(0) == null ? "" : TopChild(r.transform) : "")).OrderByDescending(g => g.Sum(r => Tris(r.GetComponent<MeshFilter>()?.sharedMesh))).Take(25))
                sb.AppendLine($"  {g.Sum(r => Tris(r.GetComponent<MeshFilter>()?.sharedMesh)),9} tris {g.Count(),5} renderers {g.Count(r => r.shadowCastingMode != ShadowCastingMode.Off),5} casters  {g.Key}");
            var lodGroups = Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None);
            sb.AppendLine($"LOD groups {lodGroups.Length}; reflection probes {Object.FindObjectsByType<ReflectionProbe>(FindObjectsSortMode.None).Count(p => p.mode == ReflectionProbeMode.Realtime)} realtime");
            sb.AppendLine($"cameras: {string.Join(", ", Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(c => $"{c.name} enabled {c.enabled}"))}");
            return sb.ToString();
        });

        static string TopChild(Transform t)
        {
            while (t.parent != null && t.parent.parent != null) t = t.parent;
            return t.name;
        }
    }
}
