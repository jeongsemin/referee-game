using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RefereeGame.EditorTools
{
    /// <summary>
    /// Windows 실행 파일(Builds/Windows/RefereeEye.exe)을 만든다.
    /// 메뉴 "심판의 눈 > Windows exe 빌드" 또는 -executeMethod RefereeGame.EditorTools.WindowsBuild.Build
    /// </summary>
    static class WindowsBuild
    {
        const string ScenePath = "Assets/Scenes/Main.unity";
        const string KeepFolder = "Assets/Resources/Build";
        const string Output = "Builds/Windows/RefereeEye.exe";

        [MenuItem("심판의 눈/Windows exe 빌드")]
        public static void Build()
        {
            PrepareScene();
            KeepShaders();
            PlayerSettings.productName = "심판의 눈";
            PlayerSettings.companyName = "jeongsemin";
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            AssetDatabase.SaveAssets();

            var report = BuildPipeline.BuildPlayer(new[] { ScenePath }, Output, BuildTarget.StandaloneWindows64, BuildOptions.None);
            if (report.summary.result == BuildResult.Succeeded)
                Debug.Log("[WindowsBuild] 완료: " + Path.GetFullPath(Output));
            else
                Debug.LogError("[WindowsBuild] 실패: 오류 " + report.summary.totalErrors + "개");
        }

        // 게임은 코드에서 시작하므로 카메라와 조명만 있는 빈 씬이면 된다.
        static void PrepareScene()
        {
            if (File.Exists(ScenePath)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        // 실행 중에 코드로 만드는 재질의 셰이더는 빌드에서 빠질 수 있어, 같은 설정의 재질을 Resources에 남긴다.
        static void KeepShaders()
        {
            Directory.CreateDirectory(KeepFolder);
            AssetDatabase.Refresh();
            Keep("Unlit", "Universal Render Pipeline/Unlit", null);
            Keep("Lit", "Universal Render Pipeline/Lit", null);
            Keep("LitCutout", "Universal Render Pipeline/Lit", "_ALPHATEST_ON");
        }

        static void Keep(string name, string shader, string keyword)
        {
            var path = KeepFolder + "/" + name + ".mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
            var material = new Material(Shader.Find(shader));
            if (keyword != null)
            {
                material.SetFloat("_AlphaClip", 1f);
                material.EnableKeyword(keyword);
            }
            AssetDatabase.CreateAsset(material, path);
        }
    }
}
