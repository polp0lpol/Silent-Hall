using System.Collections.Generic;
using System.Linq;
using SilentHall.Gameplay;
using UnityEditor;
using UnityEngine;

namespace SilentHall.EditorTools
{
    public static partial class ManorBuilder
    {
        // ---------------------------------------------------------------- world layout
        const float TerrainSize = 300f, TerrainHeight = 40f, TerrainX0 = -150f, TerrainZ0 = -90f, TerrainY0 = -12f;
        const float GardenX = 45f, GardenZ0 = -31f, GardenZ1 = 42f;   // fenced grounds
        const float PathHalfWidth = 1.15f;

        static readonly Vector2[] k_PathControl =
        {
            new Vector2(15f, 152f), new Vector2(10f, 140f), new Vector2(0f, 128f), new Vector2(-9f, 116f), new Vector2(-11f, 103f),
            new Vector2(-4f, 90f), new Vector2(7f, 79f), new Vector2(10f, 66f), new Vector2(5f, 54f), new Vector2(0.4f, 47f),
            new Vector2(0f, 43.5f), new Vector2(0f, 41f)
        };

        /// <summary>
        /// Walkable forest path in front of the gate, measured along the path from the spawn to the fence line. The curve
        /// above is 127.5 m long from its first sample; only its last part is used, so the walk is half as long and the
        /// spawn sits in the bend south-east of (-11, 103). Everything that follows the path (terrain trough, dirt, grass,
        /// trees, dressing, invisible walls, probes, spawn) is built from the shortened samples.
        /// </summary>
        public const float ForestWalk = 64f;

        static List<Vector2> s_Path;          // sampled every ~1 m; [0] is just behind the spawn, [1] the spawn
        public static Vector3 SpawnPosition, SpawnForward;

        static List<Vector2> SamplePath()
        {
            var pts = SampleFullPath();
            int gate = pts.FindIndex(p => p.y <= GardenZ1);
            int start = gate;
            float walk = 0f;
            while (start > 1 && walk < ForestWalk)
            {
                walk += Vector2.Distance(pts[start - 1], pts[start]);
                start--;
            }
            // one sample behind the spawn closes the path (cap wall, spawn direction)
            return pts.GetRange(start - 1, pts.Count - start + 1);
        }

        static List<Vector2> SampleFullPath()
        {
            var pts = new List<Vector2>();
            var c = k_PathControl;
            for (int i = 0; i < c.Length - 1; i++)
            {
                var p0 = c[Mathf.Max(0, i - 1)];
                var p1 = c[i];
                var p2 = c[i + 1];
                var p3 = c[Mathf.Min(c.Length - 1, i + 2)];
                int steps = Mathf.CeilToInt(Vector2.Distance(p1, p2));
                for (int s = 0; s < steps; s++)
                {
                    float t = s / (float)steps;
                    float t2 = t * t, t3 = t2 * t;
                    pts.Add(0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3));
                }
            }
            pts.Add(c[c.Length - 1]);
            return pts;
        }

        static float PathDistance(float x, float z, out int nearest) => PolylineDistance(s_Path, x, z, out nearest);

        static float PolylineDistance(List<Vector2> line, float x, float z, out int nearest)
        {
            float best = float.MaxValue;
            nearest = 0;
            var p = new Vector2(x, z);
            for (int i = 0; i < line.Count - 1; i++)
            {
                var a = line[i];
                var b = line[i + 1];
                var ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-5f, ab.sqrMagnitude));
                float d = (a + ab * t - p).sqrMagnitude;
                if (d < best) { best = d; nearest = i; }
            }
            return Mathf.Sqrt(best);
        }

        static bool InGarden(float x, float z, float margin = 0f) =>
            Mathf.Abs(x) < GardenX + margin && z > GardenZ0 - margin && z < GardenZ1 + margin;

        static float GardenDistance(float x, float z)
        {
            float dx = Mathf.Max(0f, Mathf.Abs(x) - GardenX);
            float dz = Mathf.Max(0f, Mathf.Max(GardenZ0 - z, z - GardenZ1));
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        static float ForestNoise(float x, float z) =>
            (Mathf.PerlinNoise(x * 0.021f + 13.1f, z * 0.021f + 7.7f) - 0.5f) * 4.2f +
            (Mathf.PerlinNoise(x * 0.083f + 3.3f, z * 0.083f + 1.9f) - 0.5f) * 0.9f;

        /// <summary>World height of the ground (before the path trough).</summary>
        static float BaseHeight(float x, float z)
        {
            float g = GardenDistance(x, z);
            float blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((g - 2f) / 16f));
            float h = ForestNoise(x, z) * blend;
            // gentle rise towards the far edges hides the horizon
            float edge = Mathf.Max(Mathf.Abs(x) - 95f, z - 175f, (TerrainZ0 + 20f) - z);
            if (edge > 0) h += edge * edge * 0.012f;
            return h;
        }

        static float GroundHeight(float x, float z)
        {
            if (s_Path == null) return BaseHeight(x, z);
            float d = PathDistance(x, z, out int i);
            if (d > 5.5f || InGarden(x, z, -0.5f)) return BaseHeight(x, z);
            // the path cross-section is flat: take the height at the path centre, then blend outwards
            var c = s_Path[i];
            float hc = BaseHeight(c.x, c.y) - 0.08f;
            float w = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((d - PathHalfWidth) / 4.2f));
            return Mathf.Lerp(hc, BaseHeight(x, z), w);
        }

        // ---------------------------------------------------------------- terrain

        static Terrain s_Terrain;

        static TerrainLayer Layer(string id, float tile, float smooth = 0.1f, Color? tint = null)
        {
            EnsureDir("Assets/Materials/Terrain");
            string path = $"Assets/Materials/Terrain/{id}.terrainlayer";
            var l = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (l == null)
            {
                l = new TerrainLayer();
                AssetDatabase.CreateAsset(l, path);
            }
            l.diffuseTexture = T(Acg(id, "Color"));
            l.normalMapTexture = T(Acg(id, "NormalGL"));
            l.normalScale = 1f;
            l.tileSize = new Vector2(tile, tile);
            l.smoothness = smooth;
            l.metallic = 0f;
            l.diffuseRemapMax = (Vector4)(tint ?? Color.white);
            EditorUtility.SetDirty(l);
            return l;
        }

        static GameObject BuildTerrain(Transform parent)
        {
            var data = new TerrainData();
            data.heightmapResolution = 257;
            data.size = new Vector3(TerrainSize, TerrainHeight, TerrainSize);
            WriteHeights(data);

            // 0 lawn, 1 forest floor, 2 dirt path, 3 gravel, 4 paving, 5 leaf litter
            var layers = new[]
            {
                Layer("Grass004", 2.6f, 0.05f), Layer("Ground037", 3.5f, 0.08f), Layer("Ground023", 2.2f, 0.12f),
                Layer("Gravel023", 1.6f, 0.1f), Layer("PavingStones046", 2.2f, 0.18f), Layer("Ground078", 3f, 0.08f)
            };
            data.terrainLayers = layers;
            data.alphamapResolution = 512;

            EnsureDir("Assets/Scenes/Game");
            string dpath = "Assets/Scenes/Game/GameTerrain.asset";
            var old = AssetDatabase.LoadAssetAtPath<TerrainData>(dpath);
            if (old != null) AssetDatabase.DeleteAsset(dpath);
            AssetDatabase.CreateAsset(data, dpath);
            // after CreateAsset: it resets the splat maps of a new TerrainData to the first layer, so weights written
            // before it were lost (the whole terrain was saved as lawn)
            WriteSurface(data);

            var go = Terrain.CreateTerrainGameObject(data);
            go.name = "Terrain";
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(TerrainX0, TerrainY0, TerrainZ0);
            var t = go.GetComponent<Terrain>();
            t.heightmapPixelError = 4f;
            t.basemapDistance = 60f;
            t.drawInstanced = true;
            t.treeDistance = 125f;
            t.treeBillboardDistance = 60f;
            t.treeCrossFadeLength = 8f;
            t.treeMaximumFullLODCount = 60;
            t.detailObjectDistance = 42f;
            t.detailObjectDensity = 1f;
            t.bakeLightProbesForTrees = true;
            t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic);
            var so = new SerializedObject(t);
            var sp = so.FindProperty("m_ScaleInLightmap");
            if (sp != null) { sp.floatValue = 0.08f; so.ApplyModifiedPropertiesWithoutUndo(); }
            s_Terrain = t;
            return go;
        }

        /// <summary>Heightmap from GroundHeight (forest noise, flat path trough along s_Path, level grounds).</summary>
        static void WriteHeights(TerrainData data)
        {
            int res = data.heightmapResolution;
            var hts = new float[res, res];
            for (int j = 0; j < res; j++)
            for (int i = 0; i < res; i++)
            {
                float x = TerrainX0 + i / (float)(res - 1) * TerrainSize;
                float z = TerrainZ0 + j / (float)(res - 1) * TerrainSize;
                hts[j, i] = Mathf.Clamp01((GroundHeight(x, z) - TerrainY0) / TerrainHeight);
            }
            data.SetHeights(0, 0, hts);
        }

        /// <summary>Splat weights of the terrain layers from SurfaceWeights.</summary>
        static void WriteSurface(TerrainData data)
        {
            int ar = data.alphamapResolution, n = data.alphamapLayers;
            var al = new float[ar, ar, n];
            for (int j = 0; j < ar; j++)
            for (int i = 0; i < ar; i++)
            {
                float x = TerrainX0 + (i + 0.5f) / ar * TerrainSize;
                float z = TerrainZ0 + (j + 0.5f) / ar * TerrainSize;
                var w = SurfaceWeights(x, z);
                for (int k = 0; k < n; k++) al[j, i, k] = w[k];
            }
            data.SetAlphamaps(0, 0, al);
        }

        static float[] SurfaceWeights(float x, float z)
        {
            var w = new float[6];
            float n = Mathf.PerlinNoise(x * 0.09f + 4f, z * 0.09f + 9f);
            float n2 = Mathf.PerlinNoise(x * 0.31f + 1f, z * 0.31f + 2f);
            if (InGarden(x, z))
            {
                // neglected lawn with worn patches
                w[0] = 1f;
                w[5] = Mathf.Clamp01((n - 0.55f) * 3f) * 0.8f;
                w[1] = Mathf.Clamp01((n2 - 0.7f) * 3f) * 0.5f;
                float gravel = GardenGravel(x, z);
                float paving = (Mathf.Abs(x) < 6.2f && z > 6.6f && z < 9.6f) ? 1f : 0f;
                // paving at the house plinth and porch area
                if (z > -7.6f && z < 7f && Mathf.Abs(x) < 15.6f) paving = Mathf.Max(paving, 0f);
                if (gravel > 0f)
                {
                    for (int k = 0; k < 6; k++) w[k] *= 1f - gravel;
                    w[3] += gravel;
                    w[5] += gravel * 0.15f * n2;
                }
                if (paving > 0f)
                {
                    for (int k = 0; k < 6; k++) w[k] *= 1f - paving;
                    w[4] += paving;
                }
                // bare soil around the house walls and in the flower beds
                float bed = FlowerBed(x, z);
                if (bed > 0f)
                {
                    for (int k = 0; k < 6; k++) w[k] *= 1f - bed * 0.8f;
                    w[5] += bed * 0.5f;
                    w[1] += bed * 0.3f;
                }
            }
            else
            {
                // mossy forest floor with stony patches; the patches are kept off the path so its edge reads clearly
                float d = s_Path != null ? PathDistance(x, z, out _) : 99f;
                w[1] = 1f;
                w[5] = Mathf.Clamp01((n - 0.45f) * 2.5f) * Mathf.Clamp01((d - 3f) / 3f);
                // the trodden path: stony earth and gravel in the middle, leafy dirt along the edges. The gravel share grows
                // over the last 9 m before the fence, so the path runs into the gravel avenue at the gate without a seam.
                float core = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((d - PathHalfWidth + 0.35f) / 0.9f));
                float edge = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((d - PathHalfWidth - 0.35f) / 1.0f));
                if (edge > 0f)
                {
                    float gate = Mathf.Clamp01(1f - (z - GardenZ1) / 9f);
                    float gravel = Mathf.Lerp(0.55f + 0.25f * n2, 1f, gate * gate);
                    for (int k = 0; k < 6; k++) w[k] *= 1f - edge;
                    w[2] += edge - core;
                    w[5] += core * (1f - gravel);
                    w[3] += core * gravel;
                }
            }
            float sum = w.Sum();
            for (int k = 0; k < 6; k++) w[k] /= Mathf.Max(1e-4f, sum);
            return w;
        }

        /// <summary>Gravel avenue from the gate to the porch, a walk along the facade and around the house.</summary>
        static float GardenGravel(float x, float z)
        {
            float g = 0f;
            float ax = Mathf.Abs(x);
            // avenue
            if (ax < 2.4f && z > 9f && z < GardenZ1 + 0.5f) g = Mathf.Max(g, Edge(2.4f - ax));
            // walk along the facade
            if (z > 9.6f && z < 12f && ax < 22.6f) g = Mathf.Max(g, Mathf.Min(Edge(z - 9.6f), Edge(12f - z), Edge(22.6f - ax)));
            // side walks
            if (ax > 20.2f && ax < 22.6f && z > -17.5f && z < 12f) g = Mathf.Max(g, Mathf.Min(Edge(ax - 20.2f), Edge(22.6f - ax)));
            // back walk
            if (z > -17.5f && z < -15.2f && ax < 22.6f) g = Mathf.Max(g, Mathf.Min(Edge(z + 17.5f), Edge(-15.2f - z)));
            return g;
        }

        static float Edge(float d) => Mathf.Clamp01(d / 0.45f);

        static float FlowerBed(float x, float z)
        {
            float ax = Mathf.Abs(x);
            // beds along the facade (between house and walk) and along the avenue
            if (z > 1.6f && z < 9.2f && ax > 6.6f && ax < 17f) return 1f;
            if (ax > 3.0f && ax < 4.4f && z > 13f && z < 40f) return 0.8f;
            return 0f;
        }

        // ---------------------------------------------------------------- vegetation

        static readonly string[] k_Firs =
        {
            "Sketchfab/FirTrees/FirTree1.fbx", "Sketchfab/FirTrees/FirTree2.fbx", "Sketchfab/FirTrees/FirTree3.fbx",
            "Sketchfab/FirTrees/FirTree6.fbx", "Sketchfab/FirTrees/FirTree4.fbx", "Sketchfab/FirTrees/FirTree5.fbx"
        };
        static readonly string[] k_Dead =
        {
            "Sketchfab/DeadFirs/DeadFir1.fbx", "Sketchfab/DeadFirs/DeadFir2.fbx", "Sketchfab/DeadFirs/DeadFir3.fbx", "Sketchfab/DeadFirs/DeadFir4.fbx"
        };

        /// <summary>Prefab of a tree model with a trunk collider (terrain tree colliders come from the prefab).</summary>
        static GameObject TreePrefab(string rel, float trunkRadius)
        {
            EnsureDir("Assets/Prefabs/Trees");
            string name = System.IO.Path.GetFileNameWithoutExtension(rel);
            string path = "Assets/Prefabs/Trees/" + name + ".prefab";
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(Prefab(rel));
            var b = LocalBounds(rel);
            var cap = inst.AddComponent<CapsuleCollider>();
            cap.radius = trunkRadius;
            cap.height = Mathf.Min(6f, b.size.y);
            cap.center = new Vector3(0f, cap.height * 0.5f, 0f);
            foreach (var r in inst.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            var prefab = PrefabUtility.SaveAsPrefabAsset(inst, path);
            Object.DestroyImmediate(inst);
            return prefab;
        }

        static void PlantForest(Transform parent)
        {
            var protos = new List<TreePrototype>();
            var firIdx = new List<int>();
            var deadIdx = new List<int>();
            foreach (var f in k_Firs)
            {
                firIdx.Add(protos.Count);
                protos.Add(new TreePrototype { prefab = TreePrefab(f, 0.28f), bendFactor = 0f });
            }
            foreach (var f in k_Dead)
            {
                deadIdx.Add(protos.Count);
                protos.Add(new TreePrototype { prefab = TreePrefab(f, 0.25f), bendFactor = 0f });
            }
            var data = s_Terrain.terrainData;
            data.treePrototypes = protos.ToArray();
            PlaceTrees(data, firIdx, deadIdx);
        }

        /// <summary>Tree instances around the path and the grounds (the prototypes must already be on the terrain).</summary>
        static void PlaceTrees(TerrainData data, List<int> firIdx, List<int> deadIdx)
        {
            var trees = new List<TreeInstance>();
            var rng = new System.Random(77);
            float R() => (float)rng.NextDouble();
            // density follows the whole curve, so the forest behind the spawn (where the curve continues) stays as thick
            // as along the walk and closes the view; only the walkable part is kept clear
            var curve = SampleFullPath();

            for (float z = TerrainZ0 + 4f; z < TerrainZ0 + TerrainSize - 4f; z += 2.6f)
            for (float x = TerrainX0 + 4f; x < TerrainX0 + TerrainSize - 4f; x += 2.6f)
            {
                float px = x + (R() - 0.5f) * 2.4f, pz = z + (R() - 0.5f) * 2.4f;
                if (InGarden(px, pz, 3.5f)) continue;
                float dp = PathDistance(px, pz, out _);
                float dg = GardenDistance(px, pz);
                float near = Mathf.Min(PolylineDistance(curve, px, pz, out _), dg);
                if (dp < 3.4f) continue;
                // spawn clearing and fog-hidden far forest are sparser
                float density = near < 14f ? 0.62f : near < 30f ? 0.4f : near < 60f ? 0.2f : 0.07f;
                density *= Mathf.Lerp(0.55f, 1.25f, Mathf.PerlinNoise(px * 0.05f, pz * 0.05f));
                if (R() > density) continue;
                bool dead = R() < (near < 20f ? 0.16f : 0.08f);
                int proto = dead ? deadIdx[rng.Next(deadIdx.Count)] : firIdx[rng.Next(near < 10f ? firIdx.Count : 4)];
                float s = dead ? Mathf.Lerp(0.85f, 1.25f, R()) : Mathf.Lerp(0.95f, 1.55f, R());
                trees.Add(new TreeInstance
                {
                    prototypeIndex = proto,
                    position = new Vector3((px - TerrainX0) / TerrainSize, 0f, (pz - TerrainZ0) / TerrainSize),
                    widthScale = s * Mathf.Lerp(0.9f, 1.1f, R()),
                    heightScale = s,
                    rotation = R() * Mathf.PI * 2f,
                    color = Color.Lerp(new Color(0.78f, 0.8f, 0.78f), Color.white, R()),
                    lightmapColor = Color.white
                });
            }
            KeepCanopiesOffPath(data, trees);
            data.SetTreeInstances(trees.ToArray(), true);
            Debug.Log($"[ManorBuilder] terrain trees: {trees.Count}");
        }

        const float ForestCorridorHalfWidth = 4.4f;

        static float CanopyRadius(string path)
        {
            var bounds = LocalBounds(path);
            float x = Mathf.Max(Mathf.Abs(bounds.min.x), Mathf.Abs(bounds.max.x));
            float z = Mathf.Max(Mathf.Abs(bounds.min.z), Mathf.Abs(bounds.max.z));
            return new Vector2(x, z).magnitude;
        }

        static void KeepCanopiesOffPath(TerrainData data, List<TreeInstance> trees)
        {
            var radii = data.treePrototypes.Select(p => CanopyRadius(AssetDatabase.GetAssetPath(p.prefab))).ToArray();
            trees.RemoveAll(tree =>
            {
                var p = tree.position;
                float distance = PathDistance(TerrainX0 + p.x * TerrainSize, TerrainZ0 + p.z * TerrainSize, out _);
                return distance < ForestCorridorHalfWidth + radii[tree.prototypeIndex] * tree.widthScale;
            });
        }

        static void PaintGrass()
        {
            string[] grass =
            {
                "Sketchfab/GrassPack/GrassFresh.fbx", "Sketchfab/GrassPack/GrassAged.fbx", "Sketchfab/GrassPack/GrassDry.fbx",
                "Sketchfab/GrassPack/GrassTallLow.fbx", "Sketchfab/GrassPack/GrassTallHigh.fbx"
            };
            var data = s_Terrain.terrainData;
            var protos = grass.Select(g => new DetailPrototype
            {
                prototype = Prefab(g),
                usePrototypeMesh = true,
                renderMode = DetailRenderMode.VertexLit,
                useInstancing = true,
                minWidth = 0.8f, maxWidth = 1.4f, minHeight = 0.8f, maxHeight = 1.5f,
                noiseSpread = 0.3f,
                healthyColor = Color.white, dryColor = new Color(0.85f, 0.82f, 0.7f),
            }).ToArray();
            data.detailPrototypes = protos;
            data.SetDetailResolution(512, 32);
            PaintGrassMaps(data);
        }

        /// <summary>Density maps of the five grass layers set up by PaintGrass.</summary>
        static void PaintGrassMaps(TerrainData data)
        {
            int layers = data.detailPrototypes.Length;
            int res = data.detailResolution;
            var maps = new int[layers][,];
            for (int k = 0; k < layers; k++) maps[k] = new int[res, res];
            var rng = new System.Random(5);
            for (int j = 0; j < res; j++)
            for (int i = 0; i < res; i++)
            {
                float x = TerrainX0 + (i + 0.5f) / res * TerrainSize;
                float z = TerrainZ0 + (j + 0.5f) / res * TerrainSize;
                // skip far forest (fogged) and the house
                if (Mathf.Abs(x) < 15.5f && z > -7.8f && z < 9.7f) continue;
                float n = Mathf.PerlinNoise(x * 0.12f + 2f, z * 0.12f + 5f);
                if (InGarden(x, z))
                {
                    if (GardenGravel(x, z) > 0.05f) continue;
                    float bed = FlowerBed(x, z);
                    maps[0][j, i] = n > 0.35f ? 2 : 1;
                    maps[1][j, i] = n > 0.55f ? 2 : 0;
                    maps[3][j, i] = (n > 0.62f || bed > 0f) ? 1 : 0;
                    maps[4][j, i] = (bed > 0f && rng.NextDouble() < 0.35) ? 1 : 0;
                    // longer grass along the fence
                    if (Mathf.Abs(x) > GardenX - 3f || z > GardenZ1 - 2.5f || z < GardenZ0 + 3f) maps[4][j, i] = rng.NextDouble() < 0.45 ? 1 : 0;
                }
                else
                {
                    float dp = s_Path != null ? PathDistance(x, z, out _) : 99f;
                    if (dp > 22f && GardenDistance(x, z) > 16f) continue;
                    // the trodden part of the path stays clear, short and patchy grass frames its edges
                    if (dp < PathHalfWidth + 0.1f) continue;
                    if (dp < PathHalfWidth + 0.8f) { maps[1][j, i] = n > 0.5f ? 1 : 0; maps[3][j, i] = n > 0.55f ? 1 : 0; continue; }
                    maps[2][j, i] = n > 0.45f ? 1 : 0;
                    maps[1][j, i] = n > 0.65f ? 1 : 0;
                    maps[3][j, i] = n > 0.72f ? 1 : 0;
                }
            }
            for (int k = 0; k < layers; k++) data.SetDetailLayer(0, 0, k, maps[k]);
        }

        // ---------------------------------------------------------------- forest path dressing & boundaries

        static float H(float x, float z) => s_Terrain != null ? s_Terrain.SampleHeight(new Vector3(x, 0f, z)) + s_Terrain.transform.position.y : GroundHeight(x, z);

        static GameObject Ground(string rel, Transform parent, float x, float z, float yaw, float scale, StaticKind kind = StaticKind.Prop, float sink = 0.05f)
        {
            var b = LocalBounds(rel);
            var go = Spawn(rel, parent, new Vector3(x, H(x, z) - sink - b.min.y * scale, z), yaw, Vector3.one * scale);
            MakeStatic(go, kind);
            return go;
        }

        static void DressForest(Transform parent)
        {
            var g = Group("ForestDressing", parent).transform;
            var rng = new System.Random(21);
            float R() => (float)rng.NextDouble();
            // walk the path and drop props on both sides
            for (int i = 6; i < s_Path.Count - 8; i += 3)
            {
                var a = s_Path[i];
                var b = s_Path[Mathf.Min(s_Path.Count - 1, i + 1)];
                var dir = (b - a).normalized;
                var side = new Vector2(dir.y, -dir.x);
                foreach (int sgn in new[] { -1, 1 })
                {
                    float roll = R();
                    float off = Mathf.Lerp(2.0f, 3.6f, R());
                    var p = a + side * sgn * off;
                    if (InGarden(p.x, p.y, 2f)) continue;
                    float yaw = R() * 360f;
                    if (roll < 0.30f) Ground(Ph("fern_02"), g, p.x, p.y, yaw, Mathf.Lerp(0.6f, 1.0f, R()), StaticKind.Vegetation, 0.02f);
                    else if (roll < 0.38f) Ground(Ph("dry_branches_medium_01"), g, p.x, p.y, yaw, Mathf.Lerp(0.8f, 1.2f, R()), StaticKind.SmallProp, 0.03f);
                    else if (roll < 0.43f) { var o = Ground(Ph("tree_stump_01"), g, p.x + side.x * sgn, p.y + side.y * sgn, yaw, Mathf.Lerp(0.7f, 1f, R()), StaticKind.Prop, 0.08f); FitBox(o, 0.8f); }
                    else if (roll < 0.48f) { var o = Ground(Ph("boulder_01"), g, p.x + side.x * sgn * 1.2f, p.y + side.y * sgn * 1.2f, yaw, Mathf.Lerp(0.5f, 0.9f, R()), StaticKind.Prop, 0.25f); FitBox(o, 0.8f); }
                    else if (roll < 0.53f)
                    {
                        var q = p + side * sgn * 1.5f;
                        var o = Ground("Sketchfab/MossyLog/MossyLog.fbx", g, q.x, q.y, Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg + 90f + Mathf.Lerp(-25f, 25f, R()), Mathf.Lerp(0.9f, 1.3f, R()), StaticKind.Prop, 0.12f);
                        FitBox(o, 0.85f);
                    }
                    else if (roll < 0.57f)
                    {
                        var q = p + side * sgn * 2.2f;
                        var o = Ground(Ph("dead_tree_trunk"), g, q.x, q.y, Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg + 90f + Mathf.Lerp(-30f, 30f, R()), Mathf.Lerp(0.9f, 1.3f, R()), StaticKind.Prop, 0.08f);
                    }
                }
            }
            // a few large mossy rock sets well off the path and some dead firs as landmarks (only those along the walk)
            var rocks = new[] { (new Vector2(-17f, 120f), 30f), (new Vector2(14f, 96f), 200f), (new Vector2(-14f, 72f), 120f), (new Vector2(20f, 140f), 80f) };
            foreach (var (p, yaw) in rocks)
            {
                bool set1 = R() > 0.5f;
                if (PathDistance(p.x, p.y, out _) > 18f) continue;
                var o = Ground(Ph(set1 ? "rock_moss_set_01" : "rock_moss_set_02"), g, p.x, p.y, yaw, 0.9f, StaticKind.Prop, 0.35f);
            }
            var deadMarks = new[] { new Vector2(-5.2f, 131f), new Vector2(-13.5f, 109f), new Vector2(3.8f, 85f), new Vector2(13.6f, 70f), new Vector2(-4.5f, 57f) };
            int k = 0;
            foreach (var p in deadMarks)
            {
                float dm = PathDistance(p.x, p.y, out _);
                if (dm < 3.6f || dm > 18f) continue;
                string model = k_Dead[k++ % k_Dead.Length];
                float yaw = R() * 360f, scale = Mathf.Lerp(1.0f, 1.3f, R());
                if (dm < ForestCorridorHalfWidth + CanopyRadius(model) * scale) continue;
                var o = Ground(model, g, p.x, p.y, yaw, scale, StaticKind.Vegetation, 0.1f);
                var cap = o.AddComponent<CapsuleCollider>();
                cap.radius = 0.3f;
                cap.height = 6f;
                cap.center = new Vector3(0, 3f, 0);
            }
        }

        /// <summary>Invisible walls along the forest path corridor (jump-proof) and around the grounds.</summary>
        static void BuildBoundaries(Transform parent)
        {
            var g = Group("Boundaries", parent).transform;
            const float off = ForestCorridorHalfWidth, height = 14f, capBack = 2.5f;
            var s0 = s_Path[0];
            var d0 = (s0 - s_Path[3]).normalized;      // backwards from the spawn
            var sd = new Vector2(d0.y, -d0.x);
            foreach (int sgn in new[] { -1, 1 })
            {
                var pts = new List<Vector2>();
                // the side walls start at the cap line behind the spawn, so there is no gap at the corners
                pts.Add(s0 + d0 * capBack - sd * sgn * off);
                for (int i = 0; i < s_Path.Count; i += 2)
                {
                    var a = s_Path[Mathf.Max(0, i - 1)];
                    var b = s_Path[Mathf.Min(s_Path.Count - 1, i + 1)];
                    var dir = (b - a).normalized;
                    var side = new Vector2(dir.y, -dir.x);
                    var p = s_Path[i] + side * sgn * off;
                    if (p.y < GardenZ1 + 0.3f) break;
                    pts.Add(p);
                }
                // close onto the fence line
                var last = pts[pts.Count - 1];
                pts.Add(new Vector2(last.x, GardenZ1 + 0.2f));
                for (int i = 0; i < pts.Count - 1; i++) WallSegment(g, pts[i], pts[i + 1], height);
            }
            // cap behind the spawn point: the cut-off forest behind it is not reachable
            WallSegment(g, s0 + d0 * capBack - sd * (off + 0.5f), s0 + d0 * capBack + sd * (off + 0.5f), height);

            // grounds: front fence line (gap at the gate), sides and back
            float zf = GardenZ1 + 0.15f;
            WallSegment(g, new Vector2(-GardenX - 0.5f, zf), new Vector2(-1.55f, zf), 6f);
            WallSegment(g, new Vector2(1.55f, zf), new Vector2(GardenX + 0.5f, zf), 6f);
            WallSegment(g, new Vector2(GardenX, zf), new Vector2(GardenX, GardenZ0), 6f);
            WallSegment(g, new Vector2(-GardenX, zf), new Vector2(-GardenX, GardenZ0), 6f);
            WallSegment(g, new Vector2(-GardenX - 0.5f, GardenZ0), new Vector2(GardenX + 0.5f, GardenZ0), 6f);
        }

        static void WallSegment(Transform parent, Vector2 a, Vector2 b, float height)
        {
            var d = b - a;
            float len = d.magnitude;
            if (len < 0.05f) return;
            var mid = (a + b) * 0.5f;
            float y = Mathf.Min(H(a.x, a.y), H(b.x, b.y), H(mid.x, mid.y)) - 2f;
            float yaw = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
            Box(parent, "InvisibleWall", new Vector3(mid.x, y + height * 0.5f, mid.y), new Vector3(0.5f, height, len + 0.6f), yaw);
        }

        // ---------------------------------------------------------------- grounds of the manor

        static Light s_NoteLantern;

        static void BuildGrounds(Transform parent, Transform interactables, Transform lights)
        {
            var g = Group("Grounds", parent).transform;

            // ---- fence and gate
            var fence = Group("IronFence", g).transform;
            float zf = GardenZ1;
            FenceRun(fence, new Vector2(1.5f, zf), new Vector2(GardenX, zf));
            FenceRun(fence, new Vector2(-1.5f, zf), new Vector2(-GardenX, zf));
            FenceRun(fence, new Vector2(GardenX, zf - 0.6f), new Vector2(GardenX, 18f));
            FenceRun(fence, new Vector2(-GardenX, zf - 0.6f), new Vector2(-GardenX, 18f));
            var gate = Spawn(Ph("large_iron_gate"), g, new Vector3(0f, H(0f, zf), zf), 0f, Vector3.one, "IronGate");
            MakeStatic(gate, StaticKind.Prop);
            foreach (Transform c in gate.transform)
            {
                if (c.name.StartsWith("GateDoorL")) c.localRotation = Quaternion.Euler(0f, -78f, 0f);
                if (c.name.StartsWith("GateDoorR")) c.localRotation = Quaternion.Euler(0f, 64f, 0f);
            }
            // leaf colliders
            foreach (var (nm, yaw, hx) in new[] { ("GateDoorL_LOD0", -78f, 1.434f), ("GateDoorR_LOD0", 64f, -1.434f) })
            {
                var leaf = gate.transform.Find(nm);
                if (leaf == null) continue;
                var dirv = Quaternion.Euler(0f, yaw, 0f) * new Vector3(-Mathf.Sign(hx), 0f, 0f);
                var c = gate.transform.position + new Vector3(hx, 0f, 0f) + dirv * 0.72f + Vector3.up * 1.45f;
                Box(g, "GateLeafCollider", c, new Vector3(1.45f, 2.9f, 0.12f), Mathf.Atan2(dirv.x, dirv.z) * Mathf.Rad2Deg + 90f);
            }

            // ---- avenue lamps
            foreach (float z in new[] { 14f, 22.5f, 31f, 39f })
            foreach (int sgn in new[] { -1, 1 })
            {
                float x = sgn * 3.05f;
                var lamp = Ground(Ph("street_lamp_01"), g, x, z, sgn > 0 ? 270f : 90f, 1f, StaticKind.Prop, 0.02f);
                var cap = lamp.AddComponent<CapsuleCollider>();
                cap.radius = 0.15f; cap.height = 3.6f; cap.center = new Vector3(0, 1.8f, 0);
                var lp = lamp.transform.position + Vector3.up * 3.55f;
                var l = PointLight("AvenueLamp_Light", lp, 11f, 1.05f, new Color(1f, 0.72f, 0.45f), LightmapBakeType.Baked, true, lights);
                l.shadowRadius = 0.08f;
            }
            // porch lamps beside the entrance
            foreach (int sgn in new[] { -1, 1 })
            {
                var lamp = Spawn("Sketchfab/WallGasLamp/WallGasLamp.fbx", g, new Vector3(sgn * 1.75f, GroundY + 2.35f, ZFrontProj + 0.02f), 0f, Vector3.one * 1.15f, "PorchLamp");
                MakeStatic(lamp, StaticKind.SmallProp);
                PointLight("PorchLamp_Light", lamp.transform.position + Vector3.forward * 0.42f + Vector3.up * 0.12f, 7f, 0.95f, WarmLight, LightmapBakeType.Baked, true, lights);
            }

            // ---- benches along the avenue
            foreach (float z in new[] { 18f, 34.5f })
            foreach (int sgn in new[] { -1, 1 })
            {
                var bench = Ground("Sketchfab/CemeteryBench/CemeteryBench.fbx", g, sgn * 4.3f, z, sgn > 0 ? 270f : 90f, 1f, StaticKind.Prop, 0.02f);
                FitBox(bench, 0.9f);
            }

            // ---- the intro note on a bench by the porch, lit by a small lantern
            var nb = Ground("Sketchfab/CemeteryBench/CemeteryBench.fbx", g, 5.4f, 8.1f, 270f, 1f, StaticKind.Prop, 0.02f);
            nb.name = "NoteBench";
            FitBox(nb, 0.9f);
            var notePos = nb.transform.position + nb.transform.forward * 0.12f + nb.transform.right * 0.25f;
            // highest slat top under the sheet (single rays can slip through the gaps between the slats)
            float seat = SurfaceHeight(nb, notePos, nb.transform.right, nb.transform.forward, 0.14f, 0.12f);
            notePos.y = seat + 0.004f;
            var note = Spawn("Sketchfab/OldPapers/NoteSheet.fbx", interactables, notePos, 270f + 12f, Vector3.one * 1.15f, "IntroNote");
            var nc = note.AddComponent<BoxCollider>();
            nc.center = new Vector3(0f, 0.04f, 0f);
            nc.size = new Vector3(0.36f, 0.1f, 0.3f);
            var n = note.AddComponent<Note>();
            n.title = "Записка";
            n.body = "Владелец поместья исчез при загадочных обстоятельствах. Завещание должно было быть оглашено этим утром, однако никто не знает, где он находится. Четверо обитателей дома утверждают, что ничего не видели. Кто-то из них лжёт. Осмотрите поместье и выясните правду. Не доверяйте первым впечатлениям.";
            var lanternPos = nb.transform.position + nb.transform.forward * 0.12f - nb.transform.right * 0.45f;
            lanternPos.y = SurfaceHeight(nb, lanternPos, nb.transform.right, nb.transform.forward, 0.08f, 0.08f);
            var lantern = Spawn(Ph("Lantern_01"), g, lanternPos, 200f, Vector3.one * 1.6f, "NoteLantern");
            MakeStatic(lantern, StaticKind.SmallProp);
            s_NoteLantern = PointLight("NoteLantern_Light", lantern.transform.position + Vector3.up * 0.25f, 4.5f, 1.1f, CandleLight, LightmapBakeType.Realtime, false, lights);
            var fl = s_NoteLantern.gameObject.AddComponent<LightFlicker>();
            fl.amount = 0.12f;
            fl.speed = 5f;

            // ---- statues and garden features
            var angel = Ground("Sketchfab/DamagedAngelStatue/AngelStatue.fbx", g, -9.5f, 24f, 60f, 1.25f, StaticKind.Prop, 0.03f);
            FitBox(angel, 0.9f);
            var gs = Ground(Ph("gothic_statue"), g, 11.5f, 27f, 230f, 1.1f, StaticKind.Prop, 0.03f);
            FitBox(gs, 0.75f);
            var rocksG = Ground(Ph("boulder_01"), g, 30f, 30f, 40f, 0.7f, StaticKind.Prop, 0.3f);
            FitBox(rocksG, 0.8f);
            Ground(Ph("dead_tree_trunk"), g, -28f, 16f, 30f, 1.1f, StaticKind.Prop, 0.06f);
            Ground(Ph("tree_stump_01"), g, 26f, -8f, 120f, 0.9f, StaticKind.Prop, 0.08f);
            var wb = Ground(Ph("wooden_bucket_01"), g, 15.6f, 6.6f, 15f, 1f, StaticKind.SmallProp, 0.02f);
            var bar = Ground(Ph("wine_barrel_01"), g, -15.6f, -6.4f, 70f, 1f, StaticKind.Prop, 0.02f);
            FitBox(bar, 0.9f);
            Ground(Ph("wooden_ladder"), g, -16.2f, -4.8f, 95f, 1.3f, StaticKind.Prop, 0.02f);
            Ground(Ph("planter_pot_clay"), g, 2.7f, 7.15f, 0f, 2.6f, StaticKind.SmallProp, 0.01f);
            Ground(Ph("planter_pot_clay"), g, -2.7f, 7.15f, 70f, 2.6f, StaticKind.SmallProp, 0.01f);

            // ---- overgrown beds by the facade, lilac along the fence and dense hedges at the sides/back
            var veg = Group("GardenVegetation", g).transform;
            var rng = new System.Random(9);
            float R() => (float)rng.NextDouble();
            string[] small = { "Sketchfab/LilacBushes/LilacSmallBush2.fbx", "Sketchfab/LilacBushes/LilacSmallBush1.fbx" };
            string[] big = { "Sketchfab/LilacBushes/LilacBush1.fbx", "Sketchfab/LilacBushes/LilacBush2.fbx", "Sketchfab/LilacBushes/LilacBush3.fbx" };
            foreach (int sgn in new[] { -1, 1 })
            {
                foreach (float x in new[] { 8.2f, 11.6f, 15.2f })
                    Bush(veg, small[0], sgn * (x + R()), 3.6f + R() * 2.2f, R() * 360f, 0.75f + R() * 0.3f);
                for (int i = 0; i < 6; i++)
                    Ground(Ph("fern_02"), veg, sgn * (7.5f + R() * 9f), 2.2f + R() * 6.4f, R() * 360f, 0.5f + R() * 0.35f, StaticKind.Vegetation, 0.02f);
                // along the avenue beds
                for (float z = 14.5f; z < 40f; z += 5.2f)
                    Ground(Ph("fern_02"), veg, sgn * (3.7f + R() * 0.4f), z + R() * 2f, R() * 360f, 0.45f + R() * 0.25f, StaticKind.Vegetation, 0.02f);
                // lilac row inside the front fence
                for (float x = 6f; x < GardenX - 2f; x += 7.5f + R() * 3f)
                    Bush(veg, big[rng.Next(big.Length)], sgn * x, GardenZ1 - 3.2f - R() * 1.5f, R() * 360f, 0.8f + R() * 0.3f);
                // hedge along the side and back walls of the grounds
                for (float z = 16f; z > GardenZ0 + 2f; z -= 4.2f + R() * 1.5f)
                    Bush(veg, big[rng.Next(big.Length)], sgn * (GardenX - 2.2f - R() * 1.2f), z, R() * 360f, 0.95f + R() * 0.35f);
                for (float x = 4f; x < GardenX - 3f; x += 4.5f + R() * 1.5f)
                    Bush(veg, big[rng.Next(big.Length)], sgn * x, GardenZ0 + 2.2f + R() * 1.2f, R() * 360f, 0.95f + R() * 0.35f);
                // lilac trees and small firs scattered on the lawns
                Bush(veg, "Sketchfab/LilacBushes/LilacTree1.fbx", sgn * 30f, 24f + R() * 4f, R() * 360f, 1f);
                Bush(veg, "Sketchfab/LilacBushes/LilacTree1.fbx", sgn * 33f, -10f + R() * 4f, R() * 360f, 1.1f);
                Bush(veg, "Sketchfab/FirTrees/FirTree4.fbx", sgn * 36f, 6f, R() * 360f, 1.2f);
                Bush(veg, "Sketchfab/FirTrees/FirTree5.fbx", sgn * 27f, -24f, R() * 360f, 1.3f);
                Bush(veg, "Sketchfab/FirTrees/FirTree6.fbx", sgn * 38f, -20f, R() * 360f, 1.2f);
            }
            Bush(veg, "Sketchfab/LilacBushes/LilacTree1.fbx", -6f, -22f, 40f, 1.15f);
            Bush(veg, "Sketchfab/LilacBushes/LilacBush2.fbx", 7f, -24f, 140f, 1.0f);
        }

        static void Bush(Transform parent, string rel, float x, float z, float yaw, float scale)
        {
            var o = Ground(rel, parent, x, z, yaw, scale, StaticKind.Vegetation, 0.05f);
            var cap = o.AddComponent<CapsuleCollider>();
            var b = LocalBounds(rel);
            cap.radius = Mathf.Min(1.2f, b.extents.x * 0.35f);
            cap.height = 3f;
            cap.center = new Vector3(0f, 1.5f, 0f);
        }

        static void FenceRun(Transform parent, Vector2 a, Vector2 b)
        {
            var d = b - a;
            float L = d.magnitude;
            int n = Mathf.Max(1, Mathf.RoundToInt(L / 1.15f));
            float sx = L / (n * 1.152f);
            float yaw = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg + 90f;
            for (int i = 0; i < n; i++)
            {
                var p = a + d * ((i + 0.5f) / n);
                var f = Spawn("Sketchfab/IronFence/IronFence.fbx", parent, new Vector3(p.x, H(p.x, p.y) - 0.06f, p.y), yaw, new Vector3(sx, 1.15f, 1f), "Fence");
                MakeStatic(f, StaticKind.Prop);
            }
            var mid = (a + b) * 0.5f;
            Box(parent, "FenceCollider", new Vector3(mid.x, H(mid.x, mid.y) + 1.5f, mid.y), new Vector3(L, 3f, 0.25f), yaw - 90f + 90f);
        }

        /// <summary>Height of the top surface of a model at a world XZ position (temporary mesh colliders).</summary>
        /// <summary>Highest surface of 'go' over a small rectangle (half sizes hu along u, hv along v) around 'at'.</summary>
        static float SurfaceHeight(GameObject go, Vector3 at, Vector3 u, Vector3 v, float hu, float hv)
        {
            float best = float.MinValue;
            for (int i = -2; i <= 2; i++)
            for (int j = -2; j <= 2; j++)
                best = Mathf.Max(best, SurfaceHeight(go, at + u * (hu * i * 0.5f) + v * (hv * j * 0.5f)));
            return best;
        }

        static float SurfaceHeight(GameObject go, Vector3 at)
        {
            var temp = new List<MeshCollider>();
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.name.Contains("_LOD") && !mf.name.EndsWith("_LOD0")) continue;
                var mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                temp.Add(mc);
            }
            Physics.SyncTransforms();
            float y = go.transform.position.y;
            var hits = Physics.RaycastAll(new Vector3(at.x, y + 3f, at.z), Vector3.down, 6f);
            float best = float.MinValue;
            foreach (var h in hits)
                if (temp.Contains(h.collider as MeshCollider) && h.point.y < y + 0.8f && h.point.y > best) best = h.point.y;
            foreach (var mc in temp) Object.DestroyImmediate(mc);
            return best > float.MinValue ? best : y + 0.45f;
        }
    }
}
