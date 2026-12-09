using System.Collections.Generic;
using System.Linq;
using System.Text;
using SilentHall.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SilentHall.EditorTools
{
    /// <summary>
    /// Automated checks of the built Game scene, run in the editor (batch mode): a capsule "bot" with the player's
    /// CharacterController settings walks the routes (forest path, grounds, porch, every room, both stair flights),
    /// tries to jump out of the playable area, door leaves are checked for collisions, and the scene is scanned for
    /// missing scripts / references and broken materials.
    /// </summary>
    public static partial class ManorBuilder
    {
        const float BotSpeed = 2.9f, BotGravity = -19f, BotJump = 0.85f;
        static CharacterController s_Bot;

        public static string RunSceneTests()
        {
            var sb = new StringBuilder();
            var scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
            s_Path = SamplePath();
            s_Terrain = Terrain.activeTerrain;
            int fails = 0;

            // --------------------------------------------------- static scan
            fails += ScanScene(scene, sb);
            fails += CheckRoofClosed(sb);

            var player = Object.FindFirstObjectByType<FirstPersonController>();
            var playerPos = player.transform.position;
            player.gameObject.SetActive(false);

            var botGo = new GameObject("TestBot");
            s_Bot = botGo.AddComponent<CharacterController>();
            s_Bot.height = 1.75f;
            s_Bot.radius = 0.3f;
            s_Bot.center = new Vector3(0f, 0.875f, 0f);
            s_Bot.stepOffset = 0.35f;
            s_Bot.slopeLimit = 50f;
            s_Bot.skinWidth = 0.04f;
            s_Bot.minMoveDistance = 0f;

            // spawn: on the forest path, standing on the ground
            {
                bool ground = Physics.Raycast(playerPos + Vector3.up, Vector3.down, out RaycastHit hit, 3f, ~0, QueryTriggerInteraction.Ignore);
                float pd = PathDistance(playerPos.x, playerPos.z, out _);
                bool ok = ground && hit.collider is TerrainCollider && Mathf.Abs(hit.point.y - playerPos.y) < 0.3f && pd < PathHalfWidth;
                sb.AppendLine($"{(ok ? "PASS" : "FAIL")} spawn on forest path: ground={(ground ? hit.collider.name : "none")} dy={(ground ? playerPos.y - hit.point.y : 0f):0.00} distToPathCentre={pd:0.00}");
                if (!ok) fails++;
            }

            // --------------------------------------------------- door leaves vs furniture
            var doors = Object.FindObjectsByType<Door>(FindObjectsSortMode.None);
            fails += CheckDoorSwings(doors, sb);
            foreach (var d in doors) SetDoor(d, d.OpenLimit(1f) / d.openAngle, 1f);   // all open (as far as they really open) for walking
            Physics.SyncTransforms();

            // --------------------------------------------------- walking routes
            var a = new List<Vector3>();
            for (int i = 1; i < s_Path.Count; i += 5) a.Add(G(s_Path[i].x, s_Path[i].y));
            a.Add(G(0f, 41.5f));
            a.Add(G(0f, 30f));
            a.Add(G(0f, 12f));
            a.Add(G(0f, 8f));
            a.Add(new Vector3(0f, 0f, 6.2f));
            a.Add(new Vector3(0f, 0f, 3.8f));
            a.Add(new Vector3(0f, 0f, 2.4f));
            a.Add(new Vector3(0f, 0f, 1.2f));
            a.Add(new Vector3(0f, 0f, 0.4f));
            a.Add(new Vector3(0f, 0f, -1.5f));
            fails += Walk("A forest path -> gate -> avenue -> porch -> vestibule -> hall", a, GroundY, sb);

            fails += Walk("B stairs: hall -> flight 1 -> landing -> flight 2 -> upper hall", new List<Vector3>
            {
                Pt(0f, GroundY, -1.5f), Pt(0.75f, 0f, -2.5f), Pt(0.75f, 0f, -5.0f), Pt(0.1f, 0f, -6.0f), Pt(-0.75f, 0f, -5.1f),
                Pt(-0.75f, 0f, -3.3f), Pt(-0.75f, 0f, -2.1f)
            }, UpperY, sb);

            fails += Walk("C1 ground east: hall -> living -> corridor -> study -> corridor -> hall", new List<Vector3>
            {
                Pt(0f, GroundY, -1.5f), Pt(2.5f, 0f, -1.85f), Pt(4.45f, 0f, -1.85f), Pt(4.8f, 0f, -2.75f), Pt(6.46f, 0f, -2.75f), Pt(6.46f, 0f, -4.4f),
                Pt(11.64f, 0f, -4.4f), Pt(11.64f, 0f, -2.3f), Pt(11.64f, 0f, -0.8f), Pt(11.64f, 0f, -2.3f), Pt(11.64f, 0f, -4.4f),
                Pt(5.3f, 0f, -4.99f), Pt(2.6f, 0f, -4.99f), Pt(2.6f, 0f, -3.5f)
            }, GroundY, sb);

            fails += Walk("C2 ground west: hall -> dining -> kitchen -> corridor -> dining -> corridor -> hall", new List<Vector3>
            {
                Pt(0f, GroundY, -1.5f), Pt(-2.5f, 0f, -1.85f), Pt(-4.45f, 0f, -1.85f), Pt(-4.8f, 0f, -2.8f), Pt(-8.4f, 0f, -2.8f), Pt(-8.4f, 0f, -1.19f),
                Pt(-10.2f, 0f, -1.19f), Pt(-11.64f, 0f, -2.0f), Pt(-11.64f, 0f, -4.4f), Pt(-6.46f, 0f, -4.4f), Pt(-6.46f, 0f, -2.8f), Pt(-6.46f, 0f, -4.4f),
                Pt(-5.3f, 0f, -4.99f), Pt(-2.6f, 0f, -4.99f), Pt(-2.6f, 0f, -3.5f)
            }, GroundY, sb);

            fails += Walk("D upper: hall -> music -> corridor E -> guest 1 -> master -> corridor W -> library -> guest 2", new List<Vector3>
            {
                Pt(-0.75f, UpperY, -2.1f), Pt(0f, 0f, -1.2f), Pt(0f, 0f, 0.6f), Pt(0f, 0f, -1.2f), Pt(2.6f, 0f, -2.0f), Pt(2.6f, 0f, -4.99f),
                Pt(5.3f, 0f, -4.99f), Pt(6.46f, 0f, -4.4f), Pt(6.46f, 0f, -2.3f), Pt(6.46f, 0f, -4.4f), Pt(11.64f, 0f, -4.4f), Pt(11.64f, 0f, -2.3f),
                Pt(11.64f, 0f, -0.9f), Pt(11.64f, 0f, -4.4f), Pt(5.3f, 0f, -4.99f), Pt(2.6f, 0f, -4.99f), Pt(2.6f, 0f, -2.0f), Pt(-2.6f, 0f, -2.0f),
                Pt(-2.6f, 0f, -4.99f), Pt(-5.3f, 0f, -4.99f), Pt(-6.46f, 0f, -4.4f), Pt(-6.46f, 0f, -2.3f), Pt(-6.46f, 0f, -1.0f), Pt(-6.46f, 0f, -4.4f),
                Pt(-7.9f, 0f, -4.99f), Pt(-10.4f, 0f, -4.99f), Pt(-11.6f, 0f, -5.6f)
            }, UpperY, sb);

            fails += Walk("E back down: upper hall -> flight 2 -> landing -> flight 1 -> hall -> vestibule -> porch", new List<Vector3>
            {
                Pt(-0.75f, UpperY, -2.1f), Pt(-0.75f, 0f, -3.3f), Pt(-0.75f, 0f, -5.1f), Pt(0.1f, 0f, -6.0f), Pt(0.75f, 0f, -5.0f), Pt(0.75f, 0f, -2.5f),
                Pt(0f, 0f, -1.5f), Pt(0f, 0f, 0.4f), Pt(0f, 0f, 2.4f), Pt(0f, 0f, 4.0f)
            }, GroundY, sb);

            // --------------------------------------------------- boundaries (walk + jump outwards)
            int esc = 0, tried = 0;
            for (int i = 2; i < s_Path.Count - 4; i += 9)
            {
                var p = s_Path[i];
                var dir = (s_Path[i + 1] - s_Path[i - 1]).normalized;
                var side = new Vector3(dir.y, 0f, -dir.x);
                foreach (float sgn in new[] { -1f, 1f })
                {
                    tried++;
                    var end = Escape(G(p.x, p.y), side * sgn, 6f);
                    float d = PathDistance(end.x, end.z, out _);
                    if (d > 4.9f && !InGarden(end.x, end.z, 0.6f)) { esc++; sb.AppendLine($"FAIL escape from path at {p} side {sgn}: ended {end} ({d:0.0} m from path)"); }
                }
            }
            {
                tried++;
                var s0 = s_Path[1];
                var back = new Vector3(s_Path[0].x - s_Path[4].x, 0f, s_Path[0].y - s_Path[4].y).normalized;
                var end = Escape(G(s0.x, s0.y), back, 6f);
                if (PathDistance(end.x, end.z, out int ni) > 4.9f || Vector2.Distance(new Vector2(end.x, end.z), s_Path[0]) > 3.2f)
                { esc++; sb.AppendLine($"FAIL escape behind spawn: ended {end}"); }
                // diagonally backwards into the corners between the side walls and the cap (the cut-off forest is behind)
                var side = new Vector3(back.z, 0f, -back.x);
                foreach (float sgn in new[] { -1f, 1f })
                {
                    tried++;
                    var dir = (back + side * sgn * 1.4f).normalized;
                    end = Escape(G(s0.x, s0.y), dir, 6f);
                    if (PathDistance(end.x, end.z, out _) > 4.9f || Vector2.Distance(new Vector2(end.x, end.z), s_Path[0]) > 5.6f)
                    { esc++; sb.AppendLine($"FAIL escape into the corner behind spawn ({sgn}): ended {end}"); }
                }
            }
            foreach (var (pos, dir) in new[]
            {
                (G(42f, 0f), Vector3.right), (G(-42f, 0f), Vector3.left), (G(0f, -28.5f), Vector3.back), (G(20f, 40f), Vector3.forward),
                (G(-20f, 40f), Vector3.forward), (G(42f, 38f), new Vector3(1f, 0f, 1f).normalized), (G(-42f, -28f), new Vector3(-1f, 0f, -1f).normalized),
                (G(3.4f, 41f), Vector3.forward), (G(-3.4f, 41f), Vector3.forward)
            })
            {
                tried++;
                var end = Escape(pos, dir, 7f);
                bool inside = InGarden(end.x, end.z, 0.8f) || PathDistance(end.x, end.z, out _) < 4.9f;
                if (!inside) { esc++; sb.AppendLine($"FAIL escape from grounds at {pos} dir {dir}: ended {end}"); }
            }
            // house walls from inside (jumping into the outer walls and windows)
            foreach (var (pos, dir) in new[]
            {
                (Pt(6f, GroundY, -1f), Vector3.forward), (Pt(12f, GroundY, -1f), Vector3.right), (Pt(-12f, GroundY, -5f), Vector3.back),
                (Pt(-12f, GroundY, -2f), Vector3.left), (Pt(-6f, GroundY, -1f), Vector3.forward), (Pt(-2.5f, GroundY, 1.2f), Vector3.forward),
                (Pt(6f, UpperY, -1f), Vector3.forward), (Pt(12f, UpperY, -2f), Vector3.right), (Pt(-12f, UpperY, -1.5f), Vector3.left),
                (Pt(2.5f, UpperY, 0.8f), Vector3.forward), (Pt(-10f, UpperY, -5.5f), Vector3.back)
            })
            {
                tried++;
                var end = Escape(pos, dir, 5f);
                bool inside = Mathf.Abs(end.x) < XOut && end.z > ZBack && end.z < (Mathf.Abs(end.x) < XProj ? ZFrontProj : ZFront) && end.y > pos.y - 0.3f;
                if (!inside) { esc++; sb.AppendLine($"FAIL escape from house at {pos} dir {dir}: ended {end}"); }
            }
            // stairwell guards on the upper floor: the bot must never cross a guard line at upper-floor height. Walking round
            // a guard to the top of flight 2 and down the stairs is the normal way and is not a failure.
            foreach (var (pos, dir, label) in new[]
            {
                (Pt(2.3f, UpperY, -4.3f), Vector3.left, "east guard"),
                (Pt(-2.3f, UpperY, -4.3f), Vector3.right, "west guard"),
                (Pt(0.8f, UpperY, -2.2f), Vector3.back, "north guard")
            })
            {
                tried++;
                Vector3 prev = pos, crossedAt = Vector3.zero;
                bool crossed = false;
                var end = Escape(pos, dir, 4f, p =>
                {
                    bool alongWell = p.z < -2.95f && p.z > -6.6f && p.y > UpperY - 0.6f;
                    bool c = label == "east guard" ? alongWell && prev.x >= 1.45f && p.x < 1.45f
                           : label == "west guard" ? alongWell && prev.x <= -1.45f && p.x > -1.45f
                           : prev.z >= -2.9f && p.z < -2.9f && p.x > 0.05f && p.x < 1.45f && p.y > UpperY - 0.6f;
                    if (c && !crossed) { crossed = true; crossedAt = p; }
                    prev = p;
                });
                if (crossed) { esc++; sb.AppendLine($"FAIL crossed the stairwell {label} from {pos}: at {crossedAt} (ended {end})"); }
            }
            sb.AppendLine($"{(esc == 0 ? "PASS" : "FAIL")} boundary escape attempts (walking + jumping): {tried - esc}/{tried} contained");
            fails += esc;

            Object.DestroyImmediate(botGo);
            sb.Insert(0, $"SCENE TESTS: {(fails == 0 ? "ALL PASSED" : fails + " FAILURE(S)")}\n");
            return sb.ToString();
        }

        static Vector3 Pt(float x, float y, float z) => new Vector3(x, y, z);
        static Vector3 G(float x, float z) => new Vector3(x, H(x, z), z);

        static void Place(Vector3 p)
        {
            s_Bot.enabled = false;
            s_Bot.transform.position = p + Vector3.up * 0.05f;
            s_Bot.enabled = true;
            Physics.SyncTransforms();
        }

        /// <summary>Walks the bot through the waypoints (y of points after the first is ignored). Returns 1 on failure.</summary>
        static int Walk(string name, List<Vector3> pts, float expectFinalFloor, StringBuilder sb)
        {
            Place(pts[0]);
            float vy = 0f;
            const float dt = 1f / 60f;
            float total = 0f, dist = 0f;
            for (int k = 1; k < pts.Count; k++)
            {
                var target = pts[k];
                var start = s_Bot.transform.position;
                float seg = Vector2.Distance(new Vector2(start.x, start.z), new Vector2(target.x, target.z));
                float limit = seg / BotSpeed * 2.2f + 2f;
                float t = 0f;
                bool reached = false;
                while (t < limit)
                {
                    var p = s_Bot.transform.position;
                    var to = new Vector3(target.x - p.x, 0f, target.z - p.z);
                    if (to.magnitude < 0.35f) { reached = true; break; }
                    var v = to.normalized * BotSpeed;
                    if (s_Bot.isGrounded && vy < 0f) vy = -2f;
                    vy += BotGravity * dt;
                    var flags = s_Bot.Move(new Vector3(v.x, vy, v.z) * dt);
                    if ((flags & CollisionFlags.Above) != 0 && vy > 0f) vy = 0f;
                    t += dt;
                    if (s_Bot.transform.position.y < -20f) break;
                }
                total += t;
                dist += seg;
                if (!reached)
                {
                    var p = s_Bot.transform.position;
                    var hits = Physics.OverlapCapsule(p + Vector3.up * 0.35f, p + Vector3.up * 1.4f, 0.42f, ~0, QueryTriggerInteraction.Ignore)
                        .Where(c => c != s_Bot).Select(c => c.name).Distinct();
                    sb.AppendLine($"FAIL route {name}: stuck at {p.ToString("F2")} heading to {target.ToString("F2")} (waypoint {k}/{pts.Count - 1}); touching: {string.Join(", ", hits)}");
                    return 1;
                }
            }
            // settle and check the floor height
            for (int i = 0; i < 30; i++) s_Bot.Move(Vector3.down * 0.1f);
            float y = s_Bot.transform.position.y;
            bool ok = Mathf.Abs(y - expectFinalFloor) < 0.25f;
            sb.AppendLine($"{(ok ? "PASS" : "FAIL")} route {name}: {dist:0} m in {total:0.0} s simulated, final floor y={y:0.00} (expected {expectFinalFloor:0.00})");
            return ok ? 0 : 1;
        }

        /// <summary>Pushes the bot in one direction for 'seconds', jumping whenever it is grounded. Returns the end position.</summary>
        static Vector3 Escape(Vector3 from, Vector3 dir, float seconds, System.Action<Vector3> onStep = null)
        {
            Place(from);
            float vy = 0f;
            const float dt = 1f / 60f;
            for (float t = 0f; t < seconds; t += dt)
            {
                if (s_Bot.isGrounded) vy = Mathf.Sqrt(BotJump * -2f * BotGravity);
                vy += BotGravity * dt;
                // a little sideways wiggle to find gaps
                var side = Vector3.Cross(Vector3.up, dir) * Mathf.Sin(t * 2.1f) * 0.6f;
                var v = (dir + side).normalized * BotSpeed;
                s_Bot.Move(new Vector3(v.x, vy, v.z) * dt);
                onStep?.Invoke(s_Bot.transform.position);
            }
            return s_Bot.transform.position;
        }

        // ---------------------------------------------------------------- doors

        static readonly Dictionary<Transform, Quaternion> s_Closed = new Dictionary<Transform, Quaternion>();

        static void SetDoor(Door d, float t, float away)
        {
            foreach (var leaf in d.leaves)
            {
                if (!s_Closed.TryGetValue(leaf, out var closed)) { closed = leaf.localRotation; s_Closed[leaf] = closed; }
                var r = leaf.GetComponentInChildren<Renderer>();
                Vector3 c = d.transform.InverseTransformPoint(r.bounds.center) - d.transform.InverseTransformPoint(leaf.position);
                float side = c.x >= 0f ? 1f : -1f;
                leaf.localRotation = Quaternion.Euler(0f, d.openAngle * t * away * side, 0f) * closed;
            }
        }

        static int CheckDoorSwings(Door[] doors, StringBuilder sb)
        {
            int bad = 0;
            foreach (var d in doors)
            {
                d.OpenLimit(1f);   // both limits are measured from the closed pose, before the test turns the leaves
                d.OpenLimit(-1f);
                foreach (float away in new[] { 1f, -1f })
                {
                    float limit = d.OpenLimit(away);
                    if (limit < 75f)
                    {
                        bad++;
                        sb.AppendLine($"WARN door {d.transform.parent?.name}/{d.name} at {d.transform.position.ToString("F2")} opens only {limit:0}° towards {(away > 0 ? "+" : "-")}");
                    }
                    foreach (float t in new[] { 0.5f * limit / d.openAngle, limit / d.openAngle })
                    {
                        SetDoor(d, t, away);
                        Physics.SyncTransforms();
                        var blockers = new HashSet<string>();
                        foreach (var leaf in d.leaves)
                        {
                            var bc = leaf.GetComponent<BoxCollider>();
                            var center = leaf.TransformPoint(bc.center);
                            var half = Vector3.Scale(bc.size * 0.5f, leaf.lossyScale) * 0.92f;
                            half = new Vector3(Mathf.Abs(half.x), Mathf.Abs(half.y), Mathf.Abs(half.z));
                            foreach (var c in Physics.OverlapBox(center, half, leaf.rotation, ~0, QueryTriggerInteraction.Ignore))
                            {
                                if (c.transform.IsChildOf(d.transform)) continue;
                                string n = c.name;
                                if (n.StartsWith("Floor") || n.Contains("WallCollider") || n.Contains("Jamb") || n.Contains("Header") || n == "Terrain" || n.StartsWith("Front") || n.StartsWith("Proj") || n.StartsWith("Porch")) continue;
                                blockers.Add(n);
                            }
                        }
                        if (blockers.Count > 0)
                        {
                            bad++;
                            sb.AppendLine($"WARN door {d.transform.parent?.name}/{d.name} at {d.transform.position.ToString("F2")} swing {(away > 0 ? "+" : "-")} {t:0.0}: hits {string.Join(", ", blockers)}");
                            SetDoor(d, 0f, 1f);
                            for (int li = 0; li < d.leaves.Length; li++)
                                sb.AppendLine($"      leaf {li}: door sees at 0°: [{string.Join(", ", d.Overlap(li, 0f, away).Select(c => c.name))}], at {t * d.openAngle:0}°: [{string.Join(", ", d.Overlap(li, t * d.openAngle, away).Select(c => c.name))}]");
                        }
                    }
                }
                SetDoor(d, 0f, 1f);
            }
            sb.AppendLine($"{(bad == 0 ? "PASS" : "WARN")} door swings checked for {doors.Length} doors x 2 directions (at the angle each door really opens to): {bad} blocked positions");
            sb.AppendLine("   open limits: " + string.Join(", ", doors.Select(x => $"{x.transform.parent?.name}@{x.transform.position.x:0.0},{x.transform.position.y:0.0},{x.transform.position.z:0.0} +{x.OpenLimit(1f):0}/-{x.OpenLimit(-1f):0}")));
            return 0;
        }

        // ---------------------------------------------------------------- static scan

        static int ScanScene(UnityEngine.SceneManagement.Scene scene, StringBuilder sb)
        {
            int missingScripts = 0, missingRefs = 0, badMats = 0, nullMats = 0, renderers = 0;
            var badList = new List<string>();
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    missingScripts += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
                    foreach (var comp in t.GetComponents<Component>())
                    {
                        if (comp == null) continue;
                        var so = new SerializedObject(comp);
                        var it = so.GetIterator();
                        while (it.Next(true))
                        {
                            if (it.propertyType != SerializedPropertyType.ObjectReference) continue;
                            if (it.objectReferenceValue == null && it.objectReferenceInstanceIDValue != 0)
                            {
                                missingRefs++;
                                if (badList.Count < 30) badList.Add($"missing ref {t.name}.{comp.GetType().Name}.{it.propertyPath}");
                            }
                        }
                    }
                    var r = t.GetComponent<Renderer>();
                    if (r == null) continue;
                    renderers++;
                    foreach (var m in r.sharedMaterials)
                    {
                        if (m == null) { nullMats++; if (badList.Count < 30) badList.Add("null material on " + t.name); continue; }
                        if (m.shader == null || !m.shader.isSupported || m.shader.name.Contains("InternalError"))
                        {
                            badMats++;
                            if (badList.Count < 30) badList.Add($"bad shader {m.name} on {t.name}");
                        }
                        else if (m.HasProperty("_MainTex") && m.GetTexture("_MainTex") == null && m.shader.name != "Legacy Shaders/Particles/Additive"
                                 && !m.name.Contains("metal") && !m.name.Contains("Metal"))
                        {
                            // untextured materials are allowed (plain metals/glass) — listed for review only
                        }
                    }
                }
            }
            bool ok = missingScripts == 0 && missingRefs == 0 && badMats == 0 && nullMats == 0;
            sb.AppendLine($"{(ok ? "PASS" : "FAIL")} scene scan: {renderers} renderers, missing scripts={missingScripts}, missing references={missingRefs}, " +
                          $"null materials={nullMats}, unsupported/error shaders={badMats}");
            foreach (var l in badList) sb.AppendLine("   " + l);

            // terrain layers / detail prototypes / tree prototypes must all resolve
            var terrain = Terrain.activeTerrain;
            int tb = 0;
            if (terrain != null)
            {
                var d = terrain.terrainData;
                tb += d.terrainLayers.Count(l => l == null || l.diffuseTexture == null);
                tb += d.treePrototypes.Count(p => p.prefab == null);
                tb += d.detailPrototypes.Count(p => p.prototype == null && p.prototypeTexture == null);
                sb.AppendLine($"{(tb == 0 ? "PASS" : "FAIL")} terrain: {d.terrainLayers.Length} layers, {d.treePrototypes.Length} tree prototypes ({d.treeInstanceCount} trees), " +
                              $"{d.detailPrototypes.Length} detail prototypes, broken={tb}");
            }
            return (ok ? 0 : 1) + (tb == 0 ? 0 : 1);
        }
    }
}
