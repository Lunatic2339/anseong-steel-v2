using UnityEditor;
using UnityEngine;

namespace Anseong.EditorTools
{
    /// <summary>
    /// 효과 그림(Art/Effects)을 들여올 때의 설정. 그림은 검은 바탕의 흑백이라 밝기를 투명도로 쓴다.
    /// </summary>
    public class EffectTextureImport : AssetPostprocessor
    {
        public const string Folder = "Assets/_Anseong/Art/Effects/";

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder)) return;
            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Default;
            importer.alphaSource = TextureImporterAlphaSource.FromGrayScale;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = 256;
            importer.sRGBTexture = true;
        }
    }
}
