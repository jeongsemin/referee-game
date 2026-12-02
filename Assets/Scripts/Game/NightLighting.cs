using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RefereeGame.Game
{
    /// <summary>야간 경기 조명과 화면 후처리.</summary>
    public static class NightLighting
    {
        public static void Apply(Camera camera, Light key)
        {
            // 주 조명탑: 그림자를 만든다.
            key.type = LightType.Directional;
            key.transform.rotation = Quaternion.Euler(52, 40, 0);
            key.color = new Color(0.95f, 0.97f, 1f);
            key.intensity = 1.25f;
            key.shadows = LightShadows.Soft;
            key.shadowStrength = 0.7f;

            // 반대편 조명탑: 그림자 없이 어두운 면을 채운다.
            Fill("FillLightA", new Vector3(40, 215, 0), 0.55f);
            Fill("FillLightB", new Vector3(30, 130, 0), 0.3f);

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.32f, 0.36f, 0.45f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.05f, 0.07f, 0.12f);
            RenderSettings.fogStartDistance = 45f;
            RenderSettings.fogEndDistance = 170f;

            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camera.allowHDR = true;

            var volume = new GameObject("PostProcess").AddComponent<Volume>();
            volume.isGlobal = true;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.value = TonemappingMode.Neutral;
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.value = 1.05f;
            bloom.intensity.value = 0.9f;
            bloom.scatter.value = 0.65f;
            var colors = profile.Add<ColorAdjustments>(true);
            colors.contrast.value = 12f;
            colors.saturation.value = 8f;
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.value = 0.22f;
            // 심판 몸에 단 광각 카메라의 약한 휘어짐
            var lens = profile.Add<LensDistortion>(true);
            lens.intensity.value = -0.18f;
            volume.sharedProfile = profile;
        }

        static void Fill(string name, Vector3 angle, float intensity)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(angle);
            light.color = new Color(0.85f, 0.9f, 1f);
            light.intensity = intensity;
            light.shadows = LightShadows.None;
        }
    }
}
