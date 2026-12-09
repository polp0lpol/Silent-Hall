using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SilentHall.EditorTools
{
    /// <summary>
    /// Roof covering of the mansion. Mansion.fbx (Sketchfab "Abandoned Mansion" export, 17 parts: Object_2 .. Object_20
    /// without Object_6 and Object_19) does not contain the roofing of the source model: the slate slopes of the main
    /// block, of the portico cross-gable and of the two front dormers, and the two ridge chimneys are absent from both
    /// versions of the file in git. What it does contain is the frame they sat in: the raking cornices of both gables and
    /// of the portico pediment, the ridge caps, the eave cornices and the dormer cheeks and pediments. The covering is
    /// rebuilt here on those measured lines and textured from the model's own tile atlas, which still holds the slate
    /// islands of the missing slopes (main strip u 0..0.32 with the leaf litter along the eave, the portico trapezoid
    /// with the valley edge, the small dormer pentagon and the chimney brickwork).
    /// </summary>
    public static partial class ManorBuilder
    {
        const string RoofMeshPath = GeneratedDir + "/MansionRoof.asset";
        const string TileMaterialPath = TP + "Sketchfab/AbandonedMansion/materials/Mansion_tile.mat";

        // Measured on Mansion.fbx (tops of the raking cornices, ridge caps and eave cornices).
        const float RoofSink = 0.03f;                       // covering sits this far under the rake / cornice tops
        const float RakeApexY = 11.88f, CorniceTopY = 9.31f;
        const float RidgeZ = -2.85f;                        // main ridge; eaves at ZBack / ZFront, 3.8 m either side
        const float GableX = 14.68f;                        // the raking cornice tops span |x| 14.65 .. 14.85
        const float RidgeCapX0 = -14.44f, RidgeCapX1 = 14.63f, RidgeCapHalf = 0.148f, RidgeCapEdgeY = 11.80f;
        const float PorticoApexY = 11.40f, PorticoPitch = 0.48f, PorticoFrontZ = 5.10f;
        const float CrossCapZ0 = -2.0f, CrossCapZ1 = 4.96f, CrossCapEdgeY = 11.33f;
        const float DormerX = 9f, DormerApexY = 11.41f, DormerPitch = 0.5f, DormerHalf = 0.76f, DormerFrontZ = 1.40f;
        // the main slate strip runs from the gable (v 0) to the middle of the house (v 1) and keeps the chimney footprint
        // of the source model at v 0.200..0.240, u 0.247..0.32 (ridge): stacks 0.58 m along the ridge, astride it
        const float ChimneyX = 11.48f, ChimneyHalfX = 0.31f, ChimneyHalfZ = 0.88f;

        const float AtlasMetres = 14.6f;                    // 2048 px tile atlas at the source model's 140 px/m

        static float RoofTopY => RakeApexY - RoofSink;
        static float RoofEaveY => CorniceTopY - RoofSink;
        static float MainPitch => (RoofTopY - RoofEaveY) / (ZFront - RidgeZ);
        static float MainY(float z) => RoofTopY - MainPitch * Mathf.Abs(z - RidgeZ);
        /// <summary>Front-slope z at which a surface of height y meets the main roof (valley line).</summary>
        static float MainFrontZ(float y) => RidgeZ + (RoofTopY - y) / MainPitch;
        static float PorticoTopY => PorticoApexY - RoofSink;
        static float PorticoEaveX => (PorticoTopY - RoofEaveY) / PorticoPitch;
        static float PorticoY(float x) => PorticoTopY - PorticoPitch * Mathf.Abs(x);

        sealed class RoofMesh
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> t = new List<int>();

            /// <summary>Convex polygon, turned so that its normal points to the 'outward' side.</summary>
            public void Poly(Vector3 outward, Vector3[] p, Vector2[] q)
            {
                var n = Vector3.Cross(p[1] - p[0], p[2] - p[0]);
                if (Vector3.Dot(n, outward) < 0f) { System.Array.Reverse(p); System.Array.Reverse(q); }
                int b = v.Count;
                v.AddRange(p);
                uv.AddRange(q);
                for (int i = 1; i < p.Length - 1; i++) { t.Add(b); t.Add(b + i); t.Add(b + i + 1); }
            }

            /// <summary>Axis-aligned box faces (any of +x,-x,+y,-y,+z,-z), texture mapped by world size from 'uv0'.</summary>
            public void Box(Vector3 min, Vector3 max, Vector2 uv0, string faces, float metres = AtlasMetres)
            {
                var s = max - min;
                Vector2 U(float a, float b) => uv0 + new Vector2(a, b) / metres;
                if (faces.Contains("+x")) Poly(Vector3.right, new[] { new Vector3(max.x, min.y, min.z), new Vector3(max.x, min.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, max.y, min.z) },
                    new[] { U(0, 0), U(s.z, 0), U(s.z, s.y), U(0, s.y) });
                if (faces.Contains("-x")) Poly(Vector3.left, new[] { new Vector3(min.x, min.y, max.z), new Vector3(min.x, min.y, min.z), new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z) },
                    new[] { U(0, 0), U(s.z, 0), U(s.z, s.y), U(0, s.y) });
                if (faces.Contains("+z")) Poly(Vector3.forward, new[] { new Vector3(max.x, min.y, max.z), new Vector3(min.x, min.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z) },
                    new[] { U(0, 0), U(s.x, 0), U(s.x, s.y), U(0, s.y) });
                if (faces.Contains("-z")) Poly(Vector3.back, new[] { new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(min.x, max.y, min.z) },
                    new[] { U(0, 0), U(s.x, 0), U(s.x, s.y), U(0, s.y) });
                if (faces.Contains("+y")) Poly(Vector3.up, new[] { new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, max.y, max.z), new Vector3(min.x, max.y, max.z) },
                    new[] { U(0, 0), U(s.x, 0), U(s.x, s.z), U(0, s.z) });
                if (faces.Contains("-y")) Poly(Vector3.down, new[] { new Vector3(min.x, min.y, max.z), new Vector3(max.x, min.y, max.z), new Vector3(max.x, min.y, min.z), new Vector3(min.x, min.y, min.z) },
                    new[] { U(0, 0), U(s.x, 0), U(s.x, s.z), U(0, s.z) });
            }

            /// <summary>Upright open cylinder with a top disc.</summary>
            public void Pot(Vector3 bottom, float r, float h, Vector2 sideUv, Vector2 topUv, int seg = 10)
            {
                for (int i = 0; i < seg; i++)
                {
                    float a0 = i * Mathf.PI * 2f / seg, a1 = (i + 1) * Mathf.PI * 2f / seg;
                    var d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * r;
                    var d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * r;
                    float u0 = sideUv.x + r * a0 / AtlasMetres, u1 = sideUv.x + r * a1 / AtlasMetres;
                    Poly((d0 + d1).normalized, new[] { bottom + d0, bottom + d1, bottom + d1 + Vector3.up * h, bottom + d0 + Vector3.up * h },
                        new[] { new Vector2(u0, sideUv.y), new Vector2(u1, sideUv.y), new Vector2(u1, sideUv.y + h / AtlasMetres), new Vector2(u0, sideUv.y + h / AtlasMetres) });
                }
                var top = new Vector3[seg];
                var tq = new Vector2[seg];
                for (int i = 0; i < seg; i++)
                {
                    float a = i * Mathf.PI * 2f / seg;
                    top[i] = bottom + new Vector3(Mathf.Cos(a) * r, h - 0.03f, Mathf.Sin(a) * r);
                    tq[i] = topUv;
                }
                Poly(Vector3.up, top, tq);
            }
        }

        /// <summary>Builds the roof covering on the Mansion model and returns the new object (lightmapped architecture).</summary>
        static GameObject BuildManorRoof(Transform parent)
        {
            var m = new RoofMesh();
            float G = GableX, eave = RoofEaveY, top = RoofTopY, px = PorticoEaveX;
            float slope = Mathf.Sqrt(1f + MainPitch * MainPitch);
            const float under = 0.06f;                       // eave edges run on under the cornice tops

            // main slopes: u from the eave (leaf litter) to the ridge, v from the gable to the middle, mirrored at x = 0
            float MainV(float x) => 0.003f + (1f - Mathf.Abs(x) / G) * 0.995f;
            Vector2 MainUv(float x, float z) => new Vector2(0.008f + (3.8f - Mathf.Abs(z - RidgeZ)) * slope / AtlasMetres, MainV(x));
            Vector3 P(float x, float z) => new Vector3(x, MainY(z), z);
            void MainQuad(float x0, float x1, float z0, float z1)
            {
                var p = new[] { P(x0, z0), P(x1, z0), P(x1, z1), P(x0, z1) };
                m.Poly(Vector3.up, p, new[] { MainUv(x0, z0), MainUv(x1, z0), MainUv(x1, z1), MainUv(x0, z1) });
            }
            float zb = ZBack - under, zf = ZFront + under;
            MainQuad(-G, 0f, zb, RidgeZ);
            MainQuad(0f, G, zb, RidgeZ);
            MainQuad(-G, -px, RidgeZ, zf);
            MainQuad(px, G, RidgeZ, zf);
            // behind the portico the front slope only runs down to the valleys
            float zValley = MainFrontZ(PorticoTopY);
            foreach (float s in new[] { -1f, 1f })
            {
                var p = new[] { P(0f, RidgeZ), P(s * px, RidgeZ), P(s * px, ZFront), new Vector3(0f, PorticoTopY, zValley) };
                m.Poly(Vector3.up, p, new[] { MainUv(0f, RidgeZ), MainUv(px, RidgeZ), MainUv(px, ZFront), MainUv(0f, zValley) });
            }

            // portico cross-gable: from the pediment rake back to the valleys (atlas trapezoid, ridge at u 0.322)
            foreach (float s in new[] { -1f, 1f })
            {
                Vector2 Uv(float x, float z) => new Vector2(0.322f + Mathf.Abs(x) / px * 0.286f, 0.505f + (PorticoFrontZ - z) / (PorticoFrontZ - zValley) * 0.445f);
                var p = new[] { new Vector3(0f, PorticoTopY, PorticoFrontZ), new Vector3(s * px, eave, PorticoFrontZ), new Vector3(s * px, eave, ZFront), new Vector3(0f, PorticoTopY, zValley) };
                m.Poly(Vector3.up, p, new[] { Uv(0f, PorticoFrontZ), Uv(px, PorticoFrontZ), Uv(px, ZFront), Uv(0f, zValley) });
            }

            // dormers: small gables from the dormer pediment back to the front slope, and the window behind the frame
            foreach (float cx in new[] { -DormerX, DormerX })
            {
                float dTop = DormerApexY - 0.02f, dEave = dTop - DormerPitch * DormerHalf;
                float zRidge = MainFrontZ(dTop), zEave = MainFrontZ(dEave);
                foreach (float s in new[] { -1f, 1f })
                {
                    Vector2 Uv(float dx, float z) => new Vector2(0.376f + s * Mathf.Abs(dx) / DormerHalf * 0.052f, 0.24f + (DormerFrontZ - z) / (DormerFrontZ - zRidge) * 0.228f);
                    var p = new[] { new Vector3(cx, dTop, DormerFrontZ), new Vector3(cx + s * DormerHalf, dEave, DormerFrontZ), new Vector3(cx + s * DormerHalf, dEave, zEave), new Vector3(cx, dTop, zRidge) };
                    m.Poly(Vector3.up, p, new[] { Uv(0f, DormerFrontZ), Uv(DormerHalf, DormerFrontZ), Uv(DormerHalf, zEave), Uv(0f, zRidge) });
                }
                m.Poly(Vector3.forward, new[] { new Vector3(cx - 0.62f, 9.52f, 1.31f), new Vector3(cx + 0.62f, 9.52f, 1.31f), new Vector3(cx + 0.62f, 10.92f, 1.31f), new Vector3(cx - 0.62f, 10.92f, 1.31f) },
                    new[] { new Vector2(0.445f, 0.21f), new Vector2(0.665f, 0.21f), new Vector2(0.665f, 0.49f), new Vector2(0.445f, 0.49f) });
            }

            // the ridge caps of the model stand a few cm proud of the covering: close the slot under their edges
            foreach (float s in new[] { -1f, 1f })
            {
                float z = RidgeZ + s * (RidgeCapHalf - 0.004f);
                float y0 = MainY(z) - 0.01f, y1 = RidgeCapEdgeY + 0.01f;
                foreach (var (x0, x1) in new[] { (RidgeCapX0, 0f), (0f, RidgeCapX1) })
                    m.Poly(new Vector3(0f, 0f, s), new[] { new Vector3(x0, y0, z), new Vector3(x1, y0, z), new Vector3(x1, y1, z), new Vector3(x0, y1, z) },
                        new[] { new Vector2(0.30f, MainV(x0)), new Vector2(0.30f, MainV(x1)), new Vector2(0.305f, MainV(x1)), new Vector2(0.305f, MainV(x0)) });
                float x = s * (RidgeCapHalf - 0.004f);
                float cy0 = PorticoY(x) - 0.01f, cy1 = CrossCapEdgeY + 0.01f;
                m.Poly(new Vector3(s, 0f, 0f), new[] { new Vector3(x, cy0, CrossCapZ0), new Vector3(x, cy0, CrossCapZ1), new Vector3(x, cy1, CrossCapZ1), new Vector3(x, cy1, CrossCapZ0) },
                    new[] { new Vector2(0.33f, 0.95f), new Vector2(0.33f, 0.52f), new Vector2(0.335f, 0.52f), new Vector2(0.335f, 0.95f) });
            }

            // ridge chimneys: brick stack astride the ridge, stone cap and three pots
            foreach (float cx in new[] { -ChimneyX, ChimneyX })
            {
                const float hx = ChimneyHalfX, hz = ChimneyHalfZ, yTop = 13.15f, capH = 0.15f, capOver = 0.07f;
                float yBase = MainY(RidgeZ + hz) - 0.25f;
                // brickwork of the source chimney: atlas u 0.325..0.425, v 0.07..
                m.Box(new Vector3(cx - hx, yBase, RidgeZ - hz), new Vector3(cx + hx, yTop, RidgeZ + hz), new Vector2(0.325f, 0.07f), "+x -x +z -z", 2f * hz / 0.1f);
                m.Box(new Vector3(cx - hx - capOver, yTop, RidgeZ - hz - capOver), new Vector3(cx + hx + capOver, yTop + capH, RidgeZ + hz + capOver), new Vector2(0.20f, 0.60f), "+x -x +z -z +y -y");
                foreach (float dz in new[] { -0.5f, 0f, 0.5f })
                    m.Pot(new Vector3(cx, yTop + capH, RidgeZ + dz), 0.11f, 0.42f, new Vector2(0.345f, 0.10f), new Vector2(0.15f, 0.55f));
            }

            // rewrite the stored asset in place (CopySerialized onto it leaves the old geometry on the GPU until a reload)
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(RoofMeshPath);
            bool create = mesh == null;
            if (create) mesh = new Mesh { name = "MansionRoof" };
            else mesh.Clear();
            mesh.SetVertices(m.v);
            mesh.SetUVs(0, m.uv);
            mesh.SetTriangles(m.t, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            Unwrapping.GenerateSecondaryUVSet(mesh);
            if (create) AssetDatabase.CreateAsset(mesh, RoofMeshPath);
            else EditorUtility.SetDirty(mesh);

            var go = Group("MansionRoof", parent);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            FitRoof(go);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(TileMaterialPath);
            if (mr.sharedMaterial == null) throw new System.Exception("Missing material: " + TileMaterialPath);
            MakeStatic(go, StaticKind.Architecture, 0.4f);
            // the covering is a single surface: let both sides cast and block light
            mr.shadowCastingMode = ShadowCastingMode.TwoSided;
            DoubleSidedGI(go);
            return go;
        }

        static void FitRoof(GameObject roof)
        {
            roof.AddComponent<MeshCollider>().sharedMesh = roof.GetComponent<MeshFilter>().sharedMesh;
            // A thin eave-to-eave lid stops the capsule approaching the one-sided slopes from below.
            const float depth = 0.2f;
            Box(roof.transform, "Attic ceiling", new Vector3(0f, UpperCeilTop + depth / 2f, (ZFront + ZBack) / 2f),
                new Vector3(XOut * 2f, depth, ZFront - ZBack));
            Box(roof.transform, "Portico ceiling", new Vector3(0f, UpperCeilTop + depth / 2f, (PorticoFrontZ + ZFront) / 2f),
                new Vector3(XProj * 2f, depth, PorticoFrontZ - ZFront));
        }

        /// <summary>
        /// Scene test: looking straight down on the house, every point of the main block and of the portico must meet an
        /// upward-facing surface at roof height (no sky-open attic, no slot along the ridges, valleys or eaves).
        /// </summary>
        static int CheckRoofClosed(StringBuilder sb)
        {
            var manor = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .FirstOrDefault(t => t.name == "Manor" && t.parent == null);
            var tmp = new GameObject("RoofTestColliders");
            var cols = new List<MeshCollider>();
            bool back = Physics.queriesHitBackfaces;
            bool hasRoof = false;
            int bad = 0, n = 0;
            string first = null;
            try
            {
                Physics.queriesHitBackfaces = false;
                if (manor != null)
                    foreach (var mf in manor.GetComponentsInChildren<MeshFilter>())
                    {
                        bool mansion = mf.name.StartsWith("M_Object_") && mf.name.EndsWith("_LOD0");
                        if (!mansion && mf.name != "MansionRoof") continue;
                        var go = new GameObject(mf.name);
                        go.transform.SetParent(tmp.transform, false);
                        go.transform.SetPositionAndRotation(mf.transform.position, mf.transform.rotation);
                        go.transform.localScale = mf.transform.lossyScale;
                        var mc = go.AddComponent<MeshCollider>();
                        mc.sharedMesh = mf.sharedMesh;
                        cols.Add(mc);
                    }
                Physics.SyncTransforms();
                hasRoof = cols.Any(c => c.name == "MansionRoof");
                void Probe(float x, float z)
                {
                    n++;
                    float best = float.NegativeInfinity;
                    foreach (var c in cols)
                        if (c.Raycast(new Ray(new Vector3(x, 30f, z), Vector3.down), out var hit, 40f) && hit.point.y > best) best = hit.point.y;
                    if (best >= 9.2f) return;
                    bad++;
                    if (first == null) first = $"({x:0.00}, {z:0.00}) top {(float.IsNegativeInfinity(best) ? "none" : best.ToString("0.00"))}";
                }
                for (float x = -14.4f; x <= 14.41f; x += 0.3f)
                    for (float z = ZBack + 0.1f; z <= ZFront - 0.05f; z += 0.2f) Probe(x, z);
                for (float x = -3.8f; x <= 3.81f; x += 0.2f)
                    for (float z = ZFront + 0.05f; z <= 5.0f; z += 0.2f) Probe(x, z);
            }
            finally
            {
                Physics.queriesHitBackfaces = back;
                Object.DestroyImmediate(tmp);
            }
            bool ok = hasRoof && bad == 0;
            sb.AppendLine($"{(ok ? "PASS" : "FAIL")} roof closed over the house: {n - bad}/{n} points covered at roof height{(first != null ? ", first open point " + first : "")}{(hasRoof ? "" : ", no MansionRoof")}");
            return ok ? 0 : 1;
        }
    }
}
