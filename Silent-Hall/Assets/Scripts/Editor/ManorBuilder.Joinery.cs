using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SilentHall.EditorTools
{
    public static partial class ManorBuilder
    {
        static readonly float[] LowerFacadeWindows = { -11.4f, -6.65f, -1.9f, 1.9f, 6.65f, 11.4f };
        static readonly float[] UpperFacadeWindows = { -12.35f, -10.45f, -7.6f, -5.7f, -2.85f, -0.95f, 0.95f, 2.85f, 5.7f, 7.6f, 10.45f, 12.35f };
        static readonly float[] UpperPorticoWindows = { -1.9f, 0f, 1.9f };
        static readonly float[] LowerSideWindows = { -4.275f, -1.425f };
        static readonly float[] UpperSideWindows = { -4.75f, -2.85f, -0.95f };

        static void BuildInteriorFinish(Transform interior)
        {
            var root = Group("InteriorFinish", interior).transform;
            var wood = AssetDatabase.LoadAssetAtPath<Material>(MaterialsDir + "/Floor_Planks.mat");
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            EnsureDir(GeneratedDir);
            foreach (var room in s_Rooms)
            {
                var plaster = new List<CombineInstance>();
                var joinery = new List<CombineInstance>();
                bool upper = room.level == 1;
                void Board(List<CombineInstance> batch, Vector3 pos, Vector3 size)
                {
                    if (Mathf.Min(size.x, size.y, size.z) < 0.001f) return;
                    batch.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(pos, Quaternion.identity, size) });
                }

                void Wall(bool alongX, float line, float start, float end, float inward, float[] windows, bool entry = false)
                {
                    float face = line + inward * 0.055f;
                    void Strip(List<CombineInstance> batch, float a, float b, float bottom, float top, float inset, float depth)
                    {
                        float mid = (a + b) * 0.5f, y = (bottom + top) * 0.5f, axis = face + inset * inward;
                        var pos = alongX ? new Vector3(mid, y, axis) : new Vector3(axis, y, mid);
                        var size = alongX ? new Vector3(b-a, top-bottom, depth) : new Vector3(depth, top-bottom, b-a);
                        Board(batch, pos, size);
                    }
                    var holes = windows.Where(x => x > start && x < end).ToList();
                    if (entry) holes.Add(0f);
                    holes.Sort();
                    float cursor = start;
                    foreach (float center in holes)
                    {
                        bool door = entry && center == 0f;
                        float half = door ? 1.12f : upper ? 0.425f : 0.545f;
                        float a = center-half, b = center+half;
                        float sill = door ? room.Y0 : upper ? 5.54f : 1.70f;
                        float head = door ? 4.35f : upper ? 7.29f : 3.80f;
                        Strip(plaster, cursor, a, room.Y0, room.CeilTop, 0f, 0.045f);
                        Strip(plaster, a, b, room.Y0, sill, 0f, 0.045f);
                        Strip(plaster, a, b, head, room.CeilTop, 0f, 0.045f);
                        if (!door)
                        {
                            Strip(joinery, a-0.045f, a+0.03f, sill, head, 0.02f, 0.10f);
                            Strip(joinery, b-0.03f, b+0.045f, sill, head, 0.02f, 0.10f);
                            Strip(joinery, a-0.07f, b+0.07f, sill-0.048f, sill+0.025f, 0.055f, 0.18f);
                            Strip(joinery, a-0.055f, b+0.055f, head-0.03f, head+0.048f, 0.02f, 0.10f);
                            Strip(joinery, center-0.014f, center+0.014f, sill, head, -0.015f, 0.036f);
                            for (int i = 1; i < 3; i++)
                            {
                                float cross = Mathf.Lerp(sill, head, i/3f);
                                Strip(joinery, a, b, cross-0.013f, cross+0.013f, -0.012f, 0.035f);
                            }
                        }
                        cursor = b;
                    }
                    Strip(plaster, cursor, end, room.Y0, room.CeilTop, 0f, 0.045f);
                    if (entry)
                    {
                        Strip(joinery, start, -1.12f, room.Y0, room.Y0+0.105f, 0.02f, 0.065f);
                        Strip(joinery, 1.12f, end, room.Y0, room.Y0+0.105f, 0.02f, 0.065f);
                    }
                    else Strip(joinery, start, end, room.Y0, room.Y0+0.105f, 0.02f, 0.065f);
                }
                float[] facade = upper ? UpperFacadeWindows : LowerFacadeWindows;
                if (room.z0 == ZBack) Wall(true, room.z0, room.x0, room.x1, 1, facade);
                if (room.z1 == ZFront) Wall(true, room.z1, room.x0, room.x1, -1, facade);
                if (room.z1 == ZFrontProj)
                {
                    Wall(true, room.z1, room.x0, room.x1, -1, upper ? UpperPorticoWindows : LowerFacadeWindows, !upper);
                    Wall(false, room.x0, ZFront, ZFrontProj, 1, System.Array.Empty<float>());
                    Wall(false, room.x1, ZFront, ZFrontProj, -1, System.Array.Empty<float>());
                }
                if (room.x0 == -XOut) Wall(false, room.x0, room.z0, room.z1, 1, upper ? UpperSideWindows : LowerSideWindows);
                if (room.x1 == XOut) Wall(false, room.x1, room.z0, room.z1, -1, upper ? UpperSideWindows : LowerSideWindows);

                void Soffit(float x0, float x1, float z0, float z1)
                {
                    Board(joinery, new Vector3((x0+x1)/2f, room.CeilTop-0.008f, (z0+z1)/2f),
                        new Vector3(x1-x0, 0.012f, z1-z0));
                }
                if (room.id == "Hall")
                {
                    Soffit(room.x0, -StairX, room.z0, room.z1);
                    Soffit(StairX, room.x1, room.z0, room.z1);
                    Soffit(-StairX, StairX, StairFoot, room.z1);
                }
                else Soffit(room.x0, room.x1, room.z0, room.z1);

                // A fascia closes the joint above the panel mouldings, including above interior doors.
                float band = room.CeilTop - room.WallTop;
                float bandY = room.WallTop + band/2f;
                foreach (float x in new[] { room.x0, room.x1 })
                    Board(plaster, new Vector3(x + (x == room.x0 ? 0.045f : -0.045f), bandY, room.Center.z),
                        new Vector3(0.06f, band, room.z1-room.z0));
                foreach (float z in new[] { room.z0, room.z1 })
                    Board(plaster, new Vector3(room.Center.x, bandY, z + (z == room.z0 ? 0.045f : -0.045f)),
                        new Vector3(room.x1-room.x0, band, 0.06f));

                SaveFinishMesh(root, room.id + "_Lining", plaster, room.wall);
                SaveFinishMesh(root, room.id + "_Woodwork", joinery, wood);
            }
        }

        static void SaveFinishMesh(Transform parent, string name, List<CombineInstance> parts, Material material)
        {
            var mesh = new Mesh { name = name };
            mesh.CombineMeshes(parts.ToArray());
            Unwrapping.GenerateSecondaryUVSet(mesh);
            string path = GeneratedDir + "/" + name + ".asset";
            var stored = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (stored == null) AssetDatabase.CreateAsset(mesh, path);
            else
            {
                EditorUtility.CopySerialized(mesh, stored);
                Object.DestroyImmediate(mesh);
                mesh = stored;
            }
            var go = Group(name, parent);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            MakeStatic(go, StaticKind.Architecture);
        }
    }
}
