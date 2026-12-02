using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RefereeGame.EditorTools
{
    /// <summary>
    /// URP 설정이 없으면 한 번 만들어 연결한다. 에셋을 지우면 다음 컴파일 때 다시 생성된다.
    /// </summary>
    [InitializeOnLoad]
    static class UrpSetup
    {
        const string Folder = "Assets/Settings";
        const string PipelinePath = Folder + "/RefereeURP.asset";
        const string RendererPath = Folder + "/RefereeRenderer.asset";

        static UrpSetup()
        {
            EditorApplication.delayCall += Apply;
        }

        static void Apply()
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline != null && GraphicsSettings.defaultRenderPipeline == pipeline) return;

            Directory.CreateDirectory(Folder);
            if (pipeline == null)
            {
                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                // 후처리(블룸·톤매핑)에 필요한 기본 데이터
                renderer.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(
                    "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
                AssetDatabase.CreateAsset(renderer, RendererPath);

                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                pipeline.supportsHDR = true;
                pipeline.msaaSampleCount = 4;
                pipeline.shadowDistance = 45f;
                AssetDatabase.CreateAsset(pipeline, PipelinePath);
            }

            GraphicsSettings.defaultRenderPipeline = pipeline;
            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = pipeline;
            }
            QualitySettings.SetQualityLevel(current, true);
            PlayerSettings.colorSpace = ColorSpace.Linear;
            AssetDatabase.SaveAssets();
            Debug.Log("[UrpSetup] URP 설정 완료");
        }
    }
}
