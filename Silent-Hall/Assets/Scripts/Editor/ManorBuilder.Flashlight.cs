using SilentHall.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SilentHall.EditorTools
{
    public static partial class ManorBuilder
    {
        /// <summary>
        /// The player's flashlight: a single realtime spot light held a little right of and below the eyes, so the beam
        /// follows the view; shadows keep it from shining through walls into the next room.
        /// </summary>
        static Flashlight BuildFlashlight(GameObject player, Transform view)
        {
            var go = new GameObject("Flashlight");
            go.transform.SetParent(view, false);
            go.transform.localPosition = new Vector3(0.14f, -0.12f, 0.05f);
            go.transform.localRotation = Quaternion.identity;
            var beam = go.AddComponent<Light>();
            beam.type = LightType.Spot;
            beam.lightmapBakeType = LightmapBakeType.Realtime;
            beam.color = new Color(1f, 0.92f, 0.78f);
            beam.range = 14f;
            beam.spotAngle = 56f;
            beam.innerSpotAngle = 24f;
            beam.shadows = LightShadows.Soft;
            beam.shadowResolution = UnityEngine.Rendering.LightShadowResolution.Medium;
            beam.shadowStrength = 0.92f;
            beam.shadowNearPlane = 0.2f;
            beam.shadowBias = 0.03f;
            beam.shadowNormalBias = 0.3f;
            beam.renderMode = LightRenderMode.ForcePixel;
            beam.bounceIntensity = 0f;
            beam.enabled = false;

            var click = go.AddComponent<AudioSource>();
            click.playOnAwake = false;
            click.spatialBlend = 0f;
            click.volume = 1f;

            var light = player.AddComponent<Flashlight>();
            light.beam = beam;
            light.clickSource = click;
            light.clickOn = Clip("light-switch_1.mp3");
            light.clickOff = Clip("light-switch_1.mp3");
            return light;
        }

        /// <summary>Adds the flashlight to the player of the saved Game scene (no rebuild, no rebake: realtime light).</summary>
        public static string AddFlashlight()
        {
            var scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
            var fps = Object.FindFirstObjectByType<FirstPersonController>();
            var existing = fps.GetComponent<Flashlight>();
            if (existing != null)
            {
                if (existing.beam != null) Object.DestroyImmediate(existing.beam.gameObject);
                Object.DestroyImmediate(existing);
            }
            var light = BuildFlashlight(fps.gameObject, fps.cameraPivot);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return $"flashlight {light.beam.name} under {fps.cameraPivot.name}: spot {light.beam.spotAngle} deg, range {light.beam.range} m, intensity {light.intensity}, shadows {light.beam.shadows}";
        }
    }
}
