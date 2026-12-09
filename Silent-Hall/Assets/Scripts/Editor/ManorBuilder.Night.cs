using System.Text;
using SilentHall.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace SilentHall.EditorTools
{
    /// <summary>
    /// Night look shared by the full build (BuildAtmosphere, SetupLightingSettings, the player camera) and by
    /// <see cref="ApplyNightLighting"/>, which applies it to the saved Game scene and rebakes without rebuilding.
    /// Lamps keep their intensities: the darkening comes from less moon, sky and bounce light, so lamp pools stay warm.
    /// </summary>
    public static partial class ManorBuilder
    {
        // The forest is lit mostly by the baked sky ambient, which the indirect scale also scales; the rooms mostly by
        // lamp bounce. So the bounce goes down (rooms darker, lamps stay warm pools) and the sky ambient goes up to keep
        // the forest path readable; the camera exposure takes the whole frame down a little.
        static readonly Color NightAmbientSky = new Color(0.17f, 0.2f, 0.26f);
        static readonly Color NightAmbientEquator = new Color(0.11f, 0.12f, 0.14f);
        static readonly Color NightAmbientGround = new Color(0.058f, 0.055f, 0.052f);
        static readonly Color NightFog = new Color(0.055f, 0.064f, 0.078f);
        const float NightFogDensity = 0.021f;
        const float MoonIntensity = 0.46f, MoonBounce = 1.2f;
        const float SkyExposure = 0.095f;
        const float IndirectScale = 0.8f;       // was 1.3: the bounce fill made the rooms flat and bright
        const float GradeExposure = 0.9f, GradeContrast = 1.06f;

        static void ApplyNightRenderSettings()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = NightAmbientSky;
            RenderSettings.ambientEquatorColor = NightAmbientEquator;
            RenderSettings.ambientGroundColor = NightAmbientGround;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = NightFog;
            RenderSettings.fogDensity = NightFogDensity;
        }

        static void ApplyNightGrade(CameraGrade grade)
        {
            grade.exposure = GradeExposure;
            grade.contrast = GradeContrast;
        }

        /// <summary>
        /// Brightness of rendered views (-shArgs: folder): mean luma of the frame and of the route area (middle 40 % of
        /// the width, lower 55 % of the height) and the share of route pixels darker than 2.5 % (reads as solid black).
        /// </summary>
        public static string ImageStats()
        {
            var sb = new StringBuilder();
            foreach (var file in System.IO.Directory.GetFiles(BatchTasks.Arg("-shArgs"), "*.jpg"))
            {
                var tex = new Texture2D(2, 2);
                tex.LoadImage(System.IO.File.ReadAllBytes(file));
                var px = tex.GetPixels();
                int w = tex.width, h = tex.height;
                double all = 0, route = 0;
                int routeN = 0, black = 0;
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var c = px[y * w + x];
                    float l = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
                    all += l;
                    if (x > w * 0.3f && x < w * 0.7f && y < h * 0.55f)
                    {
                        route += l;
                        routeN++;
                        if (l < 0.025f) black++;
                    }
                }
                sb.AppendLine($"{System.IO.Path.GetFileNameWithoutExtension(file),-20} mean {all / px.Length:0.000}  route {route / routeN:0.000}  route black {100f * black / routeN:0.0}%");
                Object.DestroyImmediate(tex);
            }
            return sb.ToString();
        }

        /// <summary>Applies the night look to the saved Game scene (hand edits kept) and rebakes lighting.</summary>
        /// <summary>
        /// The lamps inside the house burn low: a warm glow at each fixture, while the rooms between them stay dark
        /// enough that the flashlight is needed to make things out (the builder's lamp values are multiplied by this).
        /// </summary>
        public const float HouseLampScale = 0.3f;

        static bool InHouse(Vector3 p) =>
            Mathf.Abs(p.x) < XOut && p.z > ZBack - 0.05f && p.z < ZFrontProj + 0.05f && p.y > GroundY - 0.5f;

        /// <summary>Multiplies the intensity of the point and spot lights inside the house (not the player's flashlight).</summary>
        static string ScaleHouseLamps(float factor)
        {
            int n = 0;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (l.type == LightType.Directional || l.GetComponentInParent<FirstPersonController>() != null || !InHouse(l.transform.position))
                    continue;
                l.intensity *= factor;
                EditorUtility.SetDirty(l);
                n++;
            }
            return $"house lamps: {n} lights x {factor}";
        }

        /// <summary>
        /// Dims the house lamps of the saved Game scene by -shArgs (default HouseLampScale, relative to the current values,
        /// so run it once on a scene with the old lamps) and rebakes.
        /// </summary>
        public static string DarkenHouse()
        {
            float factor = float.Parse(BatchTasks.Arg("-shArgs", HouseLampScale.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                System.Globalization.CultureInfo.InvariantCulture);
            var scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
            string log = ScaleHouseLamps(factor);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return log + System.Environment.NewLine + Bake();
        }

        public static string ApplyNightLighting()
        {
            var sb = new StringBuilder();
            var scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
            ApplyNightRenderSettings();
            var moon = RenderSettings.sun;
            if (moon == null) throw new System.Exception("Game scene has no sun/moon light");
            sb.AppendLine($"moon {moon.name}: {moon.intensity} -> {MoonIntensity}, bounce {moon.bounceIntensity} -> {MoonBounce}");
            moon.intensity = MoonIntensity;
            moon.bounceIntensity = MoonBounce;
            if (RenderSettings.skybox != null && RenderSettings.skybox.HasProperty("_Exposure"))
            {
                sb.AppendLine($"sky exposure {RenderSettings.skybox.GetFloat("_Exposure")} -> {SkyExposure}");
                RenderSettings.skybox.SetFloat("_Exposure", SkyExposure);
                EditorUtility.SetDirty(RenderSettings.skybox);
            }
            var ls = AssetDatabase.LoadAssetAtPath<LightingSettings>(LightingPath);
            sb.AppendLine($"indirect scale {ls.indirectScale} -> {IndirectScale}");
            ls.indirectScale = IndirectScale;
            EditorUtility.SetDirty(ls);
            foreach (var grade in Object.FindObjectsByType<CameraGrade>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                sb.AppendLine($"grade {grade.name}: exposure {grade.exposure} -> {GradeExposure}, contrast {grade.contrast} -> {GradeContrast}");
                ApplyNightGrade(grade);
                EditorUtility.SetDirty(grade);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            sb.Append(Bake());
            return sb.ToString();
        }
    }
}
