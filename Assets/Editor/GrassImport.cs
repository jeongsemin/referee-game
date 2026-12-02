using UnityEditor;
using UnityEngine;

namespace RefereeGame.EditorTools
{
    /// <summary>잔디 텍스처의 가져오기 설정. 설정을 손으로 바꾸지 않아도 같은 결과가 나온다.</summary>
    sealed class GrassImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Resources/Grass/")) return;
            var importer = (TextureImporter)assetImporter;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 8;   // 낮은 시선에서 멀리까지 결이 뭉개지지 않게
            importer.mipmapEnabled = true;
            if (assetPath.EndsWith("GrassNormal.jpg")) importer.textureType = TextureImporterType.NormalMap;
        }
    }
}
