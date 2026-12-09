using System.Collections.Generic;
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
        // ---------------------------------------------------------------- manor dimensions (Unity metres)
        // The mansion model sits at the origin with its facade facing +Z.
        public const float GroundY = 0.95f;      // ground-floor level
        public const float GroundWallTop = 4.61f;
        public const float GroundCeilTop = 4.835f; // top of the coffered ceiling module (pivot)
        public const float UpperY = 4.85f;       // upper-floor level
        public const float UpperWallTop = 8.25f;
        public const float UpperCeilTop = 8.42f;
        public const float XOut = 14.25f, XProj = 3.895f, XMid = 9.025f;
        public const float ZFront = 0.95f, ZFrontProj = 1.995f, ZBack = -6.65f, ZVest = -0.38f, ZCorr = -3.325f;
        const float PanelW = 1.032f, PanelH = 3.438f, DoorW = 2.08f;
        public const float PartitionHalf = 0.16f;
        // Lightmap scale of the relief modules (wall panels, door frames, coffered ceilings). Their generated UV2 has many
        // small islands; at the old 0.7 / 0.5 a whole panel got ~32x32 texels, the islands fell below a texel and the
        // baked walls came out black.
        public const float PanelLightmapScale = 2.5f, CeilingLightmapScale = 1.5f;
        public const float OldPanelLightmapScale = 0.7f, OldCeilingLightmapScale = 0.5f;

        public class Room
        {
            public string id, title;
            public int level;
            public float x0, x1, z0, z1;
            public Material wall, floor;
            public SurfaceKind surface;
            public Transform root;
            public float ix0, ix1, iz0, iz1;
            public float Y0 => level == 0 ? GroundY : UpperY;
            public float WallTop => level == 0 ? GroundWallTop : UpperWallTop;
            public float CeilTop => level == 0 ? GroundCeilTop : UpperCeilTop;
            // The porch slab extends through the doorway under the vestibule boards.
            public float FinishedFloorY => id == "Vestibule" ? Y0 + 0.006f : Y0;
            public float CeilY => WallTop;
            public Vector3 Center => new Vector3((x0 + x1) * 0.5f, Y0, (z0 + z1) * 0.5f);
            public bool Contains(float x, float z, float eps) => x >= x0 - eps && x <= x1 + eps && z >= z0 - eps && z <= z1 + eps;
        }

        static readonly List<Room> s_Rooms = new List<Room>();
        static Material s_DoorCase;   // painted door surround, shared by both sides of every interior door
        static Room R(string id) => s_Rooms.First(r => r.id == id);

        static bool IsExterior(float v, bool isX) => isX ? Mathf.Abs(Mathf.Abs(v) - XOut) < 0.01f
            : (Mathf.Abs(v - ZFront) < 0.01f || Mathf.Abs(v - ZFrontProj) < 0.01f || Mathf.Abs(v - ZBack) < 0.01f);

        static void DefineRooms()
        {
            s_Rooms.Clear();
            var parquet = Triplanar("Floor_Parquet", UserTex("WoodFloor023", "Color"), UserTex("WoodFloor023", "NormalGL"),
                UserTex("WoodFloor023", "Roughness"), UserTex("WoodFloor023", "AmbientOcclusion"), new Color(0.78f, 0.7f, 0.62f), 1.6f, 0.62f);
            var planks = Triplanar("Floor_Planks", UserTex("WoodFloor003", "Color"), UserTex("WoodFloor003", "NormalGL"),
                UserTex("WoodFloor003", "Roughness"), UserTex("WoodFloor003", "AmbientOcclusion"), new Color(0.62f, 0.52f, 0.43f), 2.4f, 0.5f);
            var flag = Triplanar("Floor_Flagstone", Acg("PavingStones046", "Color"), Acg("PavingStones046", "NormalGL"),
                Acg("PavingStones046", "Roughness"), Acg("PavingStones046", "AmbientOcclusion"), new Color(0.66f, 0.62f, 0.56f), 1.8f, 0.45f);

            string hk = TP + "Sketchfab/MansionHallwayKit/Textures/";
            var damask = Triplanar("Wall_DamaskGreen", hk + "WallPaper_baseColor.jpg", hk + "WallPaper_normal_N.jpg", hk + "WallPaper_roughness.jpg", null,
                new Color(0.95f, 0.95f, 0.92f), 1.6f, 0.35f, 0.8f);
            Material Paper(string name, string set, Color c, float tile = 1.2f) =>
                Triplanar(name, UserTex(set, "Color"), UserTex(set, "NormalGL"), UserTex(set, "Roughness"), null, c, tile, 0.3f, 0.7f);
            var rose = Paper("Wall_DustyRose", "Wallpaper001B", new Color(0.66f, 0.47f, 0.44f));
            var olive = Paper("Wall_Olive", "Wallpaper002A", new Color(0.5f, 0.5f, 0.36f));
            var ochre = Paper("Wall_Ochre", "Wallpaper001B", new Color(0.74f, 0.63f, 0.45f));
            var blue = Paper("Wall_DustyBlue", "Wallpaper002A", new Color(0.5f, 0.57f, 0.64f));
            var plum = Paper("Wall_Plum", "Wallpaper001B", new Color(0.5f, 0.38f, 0.45f));
            var sage = Paper("Wall_Sage", "Wallpaper002A", new Color(0.6f, 0.66f, 0.55f));
            var cream = Paper("Wall_Cream", "Wallpaper001B", new Color(0.82f, 0.77f, 0.64f));
            var redSilk = Triplanar("Wall_RedSilk", UserTex("Fabric085", "Color"), UserTex("Fabric085", "NormalGL"), UserTex("Fabric085", "Roughness"),
                UserTex("Fabric085", "AmbientOcclusion"), new Color(0.62f, 0.36f, 0.32f), 0.9f, 0.3f, 0.6f);
            s_DoorCase = Triplanar("Wall_DoorCase", UserTex("Plaster007", "Color"), UserTex("Plaster007", "NormalGL"), UserTex("Plaster007", "Roughness"),
                UserTex("Plaster007", "AmbientOcclusion"), new Color(0.74f, 0.69f, 0.6f), 2.2f, 0.3f, 0.6f);
            var plaster = Triplanar("Wall_Plaster", UserTex("Plaster007", "Color"), UserTex("Plaster007", "NormalGL"), UserTex("Plaster007", "Roughness"),
                UserTex("Plaster007", "AmbientOcclusion"), new Color(0.8f, 0.76f, 0.68f), 2.2f, 0.25f, 0.8f);

            void Add(string id, string title, int level, float x0, float x1, float z0, float z1, Material w, Material f, SurfaceKind s)
            {
                var r = new Room { id = id, title = title, level = level, x0 = x0, x1 = x1, z0 = z0, z1 = z1, wall = w, floor = f, surface = s };
                r.ix0 = x0 + (IsExterior(x0, true) ? 0.06f : PartitionHalf);
                r.ix1 = x1 - (IsExterior(x1, true) ? 0.06f : PartitionHalf);
                r.iz0 = z0 + (IsExterior(z0, false) ? 0.06f : PartitionHalf);
                r.iz1 = z1 - (IsExterior(z1, false) ? 0.06f : PartitionHalf);
                s_Rooms.Add(r);
            }

            // ground floor
            Add("Vestibule", "Прихожая", 0, -XProj, XProj, ZVest, ZFrontProj, cream, planks, SurfaceKind.Wood);
            Add("Hall", "Главный холл", 0, -XProj, XProj, ZBack, ZVest, damask, parquet, SurfaceKind.Wood);
            Add("Living", "Гостиная", 0, XProj, XMid, ZCorr, ZFront, rose, parquet, SurfaceKind.Wood);
            Add("Study", "Кабинет", 0, XMid, XOut, ZCorr, ZFront, olive, parquet, SurfaceKind.Wood);
            Add("CorridorA", "Коридор (восточное крыло)", 0, XProj, XOut, ZBack, ZCorr, ochre, planks, SurfaceKind.Wood);
            Add("Dining", "Столовая", 0, -XMid, -XProj, ZCorr, ZFront, redSilk, parquet, SurfaceKind.Wood);
            Add("Kitchen", "Кухня", 0, -XOut, -XMid, ZCorr, ZFront, plaster, flag, SurfaceKind.Stone);
            Add("CorridorB", "Коридор (западное крыло)", 0, -XOut, -XProj, ZBack, ZCorr, ochre, planks, SurfaceKind.Wood);
            // upper floor
            Add("Music", "Музыкальный салон", 1, -XProj, XProj, ZVest, ZFrontProj, blue, parquet, SurfaceKind.Wood);
            Add("UpperHall", "Верхний холл", 1, -XProj, XProj, ZBack, ZVest, damask, parquet, SurfaceKind.Wood);
            Add("Guest1", "Гостевая спальня", 1, XProj, XMid, ZCorr, ZFront, sage, planks, SurfaceKind.Wood);
            Add("Master", "Спальня хозяина", 1, XMid, XOut, ZCorr, ZFront, plum, parquet, SurfaceKind.Wood);
            Add("CorridorA2", "Коридор второго этажа (восток)", 1, XProj, XOut, ZBack, ZCorr, ochre, planks, SurfaceKind.Wood);
            Add("Library", "Библиотека", 1, -XOut, -XProj, ZCorr, ZFront, damask, parquet, SurfaceKind.Wood);
            Add("CorridorB2", "Коридор второго этажа (запад)", 1, -XMid, -XProj, ZBack, ZCorr, ochre, planks, SurfaceKind.Wood);
            Add("Guest2", "Вторая гостевая", 1, -XOut, -XMid, ZBack, ZCorr, cream, planks, SurfaceKind.Wood);
        }

        static Room FindRoom(int level, float x, float z)
        {
            Room best = null;
            float bestD = float.MaxValue;
            foreach (var r in s_Rooms)
            {
                if (r.level != level) continue;
                if (r.Contains(x, z, 0.02f)) return r;
                float dx = Mathf.Max(0f, Mathf.Max(r.x0 - x, x - r.x1));
                float dz = Mathf.Max(0f, Mathf.Max(r.z0 - z, z - r.z1));
                float d = dx * dx + dz * dz;
                if (d < bestD) { bestD = d; best = r; }
            }
            return best;
        }

        // ---------------------------------------------------------------- interior shell (inside faces of the facade)

        static List<List<Vector3>> SplitPoly(List<Vector3> poly, int axis, float value)
        {
            var a = new List<Vector3>();
            var b = new List<Vector3>();
            for (int i = 0; i < poly.Count; i++)
            {
                var p = poly[i];
                var q = poly[(i + 1) % poly.Count];
                float dp = p[axis] - value, dq = q[axis] - value;
                if (dp <= 0f) a.Add(p);
                if (dp >= 0f) b.Add(p);
                if ((dp < 0f && dq > 0f) || (dp > 0f && dq < 0f))
                {
                    float t = dp / (dp - dq);
                    var m = Vector3.Lerp(p, q, t);
                    a.Add(m);
                    b.Add(m);
                }
            }
            var res = new List<List<Vector3>>();
            if (a.Count >= 3) res.Add(a);
            if (b.Count >= 3) res.Add(b);
            return res;
        }

        static void BuildShell(Transform parent)
        {
            string path = TP + "Sketchfab/AbandonedMansion/MansionInteriorShell.fbx";
            var go = Prefab(path);
            var mf = go.GetComponentInChildren<MeshFilter>();
            var src = mf.sharedMesh;
            var m = go.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var v = src.vertices.Select(p => m.MultiplyPoint3x4(p)).ToArray();
            var tris = src.triangles;
            var cuts = new (int axis, float value)[]
            {
                (0, -XMid), (0, -XProj), (0, XProj), (0, XMid), (2, ZVest), (2, ZCorr), (1, 4.73f), (1, 8.45f)
            };
            var perRoom = new Dictionary<Room, List<List<Vector3>>>();
            for (int t = 0; t < tris.Length; t += 3)
            {
                var polys = new List<List<Vector3>> { new List<Vector3> { v[tris[t]], v[tris[t + 1]], v[tris[t + 2]] } };
                foreach (var (axis, value) in cuts)
                {
                    var next = new List<List<Vector3>>();
                    foreach (var p in polys) next.AddRange(SplitPoly(p, axis, value));
                    polys = next;
                }
                foreach (var p in polys)
                {
                    var c = Vector3.zero;
                    foreach (var q in p) c += q;
                    c /= p.Count;
                    if (c.y > 8.45f || c.y < GroundY - 0.2f) continue;
                    var room = FindRoom(c.y < 4.73f ? 0 : 1, c.x, c.z);
                    if (!perRoom.TryGetValue(room, out var list)) perRoom[room] = list = new List<List<Vector3>>();
                    list.Add(p);
                }
            }

            EnsureDir(GeneratedDir);
            var shellRoot = Group("InteriorWalls_Shell", parent);
            foreach (var kv in perRoom)
            {
                var verts = new List<Vector3>();
                var norms = new List<Vector3>();
                var uvs = new List<Vector2>();
                var idx = new List<int>();
                foreach (var p in kv.Value)
                {
                    var n = Vector3.Cross(p[1] - p[0], p[2] - p[0]);
                    if (n.sqrMagnitude < 1e-10f)
                    {
                        // find a non-degenerate corner
                        for (int i = 2; i < p.Count && n.sqrMagnitude < 1e-10f; i++) n = Vector3.Cross(p[1] - p[0], p[i] - p[0]);
                        if (n.sqrMagnitude < 1e-10f) continue;
                    }
                    n.Normalize();
                    int b0 = verts.Count;
                    foreach (var q in p)
                    {
                        verts.Add(q);
                        norms.Add(n);
                        uvs.Add(Mathf.Abs(n.x) > Mathf.Abs(n.z) ? new Vector2(q.z, q.y) : new Vector2(q.x, q.y));
                    }
                    for (int i = 1; i < p.Count - 1; i++)
                    {
                        idx.Add(b0);
                        idx.Add(b0 + i);
                        idx.Add(b0 + i + 1);
                    }
                }
                var mesh = new Mesh { name = "Shell_" + kv.Key.id };
                mesh.SetVertices(verts);
                mesh.SetNormals(norms);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(idx, 0);
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                var up = new UnwrapParam();
                UnwrapParam.SetDefaults(out up);
                up.packMargin = 8f / 1024f;
                Unwrapping.GenerateSecondaryUVSet(mesh, up);
                string mp = GeneratedDir + "/Shell_" + kv.Key.id + ".asset";
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(mp);
                if (existing != null) { EditorUtility.CopySerialized(mesh, existing); mesh = existing; }
                else AssetDatabase.CreateAsset(mesh, mp);

                var w = new GameObject("Shell_" + kv.Key.id);
                w.transform.SetParent(shellRoot.transform, false);
                w.AddComponent<MeshFilter>().sharedMesh = mesh;
                w.AddComponent<MeshRenderer>().sharedMaterial = kv.Key.wall;
                MakeStatic(w, StaticKind.Architecture);
            }
        }

        // ---------------------------------------------------------------- floors and ceilings

        static void FloorQuad(Transform parent, string name, Material mat, float x0, float x1, float z0, float z1, float y, SurfaceKind kind, bool collider = true)
        {
            var f = Spawn("Sketchfab/MansionHallwayKit/HallwayFloor.fbx", parent, new Vector3((x0 + x1) * 0.5f, y, (z0 + z1) * 0.5f), 0f,
                new Vector3((x1 - x0) / 3f, 1f, (z1 - z0) / 6f), name);
            foreach (var r in f.GetComponentsInChildren<MeshRenderer>()) r.sharedMaterial = mat;
            MakeStatic(f, StaticKind.Architecture);
            if (collider)
            {
                var bc = Box(parent, name + "_Collider", new Vector3((x0 + x1) * 0.5f, y - 0.15f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, 0.3f, z1 - z0));
                bc.gameObject.AddComponent<SurfaceTag>().kind = kind;
            }
        }

        static void Ceiling(Transform parent, string name, float x0, float x1, float z0, float z1, float top)
        {
            const float TW = 7.29f, TD = 4.23f;
            float w = x1 - x0, d = z1 - z0;
            // choose orientation and tile count with the least stretching of the coffers
            float best = float.MaxValue;
            int bn = 1, bm = 1;
            bool rot = false;
            foreach (bool r in new[] { false, true })
            {
                float tw = r ? TD : TW, td = r ? TW : TD;
                for (int n = 1; n <= 3; n++)
                for (int k = 1; k <= 3; k++)
                {
                    float sx = w / (n * tw), sz = d / (k * td);
                    float cost = Mathf.Abs(Mathf.Log(sx)) + Mathf.Abs(Mathf.Log(sz)) + (n * k - 1) * 0.12f;
                    if (cost < best) { best = cost; bn = n; bm = k; rot = r; }
                }
            }
            float cw = w / bn, cd = d / bm;
            for (int i = 0; i < bn; i++)
            for (int k = 0; k < bm; k++)
            {
                var c = new Vector3(x0 + (i + 0.5f) * cw, top, z0 + (k + 0.5f) * cd);
                var s = rot ? new Vector3(cd / TW, 1f, cw / TD) : new Vector3(cw / TW, 1f, cd / TD);
                var g = Spawn("Sketchfab/ClassicWalls/ClassicCeiling.fbx", parent, c, rot ? 90f : 0f, s, $"{name}_{i}{k}");
                MakeStatic(g, StaticKind.Architecture, CeilingLightmapScale);
            }
        }

        // ---------------------------------------------------------------- partition walls and doors

        static Material s_PanelWallSlot;

        static void SetWallSlot(GameObject go, Material wallMat)
        {
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] != null && mats[i].name == "ClassicWalls_Wall")
                    {
                        mats[i] = wallMat;
                        changed = true;
                    }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        static float HeightScale(int level) => level == 0 ? (GroundWallTop - GroundY) / PanelH : (UpperWallTop - UpperY) / PanelH;

        /// <summary>One run of panelling between a and b along the wall line, finished on both sides.</summary>
        static void PanelRun(Transform parent, int level, bool alongX, float line, float a, float b, float y0, float height)
        {
            float L = b - a;
            if (L < 0.04f) return;
            int n = Mathf.Max(1, Mathf.RoundToInt(L / PanelW));
            float sx = L / (n * PanelW);
            float sy = height / PanelH;
            for (int i = 0; i < n; i++)
            {
                float c = a + (i + 0.5f) * L / n;
                for (int side = 0; side < 2; side++)
                {
                    // The panel's finished face is its local -Z side at the pivot and the relief (0.16 m at z-scale 0.5)
                    // goes into +Z. Face side 0 to +normal and side 1 to -normal, each on the partition surface
                    // (line +- PartitionHalf) with its relief inside the wall, so neither panel's back stands in front
                    // of the other one (back faces are culled on screen but still block baked light).
                    float faceYaw = (alongX ? 0f : 90f) + side * 180f;
                    var normal = Quaternion.Euler(0f, faceYaw, 0f) * Vector3.forward;
                    var pos = (alongX ? new Vector3(c, y0, line) : new Vector3(line, y0, c)) + normal * PartitionHalf;
                    var g = Spawn("Sketchfab/ClassicWalls/ClassicWallPanel.fbx", parent, pos, faceYaw + 180f, new Vector3(sx, sy, 0.5f), "Panel");
                    var probe = pos + normal * 0.4f;
                    var room = FindRoom(level, probe.x, probe.z);
                    SetWallSlot(g, room.wall);
                    MakeStatic(g, StaticKind.Architecture, PanelLightmapScale);
                }
            }
            var col = alongX
                ? Box(parent, "WallCollider", new Vector3((a + b) * 0.5f, y0 + height * 0.5f, line), new Vector3(L, height, PartitionHalf * 2f))
                : Box(parent, "WallCollider", new Vector3(line, y0 + height * 0.5f, (a + b) * 0.5f), new Vector3(PartitionHalf * 2f, height, L));
        }

        static readonly List<Door> s_Doors = new List<Door>();

        /// <summary>Double door module centred on a wall line. The module's front faces 'frontYaw'.</summary>
        static Door BuildDoor(Transform parent, string name, Vector3 lineCenter, float frontYaw, float hScale, Material wallMat, float sx = 1f)
        {
            var fwd = Quaternion.Euler(0f, frontYaw, 0f) * Vector3.forward;
            var pos = lineCenter - fwd * 0.1275f;
            var g = Spawn("Sketchfab/ClassicWalls/ClassicDoor.fbx", parent, pos, frontYaw, new Vector3(sx, hScale, 1f), name);
            SetWallSlot(g, wallMat);
            var frame = g.transform.Find("Frame").gameObject;
            MakeStatic(frame, StaticKind.Architecture, PanelLightmapScale);
            DoubleSidedGI(frame);
            var leaves = new List<Transform>();
            foreach (var leafName in new[] { "LeafL", "LeafR" })
            {
                var leaf = g.transform.Find(leafName);
                var mr = leaf.GetComponent<MeshRenderer>();
                mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
                var bc = leaf.gameObject.AddComponent<BoxCollider>();
                var mb = leaf.GetComponent<MeshFilter>().sharedMesh.bounds;
                bc.center = mb.center;
                // In the FBX leaf frame Y is thickness and Z is height. The handles project past the panel.
                bc.size = new Vector3(mb.size.x, 0.065f, mb.size.z);
                var rb = leaf.gameObject.AddComponent<Rigidbody>();
                rb.isKinematic = true;
                rb.interpolation = RigidbodyInterpolation.None;
                leaves.Add(leaf);
            }
            // frame colliders: jambs + header (local space of the module)
            float open = 0.61f, half = 1.04f, top = PanelH, lintel = 2.51f;
            AddLocalBox(g.transform, "JambL", new Vector3(-(open + half) * 0.5f, top * 0.5f, 0.1275f), new Vector3(half - open, top, 0.36f));
            AddLocalBox(g.transform, "JambR", new Vector3((open + half) * 0.5f, top * 0.5f, 0.1275f), new Vector3(half - open, top, 0.36f));
            AddLocalBox(g.transform, "Header", new Vector3(0f, (lintel + top) * 0.5f, 0.1275f), new Vector3(open * 2f, top - lintel, 0.36f));

            var door = g.AddComponent<Door>();
            door.leaves = leaves.ToArray();
            door.openAngle = 95f;
            door.duration = 1.15f;
            var src = g.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 1f;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = 1.5f;
            src.maxDistance = 18f;
            src.volume = 0.8f;
            door.audioSource = src;
            door.openClip = Clip("door-creaking.mp3");
            door.closeClip = Clip("door-close.mp3");
            s_Doors.Add(door);
            return door;
        }

        const string DoorFrameSplitPath = GeneratedDir + "/ClassicDoorFrame_SidedCase.asset";

        /// <summary>
        /// The wall strips of the door module beside and above the frame are one submesh for both sides, so a single
        /// material showed through in every room (a pale plaster insert between the wallpaper and the dark wood). The
        /// frame mesh is split once into the strips facing the module front, the strips facing the back and the wood;
        /// each side gets the wallpaper of the room it faces, the edges of the strips join the wood.
        /// </summary>
        static void DoorCaseToRooms(Door door, int level)
        {
            var module = door.transform;
            var fwd = module.forward;
            var lineCenter = module.position + fwd * 0.1275f;
            var front = FindRoom(level, lineCenter.x + fwd.x * 0.45f, lineCenter.z + fwd.z * 0.45f);
            var back = FindRoom(level, lineCenter.x - fwd.x * 0.45f, lineCenter.z - fwd.z * 0.45f);
            var frame = module.Find("Frame");
            var mf = frame.GetComponent<MeshFilter>();
            var mr = frame.GetComponent<MeshRenderer>();
            mf.sharedMesh = SidedFrameMesh(mf.sharedMesh, frame.InverseTransformDirection(fwd));
            var wood = mr.sharedMaterials.First(m => m != null && m.name.StartsWith("ClassicWalls_wood"));
            mr.sharedMaterials = new[] { front.wall, back.wall, wood };
        }

        static Mesh SidedFrameMesh(Mesh source, Vector3 localFront)
        {
            if (source.name.EndsWith("_SidedCase")) return source;
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(DoorFrameSplitPath);
            if (saved != null) return saved;
            var mesh = Object.Instantiate(source);
            mesh.name = source.name + "_SidedCase";
            var v = mesh.vertices;
            var caseTris = mesh.GetTriangles(0);
            var woodTris = new List<int>(mesh.GetTriangles(1));
            var frontTris = new List<int>();
            var backTris = new List<int>();
            for (int t = 0; t < caseTris.Length; t += 3)
            {
                var n = Vector3.Cross(v[caseTris[t + 1]] - v[caseTris[t]], v[caseTris[t + 2]] - v[caseTris[t]]).normalized;
                float d = Vector3.Dot(n, localFront.normalized);
                var list = d > 0.7f ? frontTris : d < -0.7f ? backTris : woodTris;
                list.Add(caseTris[t]); list.Add(caseTris[t + 1]); list.Add(caseTris[t + 2]);
            }
            mesh.subMeshCount = 3;
            mesh.SetTriangles(frontTris, 0);
            mesh.SetTriangles(backTris, 1);
            mesh.SetTriangles(woodTris, 2);
            mesh.RecalculateBounds();
            EnsureDir(GeneratedDir);
            AssetDatabase.CreateAsset(mesh, DoorFrameSplitPath);
            return mesh;
        }

        /// <summary>Gives the interior doors of the saved Game scene their rooms' wallpaper on the door case (no rebuild).</summary>
        public static string FixDoorCases()
        {
            var scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
            DefineRooms();
            AssetDatabase.DeleteAsset(DoorFrameSplitPath);
            var sb = new StringBuilder();
            foreach (var door in Object.FindObjectsByType<Door>(FindObjectsSortMode.None).OrderBy(d => d.name).ThenBy(d => d.transform.position.x))
            {
                var mr = door.transform.Find("Frame")?.GetComponent<MeshRenderer>();
                if (mr == null || !mr.sharedMaterials.Any(m => m != null && (m.name == "Wall_DoorCase" || m.name.StartsWith("Wall_") && mr.sharedMaterials.Length == 3)))
                    continue;
                int level = door.transform.position.y > (GroundY + UpperY) * 0.5f ? 1 : 0;
                DoorCaseToRooms(door, level);
                sb.AppendLine($"{door.transform.parent.name} at {door.transform.position:F2}: {string.Join(" / ", mr.sharedMaterials.Select(m => m.name))}");
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            return sb.ToString();
        }

        static void AddLocalBox(Transform parent, string name, Vector3 localCenter, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localCenter;
            var bc = go.AddComponent<BoxCollider>();
            bc.size = size;
            GameObjectUtility.SetStaticEditorFlags(go, 0);
        }

        /// <summary>A partition line with doors at the given positions (centre coordinates along the line).</summary>
        static void Partition(Transform parent, int level, bool alongX, float line, float a, float b, params float[] doors)
        {
            float y0 = level == 0 ? GroundY : UpperY;
            float top = level == 0 ? GroundWallTop : UpperWallTop;
            float h = top - y0;
            var g = Group($"Partition_{(alongX ? "Z" : "X")}{line:0.00}_{(level == 0 ? "G" : "U")}", parent).transform;
            float cur = a;
            foreach (var d in doors.OrderBy(x => x))
            {
                PanelRun(g, level, alongX, line, cur, d - DoorW * 0.5f, y0, h);
                var center = alongX ? new Vector3(d, y0, line) : new Vector3(line, y0, d);
                float yaw = (alongX ? 0f : 90f) + (level == 1 ? 180f : 0f);
                var door = BuildDoor(g, "Door", center, yaw, h / PanelH, s_DoorCase);
                DoorCaseToRooms(door, level);
                cur = d + DoorW * 0.5f;
            }
            PanelRun(g, level, alongX, line, cur, b, y0, h);
        }

        static void BuildPartitions(Transform parent)
        {
            float t = PartitionHalf;
            // ground floor
            Partition(parent, 0, true, ZVest, -XProj + t, XProj - t, 0f);
            Partition(parent, 0, false, XProj, ZBack, ZFront, -4.99f, -1.85f);
            Partition(parent, 0, false, -XProj, ZBack, ZFront, -4.99f, -1.85f);
            Partition(parent, 0, true, ZCorr, XProj + t, XOut, 6.46f, 11.64f);
            Partition(parent, 0, true, ZCorr, -XOut, -XProj - t, -6.46f, -11.64f);
            Partition(parent, 0, false, XMid, ZCorr + t, ZFront);
            Partition(parent, 0, false, -XMid, ZCorr + t, ZFront, -1.19f);
            // upper floor
            Partition(parent, 1, true, ZVest, -XProj + t, XProj - t, 0f);
            Partition(parent, 1, false, XProj, ZBack, ZFront, -4.99f);
            Partition(parent, 1, false, -XProj, ZBack, ZFront, -4.99f);
            Partition(parent, 1, true, ZCorr, XProj + t, XOut, 6.46f, 11.64f);
            Partition(parent, 1, true, ZCorr, -XOut, -XProj - t, -6.46f);
            Partition(parent, 1, false, XMid, ZCorr + t, ZFront);
            Partition(parent, 1, false, -XMid, ZBack, ZCorr - t, -4.99f);
        }

        // ---------------------------------------------------------------- stairs (U-shaped, two flights + landing)

        const float StairX = 1.45f, StairFoot = -2.95f, LandingZ = -5.45f, LandingY = 2.9f;

        static void BuildStairs(Transform parent, Material hallWall)
        {
            var g = Group("Staircase", parent).transform;
            StairFlight(g, "Flight1", new Vector3(0.75f, GroundY, StairFoot), new Vector3(0.75f, LandingY, LandingZ));
            StairFlight(g, "Flight2", new Vector3(-0.75f, LandingY, LandingZ), new Vector3(-0.75f, UpperY, StairFoot));

            // landing slab (coffered module seen from below) + floor boards on top
            Ceiling(g, "LandingSlab", -StairX, StairX, ZBack, LandingZ, LandingY - 0.01f);
            FloorQuad(g, "LandingFloor", R("Hall").floor, -StairX, StairX, ZBack, LandingZ + 0.02f, LandingY, SurfaceKind.Wood);

            // panelled pier under the landing
            float pierTop = LandingY - 0.235f;
            PierFace(g, true, StairX, ZBack, LandingZ, pierTop, hallWall);
            PierFace(g, true, -StairX, ZBack, LandingZ, pierTop, hallWall);
            PierFace(g, false, LandingZ, -StairX, StairX, pierTop, hallWall);
            Box(g, "PierCollider", new Vector3(0f, (GroundY + pierTop) * 0.5f, (ZBack + LandingZ) * 0.5f),
                new Vector3(StairX * 2f, pierTop - GroundY, LandingZ - ZBack));

            // invisible guards along open stair sides (jump-proof)
            float gh = 1.6f;
            Box(g, "GuardF1Outer", new Vector3(StairX + 0.03f, GroundY + 2.2f, (StairFoot + LandingZ) * 0.5f), new Vector3(0.06f, 4.4f, StairFoot - LandingZ));
            Box(g, "GuardInner", new Vector3(0f, GroundY + 2.6f, (StairFoot + LandingZ) * 0.5f), new Vector3(0.1f, 5.2f, StairFoot - LandingZ));
            Box(g, "GuardF2Outer", new Vector3(-StairX - 0.03f, LandingY + 1.5f, (StairFoot + LandingZ) * 0.5f), new Vector3(0.06f, 3f, StairFoot - LandingZ));
            Box(g, "GuardLandingE", new Vector3(StairX + 0.03f, LandingY + gh * 0.5f, (ZBack + LandingZ) * 0.5f), new Vector3(0.06f, gh, LandingZ - ZBack));
            Box(g, "GuardLandingW", new Vector3(-StairX - 0.03f, LandingY + gh * 0.5f, (ZBack + LandingZ) * 0.5f), new Vector3(0.06f, gh, LandingZ - ZBack));
        }

        static void PierFace(Transform parent, bool alongZ, float line, float a, float b, float top, Material wall)
        {
            float L = Mathf.Abs(b - a);
            int n = Mathf.Max(1, Mathf.RoundToInt(L / PanelW));
            float sx = L / (n * PanelW);
            float sy = (top - GroundY) / PanelH;
            float lo = Mathf.Min(a, b);
            for (int i = 0; i < n; i++)
            {
                float c = lo + (i + 0.5f) * L / n;
                Vector3 pos;
                float yaw;
                // the finished face (local -Z, at the pivot) lies on the pier surface and looks away from the pier
                if (alongZ)
                {
                    yaw = line > 0 ? 270f : 90f;
                    pos = new Vector3(line, GroundY, c);
                }
                else
                {
                    yaw = 180f;
                    pos = new Vector3(c, GroundY, line);
                }
                var p = Spawn("Sketchfab/ClassicWalls/ClassicWallPanel.fbx", parent, pos, yaw, new Vector3(sx, sy, 0.5f), "PierPanel");
                SetWallSlot(p, wall);
                MakeStatic(p, StaticKind.Architecture, PanelLightmapScale);
            }
        }

        static void StairFlight(Transform parent, string name, Vector3 start, Vector3 end)
        {
            const int count = 12;
            const float width = 1.4f;
            var boards = new List<CombineInstance>();
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            void Board(Vector3 center, Vector3 size, Quaternion rotation) =>
                boards.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(center, rotation, size) });
            Vector3 stride = (end - start) / count;
            Vector3 outer = Vector3.right * Mathf.Sign(start.x) * (width / 2f - 0.045f);
            for (int i = 0; i < count; i++)
            {
                var middle = start + stride * (i + 0.5f);
                Board(middle, new Vector3(width, stride.y, Mathf.Abs(stride.z)), Quaternion.identity);
                if (i % 2 == 0)
                    Board(middle + outer + Vector3.up * 0.45f, new Vector3(0.055f, 0.95f, 0.055f), Quaternion.identity);
            }
            var slope = Quaternion.LookRotation(end - start);
            float length = Vector3.Distance(start, end);
            var mid = (start + end) / 2f;
            Board(mid - Vector3.up * 0.12f, new Vector3(width, 0.20f, length), slope);
            Board(end + outer + Vector3.up * 0.45f, new Vector3(0.065f, 0.9f, 0.065f), Quaternion.identity);
            Board(mid + outer + Vector3.up * 0.91f, new Vector3(0.09f, 0.08f, length), slope);
            SaveFinishMesh(parent, name, boards, AssetDatabase.LoadAssetAtPath<Material>(MaterialsDir + "/Floor_Planks.mat"));
            // Until the next bake, sample the same room probes as the surrounding wooden furniture.
            MakeStatic(parent.Find(name).gameObject, StaticKind.Prop);
            Ramp(parent, name + "Ramp", start, end, width);
            parent.Find(name + "Ramp").gameObject.AddComponent<SurfaceTag>().kind = SurfaceKind.Wood;
        }

        static void Ramp(Transform parent, string name, Vector3 from, Vector3 to, float width)
        {
            var dir = to - from;
            var rot = Quaternion.LookRotation(dir.normalized, Vector3.up);
            var n = rot * Vector3.up;
            var bc = BoxRot(parent, name, (from + to) * 0.5f - n * 0.06f, new Vector3(width, 0.12f, dir.magnitude + 0.1f), rot);
        }

        // ---------------------------------------------------------------- floors, ceilings, stair opening

        static void BuildFloorsAndCeilings(Transform parent)
        {
            var fl = Group("Floors", parent).transform;
            var cl = Group("Ceilings", parent).transform;
            foreach (var r in s_Rooms)
            {
                if (r.id == "UpperHall")
                {
                    // floor around the stair opening
                    FloorQuad(fl, "Floor_UpperHall_E", r.floor, StairX, XProj, ZBack, ZVest, UpperY, r.surface);
                    FloorQuad(fl, "Floor_UpperHall_W", r.floor, -XProj, -StairX, ZBack, ZVest, UpperY, r.surface);
                    FloorQuad(fl, "Floor_UpperHall_N", r.floor, -StairX, StairX, StairFoot, ZVest, UpperY, r.surface);
                    Ceiling(cl, "Ceiling_UpperHall", r.x0, r.x1, r.z0, r.z1, r.CeilTop);
                    continue;
                }
                FloorQuad(fl, "Floor_" + r.id, r.floor, r.x0, r.x1, r.z0, r.z1, r.FinishedFloorY, r.surface);
                if (r.id == "Hall")
                {
                    Ceiling(cl, "Ceiling_Hall_E", StairX, XProj, ZBack, ZVest, r.CeilTop);
                    Ceiling(cl, "Ceiling_Hall_W", -XProj, -StairX, ZBack, ZVest, r.CeilTop);
                    Ceiling(cl, "Ceiling_Hall_N", -StairX, StairX, StairFoot, ZVest, r.CeilTop);
                }
                else Ceiling(cl, "Ceiling_" + r.id, r.x0, r.x1, r.z0, r.z1, r.CeilTop);
            }

            // railings around the stair opening on the upper floor
            var rail = Group("StairRailing", parent).transform;
            RailingRun(rail, new Vector3(StairX + 0.05f, UpperY, ZBack + 0.1f), new Vector3(StairX + 0.05f, UpperY, StairFoot));
            RailingRun(rail, new Vector3(-StairX - 0.05f, UpperY, ZBack + 0.1f), new Vector3(-StairX - 0.05f, UpperY, StairFoot));
            RailingRun(rail, new Vector3(0.06f, UpperY, StairFoot + 0.05f), new Vector3(StairX + 0.05f, UpperY, StairFoot + 0.05f));
            RailingRun(rail, new Vector3(StairX + 0.05f, LandingY, ZBack + 0.1f), new Vector3(StairX + 0.05f, LandingY, LandingZ + 0.02f));
            RailingRun(rail, new Vector3(-StairX - 0.05f, LandingY, ZBack + 0.1f), new Vector3(-StairX - 0.05f, LandingY, LandingZ + 0.02f));
            float gh = 1.7f;
            Box(rail, "GuardOpeningE", new Vector3(StairX + 0.05f, UpperY + gh * 0.5f, (ZBack + StairFoot) * 0.5f), new Vector3(0.08f, gh, StairFoot - ZBack));
            Box(rail, "GuardOpeningW", new Vector3(-StairX - 0.05f, UpperY + gh * 0.5f, (ZBack + StairFoot) * 0.5f), new Vector3(0.08f, gh, StairFoot - ZBack));
            Box(rail, "GuardOpeningN", new Vector3(StairX * 0.5f + 0.03f, UpperY + gh * 0.5f, StairFoot + 0.05f), new Vector3(StairX + 0.06f, gh, 0.08f));
        }

        /// <summary>Iron railing sections (fence model, shortened) between two points.</summary>
        static void RailingRun(Transform parent, Vector3 a, Vector3 b)
        {
            var d = b - a;
            float L = d.magnitude;
            int n = Mathf.Max(1, Mathf.RoundToInt(L / 1.15f));
            float sx = L / (n * 1.152f);
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg + 90f;
            for (int i = 0; i < n; i++)
            {
                var p = a + d * ((i + 0.5f) / n);
                var g = Spawn("Sketchfab/IronFence/IronFence.fbx", parent, p, yaw, new Vector3(sx, 0.78f, 0.8f), "Railing");
                MakeStatic(g, StaticKind.Prop);
            }
        }
    }
}
