using System.Collections.Generic;
using SilentHall.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SilentHall.EditorTools
{
    public static partial class ManorBuilder
    {
        static readonly Color WarmLight = new Color(1f, 0.74f, 0.5f);
        static readonly Color CandleLight = new Color(1f, 0.66f, 0.38f);

        static Transform s_Furn;
        static Transform s_Lights;

        // Asset shortcuts
        const string PH = "PolyHaven/";
        static string Ph(string n) => PH + n + "/" + n + ".fbx";

        static float WallYaw(char wall) => wall == 'B' ? 0f : wall == 'F' ? 180f : wall == 'L' ? 90f : 270f;

        /// <summary>Places a model with its back against a room wall. 'along' is the world coordinate along that wall.</summary>
        static GameObject W(Room r, char wall, float along, string asset, float yOff = 0f, float gap = 0.03f, float yawExtra = 0f,
            float scale = 1f, StaticKind kind = StaticKind.Prop, bool collider = true)
        {
            var b = LocalBounds(asset);
            float yaw = WallYaw(wall) + yawExtra;
            // depth of the object measured from its pivot to its back (local -Z, or local X when turned sideways)
            float back = Mathf.Abs(yawExtra % 180f) > 45f ? (yawExtra > 0 ? b.max.x : -b.min.x) : -b.min.z;
            float d = gap + back * scale;
            float y = r.Y0 + yOff - b.min.y * scale;
            Vector3 p;
            switch (wall)
            {
                case 'B': p = new Vector3(along, y, r.iz0 + d); break;
                case 'F': p = new Vector3(along, y, r.iz1 - d); break;
                case 'L': p = new Vector3(r.ix0 + d, y, along); break;
                default: p = new Vector3(r.ix1 - d, y, along); break;
            }
            var go = Spawn(asset, s_Furn, p, yaw, Vector3.one * scale);
            go.name = r.id + "_" + go.name;
            MakeStatic(go, kind);
            if (collider && kind != StaticKind.SmallProp) FitBox(go, 0.95f);
            return go;
        }

        /// <summary>Hangs a back-pivoted model (picture, mirror, wall clock, lamp) on a wall, centre at height y above the floor.</summary>
        static GameObject H(Room r, char wall, float along, float y, string asset, float scale = 1f, float gap = 0.01f)
        {
            var b = LocalBounds(asset);
            float d = gap - b.min.z * scale;
            float wy = r.Y0 + y;
            Vector3 p;
            switch (wall)
            {
                case 'B': p = new Vector3(along, wy, r.iz0 + d); break;
                case 'F': p = new Vector3(along, wy, r.iz1 - d); break;
                case 'L': p = new Vector3(r.ix0 + d, wy, along); break;
                default: p = new Vector3(r.ix1 - d, wy, along); break;
            }
            var go = Spawn(asset, s_Furn, p, WallYaw(wall), Vector3.one * scale);
            go.name = r.id + "_" + go.name;
            MakeStatic(go, StaticKind.SmallProp);
            return go;
        }

        /// <summary>Free-standing model on the floor.</summary>
        static GameObject C(Room r, float x, float z, float yaw, string asset, float scale = 1f, StaticKind kind = StaticKind.Prop, bool collider = true)
        {
            var b = LocalBounds(asset);
            var go = Spawn(asset, s_Furn, new Vector3(x, r.Y0 - b.min.y * scale, z), yaw, Vector3.one * scale);
            go.name = r.id + "_" + go.name;
            MakeStatic(go, kind);
            if (collider && kind != StaticKind.SmallProp) FitBox(go, 0.92f);
            return go;
        }

        /// <summary>Small model standing on top of another (offset in the host's local frame).</summary>
        static GameObject On(GameObject host, string asset, float dx, float dz, float yaw = 0f, float scale = 1f, float topOverride = -1f)
        {
            var hb = WorldBounds(host);
            var b = LocalBounds(asset);
            float top = topOverride > 0 ? host.transform.position.y + topOverride : hb.max.y;
            // The cabinet uprights protrude above the surface that actually supports the props.
            if (host.name.EndsWith("_drawer_cabinet"))
                top = host.transform.TransformPoint(Vector3.up * 1.755f).y;
            var p = host.transform.position + host.transform.rotation * new Vector3(dx, 0f, dz);
            p.y = top - b.min.y * scale + 0.002f;
            var go = Spawn(asset, s_Furn, p, host.transform.eulerAngles.y + yaw, Vector3.one * scale);
            go.name = host.name + "_" + go.name;
            MakeStatic(go, StaticKind.SmallProp);
            return go;
        }

        // Use the surface of one LOD. A single enclosing box also fills the space
        // above the mattress up to the highest point of the headboard or canopy.
        static void FitBed(GameObject bed)
        {
            foreach (var filter in bed.GetComponentsInChildren<MeshFilter>())
            {
                if (!filter.sharedMesh || (filter.name.Contains("_LOD") && !filter.name.EndsWith("_LOD0"))) continue;
                filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
            }
        }

        static Bounds WorldBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds;
            foreach (var r in rs)
            {
                if (r.name.Contains("_LOD") && !r.name.EndsWith("_LOD0")) continue;
                b.Encapsulate(r.bounds);
            }
            return b;
        }

        static GameObject Hang(Room r, float x, float z, string asset, float scale = 1f)
        {
            // ceiling fixtures have their pivot at the top
            var go = Spawn(asset, s_Furn, new Vector3(x, r.CeilY + 0.02f, z), 0f, Vector3.one * scale);
            go.name = r.id + "_" + go.name;
            MakeStatic(go, StaticKind.SmallProp);
            return go;
        }

        static Light PointLight(string name, Vector3 pos, float range, float intensity, Color color, LightmapBakeType bake,
            bool shadows = true, Transform parent = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent != null ? parent : s_Lights, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = range;
            l.intensity = intensity;
            l.color = color;
            l.lightmapBakeType = bake;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.shadowRadius = 0.12f;
            l.renderMode = bake == LightmapBakeType.Realtime ? LightRenderMode.ForcePixel : LightRenderMode.Auto;
            return l;
        }

        static void FixtureLight(GameObject fixture, float drop, float range, float intensity)
        {
            var p = fixture.transform.position + Vector3.down * drop;
            PointLight(fixture.name + "_Light", p, range, intensity, WarmLight, LightmapBakeType.Baked);
        }

        static void LampLight(GameObject lamp, float height, float range = 4f, float intensity = 0.8f, bool realtimeFlicker = false)
        {
            var p = lamp.transform.position + Vector3.up * height;
            var l = PointLight(lamp.name + "_Light", p, range, intensity, CandleLight,
                realtimeFlicker ? LightmapBakeType.Realtime : LightmapBakeType.Baked, !realtimeFlicker);
            if (realtimeFlicker)
            {
                var f = l.gameObject.AddComponent<LightFlicker>();
                f.amount = 0.14f;
                f.speed = 7f;
            }
        }

        // QA 2026-12-07: the entrance, the hall and the stairwell were close to black from the player's camera (baked point
        // lights fall off with the inverse square). Their lamps are brighter; the landing gets a warm fill for the light
        // that falls down the stairwell from the chandelier. Applied by the builder and, to the saved scene, by
        // BatchTasks.ApplySceneFixes (only to lights still at the builder's original intensity).
        public static readonly (string name, float oldIntensity, float intensity, float range)[] EntranceLightBoost =
        {
            ("Vestibule_CeilingLampOrnate_Light", 0.9f, 1.8f, 7f),
            ("Vestibule_WallGasLamp_Light", 0.75f, 1.4f, 5.5f),
            ("Vestibule_ClassicConsole_01_vintage_oil_lamp_Light", 0.8f, 1.2f, 4.5f),
            ("Hall_Chandelier_03_Light", 1.1f, 2.0f, 10f),
            ("Hall_WallGasLamp_Light", 0.75f, 1.4f, 5.5f),
            ("Hall_ClassicConsole_01_Light", 0.7f, 1.1f, 4.5f),
            ("Stairwell_Chandelier_Light", 1.0f, 2.0f, 11f),
            ("UpperHall_WallGasLamp_Light", 0.75f, 1.3f, 5.5f),
            ("UpperHall_small_wooden_table_01_vintage_oil_lamp_Light", 0.75f, 1.0f, 4.5f),
        };
        public const string LandingFillName = "Stairwell_LandingFill_Light";
        public static readonly Vector3 LandingFillPos = new Vector3(0f, 4.55f, -6.0f);
        public const float LandingFillIntensity = 1.3f, LandingFillRange = 5.5f;

        static void ApplyEntranceLightBoost()
        {
            foreach (var l in s_Lights.GetComponentsInChildren<Light>(true))
                foreach (var b in EntranceLightBoost)
                    if (l.name == b.name) { l.intensity = b.intensity; l.range = b.range; }
            PointLight(LandingFillName, LandingFillPos, LandingFillRange, LandingFillIntensity, WarmLight, LightmapBakeType.Baked);
        }

        static void GasLamp(Room r, char wall, float along, float y = 2.05f)
        {
            var g = H(r, wall, along, y, "Sketchfab/WallGasLamp/WallGasLamp.fbx", 1f, 0.0f);
            // the glass globe hangs ~0.38 m out from the wall plate
            var p = g.transform.position + g.transform.forward * 0.36f + Vector3.up * 0.12f;
            PointLight(g.name + "_Light", p, 4.5f, 0.75f, WarmLight, LightmapBakeType.Baked);
        }

        static void Curtains(Room r, char wall, float along)
        {
            float h = (r.WallTop - 0.03f - r.Y0) / 3.038f;
            foreach (float off in new[] { -0.72f, 0.72f })
            {
                float a = along + off;
                Vector3 p;
                switch (wall)
                {
                    case 'B': p = new Vector3(a, r.Y0, r.iz0 + 0.24f); break;
                    case 'F': p = new Vector3(a, r.Y0, r.iz1 - 0.24f); break;
                    case 'L': p = new Vector3(r.ix0 + 0.24f, r.Y0, a); break;
                    default: p = new Vector3(r.ix1 - 0.24f, r.Y0, a); break;
                }
                var g = Spawn("Sketchfab/VictorianCurtains/Curtain.fbx", s_Furn, p, WallYaw(wall), new Vector3(0.62f, h, 0.8f), r.id + "_Curtain");
                MakeStatic(g, StaticKind.Prop);
            }
        }

        static GameObject Carpet(Room r, float x, float z, float yaw, string asset = "Sketchfab/TabrizCarpet/TabrizCarpet.fbx", Vector3? scale = null)
        {
            var go = Spawn(asset, s_Furn, new Vector3(x, r.Y0 + 0.004f, z), yaw, scale ?? Vector3.one, r.id + "_Carpet");
            MakeStatic(go, StaticKind.Architecture, 0.5f);
            var b = LocalBounds(asset);
            var s = scale ?? Vector3.one;
            var bc = Box(s_Furn, r.id + "_CarpetSurface", new Vector3(x, r.Y0 + 0.005f, z), new Vector3(b.size.x * s.x, 0.01f, b.size.z * s.z), yaw);
            bc.gameObject.AddComponent<SurfaceTag>().kind = SurfaceKind.Carpet;
            return go;
        }

        static void Runner(Room r, float x0, float x1, float z0, float z1)
        {
            bool alongX = (x1 - x0) > (z1 - z0);
            float len = alongX ? x1 - x0 : z1 - z0;
            float wid = alongX ? z1 - z0 : x1 - x0;
            var go = Spawn("Sketchfab/MansionHallwayKit/HallwayRunner.fbx", s_Furn, new Vector3((x0 + x1) * 0.5f, r.FinishedFloorY + 0.002f, (z0 + z1) * 0.5f),
                alongX ? 90f : 0f, new Vector3(wid, 0.5f, len / 5.8f), r.id + "_Runner");
            MakeStatic(go, StaticKind.Architecture, 0.4f);
            var bc = Box(s_Furn, r.id + "_RunnerSurface", new Vector3((x0 + x1) * 0.5f, r.FinishedFloorY + 0.005f, (z0 + z1) * 0.5f),
                new Vector3(x1 - x0, 0.01f, z1 - z0));
            bc.gameObject.AddComponent<SurfaceTag>().kind = SurfaceKind.Carpet;
        }

        static void ClockTick(GameObject clock, string clip, float volume)
        {
            var src = clock.AddComponent<AudioSource>();
            src.clip = Clip(clip);
            src.loop = true;
            src.playOnAwake = true;
            src.spatialBlend = 1f;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = 0.8f;
            src.maxDistance = 9f;
            src.volume = volume;
            src.dopplerLevel = 0f;
        }

        // ---------------------------------------------------------------- furniture per room

        static void Furnish(Transform parent)
        {
            s_Furn = Group("Furniture", parent).transform;
            s_Lights = Group("InteriorLights", parent).transform;
            string chair = Ph("ArmChair_01"), paintChair = Ph("painted_wooden_chair_01");
            string oil = Ph("vintage_oil_lamp");

            // ------------------------------------------------ Прихожая
            var r = R("Vestibule");
            var console = W(r, 'L', 0.75f, Ph("ClassicConsole_01"));
            LampLight(On(console, oil, 0.5f, 0f), 0.45f, 4f, 0.8f);
            On(console, Ph("brass_vase_01"), -0.45f, 0f);
            H(r, 'L', 0.75f, 1.75f, Ph("ornate_mirror_01"), 1.2f);
            var cab = W(r, 'R', 0.85f, Ph("drawer_cabinet"), 0f, 0.03f, 0f, 0.85f);
            On(cab, Ph("standing_picture_frame_01"), 0.25f, 0f, 20f);
            On(cab, Ph("antique_ceramic_vase_01"), -0.3f, 0f);
            W(r, 'R', -0.0f, Ph("vintage_suitcase"), 0f, 0.05f, 0f, 0.7f);
            Runner(r, -0.55f, 0.55f, r.iz0 + 0.05f, r.iz1 - 0.15f);
            GasLamp(r, 'B', -1.75f);
            GasLamp(r, 'B', 1.75f);
            Curtains(r, 'F', -1.9f);
            Curtains(r, 'F', 1.9f);
            var vl = Hang(r, 0f, 0.8f, "Sketchfab/CeilingLamps1800s/CeilingLampOrnate.fbx");
            FixtureLight(vl, 0.95f, 6f, 0.9f);

            // ------------------------------------------------ Главный холл
            r = R("Hall");
            var gclock = W(r, 'F', -2.95f, Ph("vintage_grandfather_clock_01"));
            ClockTick(gclock, "clock-ticking_1.mp3", 0.55f);
            H(r, 'F', -1.75f, 1.6f, Ph("hanging_picture_frame_02"), 1.1f);
            var hcon = W(r, 'F', 2.55f, Ph("ClassicConsole_01"));
            On(hcon, Ph("brass_candleholders"), 0f, 0.02f, 0f, 0.75f);
            LampLight(hcon, 1.55f, 4f, 0.7f);
            H(r, 'F', 2.55f, 1.95f, Ph("fancy_picture_frame_01"), 1.5f);
            var st1 = W(r, 'R', -3.42f, Ph("side_table_tall_01"));
            On(st1, Ph("marble_bust_01"), 0f, 0f);
            var st2 = W(r, 'L', -3.42f, Ph("side_table_tall_01"));
            On(st2, Ph("antique_ceramic_vase_01"), 0f, 0f);
            Carpet(r, 0f, -1.72f, 0f);
            var chan = Hang(r, 0f, -1.7f, Ph("Chandelier_03"), 1.25f);
            FixtureLight(chan, 0.8f, 9f, 1.1f);
            C(r, 2.9f, -6.15f, 200f, Ph("planter_pot_clay"), 2.2f, StaticKind.SmallProp);
            C(r, -2.9f, -6.15f, 160f, Ph("wooden_bucket_01"), 1f, StaticKind.SmallProp);
            H(r, 'B', 3.3f, 2.0f, Ph("hanging_picture_frame_01"), 1.2f);
            H(r, 'B', -3.3f, 2.0f, Ph("hanging_picture_frame_03"), 1.4f);
            GasLamp(r, 'R', -3.42f, 2.15f);
            GasLamp(r, 'L', -3.42f, 2.15f);
            // chandelier hanging through the stairwell from the upper ceiling
            var sw = Spawn(Ph("Chandelier_01"), s_Furn, new Vector3(0f, UpperWallTop + 0.02f, -4.6f), 0f, Vector3.one * 1.35f, "Stairwell_Chandelier");
            MakeStatic(sw, StaticKind.SmallProp);
            FixtureLight(sw, 0.75f, 9f, 1.0f);

            // ------------------------------------------------ Гостиная
            r = R("Living");
            var fire = W(r, 'R', -1.1f, "Sketchfab/Fireplace/Fireplace.fbx", 0f, 0.0f, 0f, 1f, StaticKind.Architecture);
            FireBack(r, fire);
            H(r, 'R', -1.1f, 1.95f, Ph("ornate_mirror_01"), 1.35f);
            var mclock = On(fire, Ph("mantel_clock_01"), 0f, 0.48f, 0f, 1f, 1.304f);
            ClockTick(mclock, "clock-ticking_2.mp3", 0.35f);
            On(fire, Ph("wooden_candlestick"), 0.62f, 0.50f, 0f, 1f, 1.304f);
            On(fire, Ph("wooden_candlestick"), -0.62f, 0.50f, 0f, 1f, 1.304f);
            var fl = PointLight("Living_FireLight", fire.transform.position + fire.transform.forward * 0.55f + Vector3.up * 0.45f, 5.5f, 1.1f,
                new Color(1f, 0.55f, 0.28f), LightmapBakeType.Realtime, false);
            var ff = fl.gameObject.AddComponent<LightFlicker>();
            ff.amount = 0.22f;
            ff.speed = 9f;
            var sofa = C(r, 5.35f, -1.1f, 90f, Ph("Sofa_01"), 1.1f);
            On(sofa, Ph("throw_pillows_01"), 0f, -0.12f, 0f, 0.85f, 0.42f);
            var ct = C(r, 6.55f, -1.1f, 0f, Ph("gothic_coffee_table"), 0.75f);
            On(ct, Ph("tea_set_01"), 0f, 0f, 0f, 0.7f);
            C(r, 7.35f, -2.55f, 330f, chair);
            C(r, 7.52f, 0.02f, 210f, chair);
            Carpet(r, 6.45f, -1.1f, 90f);
            var stl = C(r, 5.42f, 0.06f, 90f, Ph("side_table_01"));   // north end of the sofa: keeps the way from the hall door to the corridor door clear
            LampLight(On(stl, oil, 0f, 0f), 0.45f, 4f, 0.75f);
            C(r, 4.6f, 0.35f, 135f, Ph("Rockingchair_01"));
            H(r, 'L', 0.05f, 1.6f, Ph("fancy_picture_frame_02"), 1.3f);
            H(r, 'B', 4.75f, 1.7f, Ph("hanging_picture_frame_03"), 1.2f);
            var lch = Hang(r, 6.46f, -1.1f, Ph("Chandelier_01"));
            FixtureLight(lch, 0.6f, 7.5f, 0.95f);
            Curtains(r, 'F', 6.65f);

            // ------------------------------------------------ Кабинет
            r = R("Study");
            var desk = C(r, 12.85f, -1.45f, 270f, "Sketchfab/AntiqueDesk/AntiqueDesk.fbx");
            LampLight(On(desk, oil, 0.6f, 0.05f), 0.45f, 4f, 0.85f);
            On(desk, Ph("book_encyclopedia_set_01"), -0.55f, -0.1f, 90f, 0.8f);
            On(desk, Ph("round_spectacles"), 0.05f, 0.12f, 30f);
            C(r, 13.65f, -1.45f, 270f, Ph("dining_chair_02"));
            W(r, 'L', -2.2f, Ph("wooden_bookshelf_worn"));
            W(r, 'L', -0.2f, Ph("wooden_bookshelf_worn"));
            C(r, 10.55f, 0.15f, 135f, chair);
            var swt = C(r, 10.7f, -2.25f, 0f, Ph("small_wooden_table_01"));
            On(swt, Ph("chess_set"), 0f, 0f, 15f, 0.8f);
            var dc = W(r, 'F', 13.35f, Ph("drawer_cabinet"), 0f, 0.03f, 0f, 0.85f);
            On(dc, Ph("brass_candleholders"), 0f, 0f, 0f, 0.55f);
            H(r, 'B', 9.85f, 2.05f, Ph("wall_clock"), 1.2f);
            H(r, 'B', 13.4f, 1.7f, Ph("hanging_picture_frame_02"), 1.1f);
            Carpet(r, 11.65f, -1.2f, 90f, scale: new Vector3(0.9f, 1f, 0.9f));
            var sl = Hang(r, 11.64f, -1.2f, "Sketchfab/CeilingLamps1800s/CeilingLampAustere.fbx");
            FixtureLight(sl, 0.95f, 7f, 0.9f);
            Curtains(r, 'F', 11.4f);
            Curtains(r, 'R', -1.435f);

            // ------------------------------------------------ Коридор (восток), 1 этаж
            r = R("CorridorA");
            Runner(r, r.ix0 + 0.3f, r.ix1 - 0.3f, -5.45f, -4.55f);
            var cc = W(r, 'B', 9.0f, Ph("ClassicConsole_01"));
            On(cc, Ph("brass_vase_01"), 0.45f, 0f);
            On(cc, Ph("standing_picture_frame_02"), -0.4f, 0f, -15f);
            H(r, 'B', 9.0f, 1.95f, Ph("hanging_picture_frame_01"), 1.2f);
            H(r, 'F', 8.3f, 1.6f, Ph("fancy_picture_frame_01"), 1.2f);
            H(r, 'F', 9.85f, 1.6f, Ph("hanging_picture_frame_03"), 1.2f);
            var tall = W(r, 'F', 4.75f, Ph("side_table_tall_01"));
            On(tall, Ph("antique_ceramic_vase_01"), 0f, 0f);
            C(r, 13.55f, -6.0f, 225f, Ph("spinning_wheel_01"));
            GasLamp(r, 'F', 9.05f, 2.1f);
            GasLamp(r, 'B', 4.75f, 2.1f);
            GasLamp(r, 'B', 13.4f, 2.1f);
            Curtains(r, 'B', 6.65f);
            Curtains(r, 'B', 11.4f);
            Curtains(r, 'R', -4.285f);

            // ------------------------------------------------ Столовая
            r = R("Dining");
            var table = C(r, -6.46f, -1.15f, 0f, Ph("dining_table"));
            foreach (float x in new[] { -7.05f, -5.85f })
            {
                C(r, x, -1.15f - 0.9f, 0f, Ph("dining_chair_02"));     // chairs tucked in: ~0.9 m walkway to the walls
                C(r, x, -1.15f + 0.9f, 180f, Ph("dining_chair_02"));
            }
            C(r, -7.72f, -1.15f, 90f, Ph("dining_chair_02"));          // leaves ~0.8 m to the kitchen door
            C(r, -5.07f, -1.15f, 270f, Ph("dining_chair_02"));
            On(table, Ph("tea_set_01"), 0.45f, 0f, 0f, 0.8f);
            On(table, Ph("wine_bottles_01"), -0.55f, 0.25f, 0f, 0.8f);
            On(table, Ph("brass_goblets"), -0.6f, -0.25f);
            On(table, Ph("carved_wooden_plate"), 0f, 0.35f);
            var cs1 = On(table, Ph("wooden_candlestick"), -0.15f, 0f);
            var cs2 = On(table, Ph("wooden_candlestick"), 0.15f, 0f);
            LampLight(cs1, 0.3f, 3.5f, 0.6f, true);
            var dch = Hang(r, -6.46f, -1.15f, Ph("Chandelier_02"), 1.2f);
            FixtureLight(dch, 0.6f, 7.5f, 1.0f);
            W(r, 'F', -4.85f, Ph("vintage_cabinet_01"), 0f, 0.03f, 0f, 0.75f);
            // front wall west of the window: on the back wall it closed every way from the hall door to the kitchen door
            var vd = W(r, 'F', -8.33f, Ph("vintage_wooden_drawer_01"), 0f, 0.03f, 0f, 0.6f);
            On(vd, Ph("jug_01"), 0.2f, 0f, 0f, 0.85f);
            On(vd, Ph("brass_candleholders"), -0.2f, 0f, 0f, 0.45f);
            H(r, 'B', -8.15f, 1.95f, Ph("fancy_picture_frame_02"), 1.25f);
            H(r, 'B', -4.75f, 1.75f, Ph("hanging_picture_frame_01"), 1.1f);
            Curtains(r, 'F', -6.65f);

            // ------------------------------------------------ Кухня
            r = R("Kitchen");
            W(r, 'L', 0.1f, "Sketchfab/IronWoodstove/Woodstove.fbx", 0f, 0.1f, 90f);
            W(r, 'F', -9.95f, "Sketchfab/VictorianKitchenSink/KitchenSink.fbx");
            var kt = C(r, -11.65f, -1.35f, 0f, Ph("painted_wooden_table"), 0.8f);
            On(kt, Ph("wooden_cutting_board"), -0.45f, 0.1f, 20f);
            On(kt, Ph("wooden_bowl_01"), 0.1f, -0.15f);
            On(kt, Ph("jug_01"), 0.55f, 0.15f, 60f);
            On(kt, Ph("brass_pot_01"), -0.15f, 0.2f);
            On(kt, Ph("pot_enamel_01"), 0.7f, -0.2f);
            C(r, -12.35f, -2.1f, 10f, Ph("wooden_stool_01"));
            C(r, -10.9f, -0.55f, 190f, Ph("wooden_stool_01"));
            var shelves = W(r, 'B', -9.9f, Ph("painted_wooden_shelves"), 0f, 0.03f, 0f, 1.2f);
            On(shelves, Ph("brass_pan_01"), 0f, 0f, 90f);
            var pc = W(r, 'B', -13.45f, Ph("painted_wooden_cabinet"));
            On(pc, Ph("wicker_basket_01"), 0.25f, 0f);
            On(pc, Ph("brass_pot_01"), -0.3f, 0f);
            C(r, -10.8f, 0.55f, 30f, Ph("wooden_bucket_01"), 1f, StaticKind.SmallProp);
            var kl = Hang(r, -11.64f, -1.2f, "Sketchfab/CeilingLamps1800s/CeilingLampAustere.fbx");
            FixtureLight(kl, 0.95f, 7f, 0.85f);
            Curtains(r, 'F', -11.4f);

            // ------------------------------------------------ Коридор (запад), 1 этаж
            r = R("CorridorB");
            Runner(r, r.ix0 + 0.3f, r.ix1 - 0.3f, -5.45f, -4.55f);
            var dcb = W(r, 'B', -9.0f, Ph("drawer_cabinet"), 0f, 0.03f, 0f, 0.85f);
            On(dcb, Ph("brass_vase_01"), 0f, 0f);
            H(r, 'F', -8.3f, 1.6f, Ph("hanging_picture_frame_02"), 1.1f);
            H(r, 'F', -9.85f, 1.6f, Ph("fancy_picture_frame_01"), 1.2f);
            W(r, 'F', -4.75f, Ph("wooden_display_shelves_01"), 0f, 0.03f, 90f);
            C(r, -13.6f, -6.05f, 140f, Ph("wine_barrel_01"));
            C(r, -13.5f, -4.75f, 80f, Ph("vintage_suitcase"), 0.7f);
            GasLamp(r, 'F', -9.05f, 2.1f);
            GasLamp(r, 'B', -4.75f, 2.1f);
            GasLamp(r, 'B', -13.4f, 2.1f);
            Curtains(r, 'B', -6.65f);
            Curtains(r, 'B', -11.4f);
            Curtains(r, 'L', -4.285f);

            // ------------------------------------------------ Музыкальный салон (доп. комната), 2 этаж
            r = R("Music");
            var piano = W(r, 'L', 0.85f, "Sketchfab/UprightPiano/UprightPiano.fbx");
            On(piano, Ph("standing_picture_frame_02"), 0.45f, -0.05f, -10f);
            var pc2 = On(piano, Ph("brass_candleholders"), -0.3f, -0.05f, 0f, 0.45f);
            LampLight(pc2, 0.35f, 3.5f, 0.55f, true);
            C(r, -2.85f, 0.85f, 90f, Ph("wooden_stool_01"));
            W(r, 'R', 0.85f, "Sketchfab/VictorianSofa/VictorianSofa.fbx");
            C(r, 0.2f, 1.0f, 15f, Ph("Ottoman_01"));
            H(r, 'B', -2.6f, 1.6f, Ph("hanging_picture_frame_03"), 1.3f);
            H(r, 'B', 2.6f, 1.6f, Ph("fancy_picture_frame_02"), 1.1f);
            var ml = Hang(r, 0f, 0.8f, "Sketchfab/CeilingLamps1800s/CeilingLampOrnate.fbx");
            FixtureLight(ml, 0.95f, 6.5f, 0.85f);
            Curtains(r, 'F', -1.9f);
            Curtains(r, 'F', 1.9f);

            // ------------------------------------------------ Верхний холл
            r = R("UpperHall");
            C(r, -2.6f, -1.15f, 160f, chair);
            C(r, 2.0f, -1.2f, 200f, chair);
            var uht = W(r, 'F', 2.95f, Ph("small_wooden_table_01"), 0f, 0.05f, 0f, 0.8f);
            LampLight(On(uht, oil, 0f, 0f), 0.45f, 4f, 0.75f);
            H(r, 'R', -1.6f, 1.6f, Ph("fancy_picture_frame_01"), 1.4f);
            H(r, 'L', -1.6f, 1.6f, Ph("hanging_picture_frame_01"), 1.2f);
            H(r, 'B', 3.3f, 1.7f, Ph("ornate_mirror_01"), 1.3f);
            C(r, 3.25f, -6.3f, 0f, Ph("planter_pot_clay"), 2.2f, StaticKind.SmallProp);
            C(r, -3.25f, -6.3f, 90f, Ph("planter_pot_clay"), 2.2f, StaticKind.SmallProp);
            GasLamp(r, 'R', -2.6f, 2.0f);
            GasLamp(r, 'L', -2.6f, 2.0f);

            // ------------------------------------------------ Гостевая спальня
            r = R("Guest1");
            FitBed(W(r, 'R', -1.0f, Ph("old_bed_frame"), collider: false));
            var ns = W(r, 'R', 0.35f, Ph("painted_wooden_nightstand"));
            LampLight(On(ns, oil, 0f, 0f, 0f, 0.85f), 0.4f, 3.8f, 0.7f);
            var wd = W(r, 'L', -1.0f, Ph("vintage_wooden_drawer_01"), 0f, 0.03f, 0f, 0.7f);
            On(wd, Ph("jug_01"), 0.2f, 0f);
            On(wd, Ph("wooden_bowl_01"), -0.2f, 0f);
            On(wd, Ph("standing_picture_frame_01"), 0.5f, 0f, 15f);
            H(r, 'L', -1.0f, 1.75f, Ph("ornate_mirror_01"), 1.1f);
            C(r, 5.0f, 0.3f, 150f, paintChair);
            C(r, 8.0f, -2.7f, 0f, Ph("vintage_suitcase"), 0.65f);
            H(r, 'B', 4.75f, 1.6f, Ph("hanging_picture_frame_03"), 1.1f);
            var gl = Hang(r, 6.46f, -1.2f, "Sketchfab/CeilingLamps1800s/CeilingLampAustere.fbx");
            FixtureLight(gl, 0.95f, 6.5f, 0.8f);
            Curtains(r, 'F', 6.65f);

            // ------------------------------------------------ Спальня хозяина
            r = R("Master");
            var bed = W(r, 'L', -1.25f, Ph("GothicBed_01"), collider: false);
            FitBed(bed);
            var n1 = W(r, 'L', -2.45f, Ph("ClassicNightstand_01"), 0f, 0.03f, 0f, 0.9f);
            var n2 = W(r, 'L', -0.05f, Ph("ClassicNightstand_01"), 0f, 0.03f, 0f, 0.9f);
            LampLight(On(n1, oil, 0f, 0f, 0f, 0.85f), 0.4f, 3.8f, 0.7f);
            On(n2, Ph("vintage_pocket_watch"), 0f, 0f, 40f, 1.5f);
            W(r, 'B', 13.45f, Ph("GothicCabinet_01"), 0f, 0.03f, 0f, 0.85f);
            var cm = W(r, 'F', 13.25f, Ph("GothicCommode_01"), 0f, 0.03f, 0f, 0.85f);
            On(cm, Ph("brass_candleholders"), 0f, 0f, 0f, 0.5f);
            H(r, 'F', 13.25f, 1.85f, Ph("ornate_mirror_01"), 1.2f);
            C(r, 13.3f, -1.2f, 250f, Ph("Rockingchair_01"));
            Carpet(r, 11.9f, -1.2f, 90f, scale: new Vector3(0.85f, 1f, 0.85f));
            H(r, 'B', 10.0f, 1.7f, Ph("hanging_picture_frame_01"), 1.0f);
            var mlamp = Hang(r, 11.64f, -1.2f, "Sketchfab/CeilingLamps1800s/CeilingLampOrnate.fbx");
            FixtureLight(mlamp, 0.95f, 7f, 0.85f);
            Curtains(r, 'F', 11.4f);
            Curtains(r, 'R', -1.435f);

            // ------------------------------------------------ Коридор второго этажа (восток)
            r = R("CorridorA2");
            Runner(r, r.ix0 + 0.3f, r.ix1 - 0.3f, -5.45f, -4.55f);
            var cc2 = W(r, 'B', 9.0f, Ph("ClassicConsole_01"));
            On(cc2, Ph("antique_ceramic_vase_01"), 0.4f, 0f);
            H(r, 'B', 9.0f, 1.9f, Ph("fancy_picture_frame_02"), 1.25f);
            H(r, 'F', 9.05f, 1.6f, Ph("hanging_picture_frame_02"), 1.1f);
            var w2 = W(r, 'F', 4.75f, Ph("side_table_tall_01"));
            On(w2, Ph("brass_vase_01"), 0f, 0f);
            C(r, 13.55f, -6.1f, 220f, Ph("wicker_basket_01"), 1.6f, StaticKind.SmallProp);
            GasLamp(r, 'F', 8.3f, 2.05f);
            GasLamp(r, 'B', 13.4f, 2.05f);
            GasLamp(r, 'B', 4.75f, 2.05f);
            Curtains(r, 'B', 6.65f);
            Curtains(r, 'B', 11.4f);
            Curtains(r, 'R', -4.285f);

            // ------------------------------------------------ Библиотека
            r = R("Library");
            foreach (float x in new[] { -13.3f, -11.75f, -10.2f, -8.65f })
                W(r, 'B', x, Ph("wooden_bookshelf_worn"));
            W(r, 'R', -2.3f, Ph("wooden_bookshelf_worn"));
            W(r, 'R', -0.6f, Ph("wooden_bookshelf_worn"));
            W(r, 'F', -9.0f, Ph("wooden_display_shelves_01"), 0f, 0.03f, 90f);
            var rt = C(r, -9.3f, -1.05f, 0f, Ph("round_wooden_table_01"), 0.85f);
            On(rt, Ph("book_encyclopedia_set_01"), -0.15f, 0.1f, 25f, 0.8f);
            LampLight(On(rt, oil, 0.3f, -0.2f, 0f, 0.85f), 0.4f, 4f, 0.8f);
            C(r, -10.3f, -1.05f, 90f, paintChair);
            C(r, -8.3f, -1.15f, 260f, paintChair);
            C(r, -13.15f, -0.15f, 120f, chair);
            C(r, -12.5f, 0.35f, 30f, Ph("Ottoman_01"), 0.8f);
            C(r, -8.65f, -2.3f, 0f, Ph("wooden_ladder"), 1.2f, StaticKind.Prop, false);
            Carpet(r, -9.3f, -1.1f, 0f);
            var lc = Hang(r, -9.15f, -1.1f, Ph("Chandelier_01"));
            FixtureLight(lc, 0.6f, 8f, 0.95f);
            Curtains(r, 'F', -6.65f);
            Curtains(r, 'F', -11.4f);
            Curtains(r, 'L', -1.435f);

            // ------------------------------------------------ Коридор второго этажа (запад)
            r = R("CorridorB2");
            Runner(r, r.ix0 + 0.2f, r.ix1 - 0.2f, -5.45f, -4.55f);
            var cb2 = W(r, 'B', -8.2f, Ph("ClassicNightstand_01"));
            LampLight(On(cb2, Ph("Lantern_01"), 0f, 0f, 0f, 1.2f), 0.2f, 3.5f, 0.55f);
            H(r, 'F', -8.25f, 1.6f, Ph("hanging_picture_frame_01"), 1.1f);
            H(r, 'B', -4.75f, 1.75f, Ph("hanging_picture_frame_03"), 1.2f);
            GasLamp(r, 'F', -4.8f, 2.05f);
            Curtains(r, 'B', -6.65f);

            // ------------------------------------------------ Вторая гостевая
            r = R("Guest2");
            FitBed(W(r, 'F', -11.9f, Ph("vintage_day_bed"), collider: false));
            var ns2 = W(r, 'F', -13.55f, Ph("ClassicNightstand_01"), 0f, 0.03f, 0f, 0.9f);
            LampLight(On(ns2, oil, 0f, 0f, 0f, 0.85f), 0.4f, 3.8f, 0.65f);
            C(r, -10.0f, -6.0f, 210f, paintChair);
            C(r, -13.65f, -6.05f, 45f, Ph("spinning_wheel_01"));
            C(r, -10.2f, -3.95f, 180f, Ph("wicker_basket_01"), 1.5f, StaticKind.SmallProp);
            H(r, 'F', -11.9f, 1.75f, Ph("fancy_picture_frame_01"), 1.0f);
            var g2 = Hang(r, -11.64f, -4.99f, "Sketchfab/CeilingLamps1800s/CeilingLampAustere.fbx");
            FixtureLight(g2, 0.95f, 6.5f, 0.8f);
            ApplyEntranceLightBoost();
            Curtains(r, 'B', -11.4f);
            Curtains(r, 'L', -4.285f);
        }

        /// <summary>Sooty brick backing so the fireplace opening does not show wallpaper.</summary>
        static void FireBack(Room r, GameObject fire)
        {
            var mat = Triplanar("Firebox_Soot", UserTex("Bricks003", "Color"), UserTex("Bricks003", "NormalGL"), UserTex("Bricks003", "Roughness"), null,
                new Color(0.22f, 0.18f, 0.16f), 0.8f, 0.15f);
            var back = fire.transform.position - fire.transform.forward * 0.0f + fire.transform.forward * 0.02f;
            var p = Spawn("Sketchfab/ClassicWalls/ClassicWallPanel.fbx", fire.transform, back, fire.transform.eulerAngles.y,
                Vector3.one, "FireboxBack");
            p.transform.localScale = new Vector3(1.25f, 0.33f, 0.2f);
            p.transform.localPosition = new Vector3(0f, 0.02f, 0.03f);
            foreach (var mr in p.GetComponentsInChildren<MeshRenderer>())
            {
                var mats = mr.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                mr.sharedMaterials = mats;
            }
            MakeStatic(p, StaticKind.Architecture, 0.5f);
            MantelShelf(fire.transform);
        }

        static void MantelShelf(Transform fire)
        {
            var shelf = Group("MantelShelf", fire);
            shelf.transform.localPosition = new Vector3(0f, 1.279f, 0.29f);
            shelf.transform.localScale = new Vector3(1.68f, 0.05f, 0.58f);
            shelf.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            shelf.AddComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(MaterialsDir + "/Facade_DoorStone.mat");
            MakeStatic(shelf, StaticKind.Architecture);
        }
    }
}
