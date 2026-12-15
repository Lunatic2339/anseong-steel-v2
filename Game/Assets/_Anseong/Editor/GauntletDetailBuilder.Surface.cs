using System;
using UnityEditor;
using UnityEngine;

namespace Anseong.EditorTools
{
    public static partial class GauntletDetailBuilder
    {
        // 원본 전신 도색은 그대로 두고 반복되는 표면만 별도 제작한다.
        // RG는 접선 공간의 경사, B는 색의 강약, A는 반사 변화다. 모든 채널은 0.5가 중립이다.
        const int Tile = 512;
        const string PlayerPaint = "Assets/_Anseong/Art/BuiltIn/Robot_v059_BuiltIn.mat";

        static int Pixel(int x, int y) => (x & (Tile-1)) + (y & (Tile-1)) * Tile;

        static Color32[] BrushedSteel()
        {
            var random = new System.Random(66035);
            var field = new float[Tile*Tile];
            var height = new float[field.Length];
            var tone = new float[field.Length];
            var gloss = new float[field.Length];
            float Rand() => (float)random.NextDouble();
            for (int i=0; i<field.Length; i++) field[i] = Rand() - .5f;
            // 서로 다른 주기의 도장 얼룩과 압연 결. 타일 양끝의 높이와 기울기를 맞춘다.
            float Noise(int x, int y, int w, int h)
            {
                int u=x/w, v=y/h;
                int u1=(u+1)%(Tile/w), v1=(v+1)%(Tile/h);
                float s=Mathf.SmoothStep(0,1,(x%w)/(float)w);
                float t=Mathf.SmoothStep(0,1,(y%h)/(float)h);
                return Mathf.Lerp(Mathf.Lerp(field[Pixel(u,v)],field[Pixel(u1,v)],s),
                                  Mathf.Lerp(field[Pixel(u,v1)],field[Pixel(u1,v1)],s),t);
            }
            for (int y=0; y<Tile; y++)
            for (int x=0; x<Tile; x++)
            {
                int i=Pixel(x,y);
                float cloud=Noise(x,y,64,64)*.6f+Noise(x,y,16,16)*.4f;
                float brush=Noise(x,y,32,1)*.6f+Noise(x,y,8,2)*.4f;
                float grain=field[i];
                height[i]=grain*.22f+brush*.53f+Noise(x,y,4,4)*.27f;
                tone[i]=grain*.074f+brush*.16f+cloud*.20f;
                gloss[i]=cloud*.42f+brush*.37f+grain*.12f;
            }

            // 드문 긁힘에는 한쪽의 밝은 턱과 반대쪽의 어두운 홈을 함께 남긴다.
            for (int i=0; i<310; i++)
            {
                float x=Rand()*Tile, y=Rand()*Tile;
                float angle=(Rand()-.5f)*(i%4==0 ? Mathf.PI : .52f);
                float dx=Mathf.Cos(angle), dy=Mathf.Sin(angle), weight=.12f+.29f*Rand();
                int length=4+(int)(Rand()*Rand()*84);
                for (int j=0; j<length; j++,x+=dx,y+=dy)
                {
                    float a=weight*Mathf.Sin(Mathf.PI*j/length);
                    int p=Pixel(Mathf.FloorToInt(x),Mathf.FloorToInt(y));
                    int q=Pixel(Mathf.FloorToInt(x-dy),Mathf.FloorToInt(y+dx));
                    height[p]-=a; height[q]+=a*.3f;
                    tone[p]-=a*.64f; tone[q]+=a;
                    gloss[p]+=a;
                }
            }
            byte Pack(float x) => (byte)Mathf.RoundToInt(255*Mathf.Clamp01(.5f+x));
            var pixels=new Color32[field.Length];
            for (int y=0; y<Tile; y++)
            for (int x=0; x<Tile; x++)
            {
                int i=Pixel(x,y);
                pixels[i]=new Color32(Pack(height[Pixel(x-1,y)]-height[Pixel(x+1,y)]),
                    Pack(height[Pixel(x,y-1)]-height[Pixel(x,y+1)]),Pack(tone[i]),Pack(gloss[i]));
            }
            return pixels;
        }

        public static void RebuildSurface()
        {
            const string path = Folder + "/RolledSteel.asset";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(PlayerPaint);
            if (!mat || !mat.HasProperty("_PanelDetail") || !mat.IsKeywordEnabled("_GAUNTLET_FINISH"))
                throw new InvalidOperationException("Expected the player armor material");
            var tex = new Texture2D(Tile,Tile,TextureFormat.RGBA32,true,true)
            {
                name="RolledSteel", wrapMode=TextureWrapMode.Repeat, filterMode=FilterMode.Trilinear, anisoLevel=4
            };
            tex.SetPixels32(BrushedSteel());
            tex.Apply();
            EditorUtility.CompressTexture(tex,TextureFormat.BC7,TextureCompressionQuality.Best);
            var saved = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (!saved)
            {
                AssetDatabase.CreateAsset(tex,path);
                saved=tex;
            }
            else
            {
                saved.LoadRawTextureData(tex.GetRawTextureData());
                saved.Apply(false);
                EditorUtility.SetDirty(saved);
                AssetDatabase.SaveAssetIfDirty(saved);
                UnityEngine.Object.DestroyImmediate(tex);
            }
            mat.SetTexture("_PanelDetail",saved);
            mat.SetFloat("_PanelStrength",1);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssetIfDirty(mat);
        }
    }
}
