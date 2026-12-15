using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Anseong.EditorTools
{
    // v066 원본의 정점, 면, 기본 도색 UV와 본은 보존한다. 두 번째 UV에 금속판의 도면을 대응시킨다.
    public static class ArmorPrintBuilder
    {
        const int Width=2048, Height=1024;
        internal const string Head="v066_Head", Chest="v066_mixamorig_Spine";
        const string Original="Assets/LocalTests/HandFixV066/Meshes/";
        const string Art="Assets/_Anseong/Art/BuiltIn/";
        static readonly Layout Brow=new Layout(1360,87.6f,80);
        static readonly Layout Hub=new Layout(1870,88.45f,74);
        static readonly Layout Body=new Layout(0,75.65f,88);

        const string Prefab="Assets/RobotDelivery_v066/Prefabs/Robot_v066_Shield_35m.prefab";

        // 같은 원본과 연결된 출력만 갱신한다. 판정과 포즈가 달라지는 모델 교체는 허용하지 않는다.
        public static void Rebuild()
        {
            var material=AssetDatabase.LoadAssetAtPath<Material>(Art+"Robot_v059_BuiltIn.mat");
            if (!material || !material.HasProperty("_ArmorPrint") || !material.IsKeywordEnabled("_GAUNTLET_FINISH"))
                throw new InvalidOperationException("Expected player armor shader");
            var root=PrefabUtility.LoadPrefabContents(Prefab);
            try
            {
                var skins=root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                bool changed=false;
                foreach (string part in new[]{Head,Chest})
                {
                    var skin=skins.Single(s=>s.name==part);
                    var raw=AssetDatabase.LoadAssetAtPath<Mesh>(Original+part+".asset");
                    var path=Art+part+"_Print.asset";
                    var saved=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    if(!raw || (skin.sharedMesh!=raw && skin.sharedMesh!=saved))
                        throw new InvalidOperationException("Unexpected input for "+part);
                    var next=Project(raw);
                    if(!saved)
                    {
                        AssetDatabase.CreateAsset(next,path);
                        saved=next;
                    }
                    else
                    {
                        if(!saved.vertices.SequenceEqual(raw.vertices)||!saved.triangles.SequenceEqual(raw.triangles)
                            ||!saved.boneWeights.SequenceEqual(raw.boneWeights)||!saved.bindposes.SequenceEqual(raw.bindposes)
                            ||!saved.uv.SequenceEqual(raw.uv)||!saved.normals.SequenceEqual(raw.normals)||!saved.tangents.SequenceEqual(raw.tangents))
                            throw new InvalidOperationException("Source mesh changed: "+part);
                        saved.uv2=next.uv2;
                        saved.colors32=next.colors32;
                        UnityEngine.Object.DestroyImmediate(next);
                        EditorUtility.SetDirty(saved);
                        AssetDatabase.SaveAssetIfDirty(saved);
                    }
                    if(skin.sharedMesh==saved)continue;
                    skin.sharedMesh=saved;
                    changed=true;
                }
                const string sheet=Art+"Robot_ArmorPrint.asset";
                var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(sheet);
                var output=Print();
                if(!texture)
                {
                    AssetDatabase.CreateAsset(output,sheet);
                    texture=output;
                }
                else
                {
                    if(texture.width!=Width||texture.height!=Height||texture.format!=output.format)
                        throw new InvalidOperationException("Unexpected armor print format");
                    texture.LoadRawTextureData(output.GetRawTextureData());
                    texture.Apply(false);
                    UnityEngine.Object.DestroyImmediate(output);
                    EditorUtility.SetDirty(texture);
                    AssetDatabase.SaveAssetIfDirty(texture);
                }
                material.SetTexture("_ArmorPrint",texture);
                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssetIfDirty(material);
                if(changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root,Prefab,out bool ok);
                    if(!ok)throw new InvalidOperationException("Could not save armor UV references");
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        readonly struct Layout
        {
            public readonly float offset, y, scale;
            public Layout(float origin,float center,float rate) {offset=origin;y=center;scale=rate;}
            public Vector2 UV(float u,float v) => new Vector2((offset+u*scale)/Width,(512+(v-y)*scale)/Height);
        }

        // 귀 옆 원형판은 독립된 두 부품이다. UV 경계에서 갈라진 정점들도 위치가 같으면 함께 분류한다.
        static HashSet<Vector3> EarCaps(Mesh mesh)
        {
            var p=mesh.vertices;
            var indices=mesh.triangles;
            var ear=new HashSet<Vector3>(p.Where(v=>Mathf.Abs(v.x)>4));
            int previous;
            do
            {
                previous=ear.Count;
                for (int i=0;i<indices.Length;i+=3)
                {
                    var a=p[indices[i]];var b=p[indices[i+1]];var c=p[indices[i+2]];
                    if(!ear.Contains(a)&&!ear.Contains(b)&&!ear.Contains(c))continue;
                    ear.Add(a);ear.Add(b);ear.Add(c);
                }
            } while (previous!=ear.Count);
            if(ear.Count==0||ear.Any(v=>Mathf.Abs(v.x)<2.5f))
                throw new InvalidOperationException("Unexpected v066 head topology");
            return ear;
        }

        internal static Mesh Project(Mesh original)
        {
            bool head=original.name==Head;
            if((!head&&original.name!=Chest)||original.colors32.Length!=0||original.uv2.Length!=0)
                throw new InvalidOperationException("Expected unpainted v066 mesh");
            var ears=head ? EarCaps(original) : null;
            var points=original.vertices;
            var uv=new Vector2[points.Length];
            var colors=new Color32[points.Length];
            for (int i=0;i<points.Length;i++)
            {
                var p=points[i];
                float alpha;
                if (!head)
                {
                    // 흉갑의 중심선을 타일 경계에 맞추고, 수평 미러링으로 좌우가 같은 해상도를 쓴다.
                    uv[i]=Body.UV(p.x,p.y);
                    alpha=Mathf.InverseLerp(3.3f,5.8f,p.z);
                }
                else if(ears.Contains(p))
                {
                    uv[i]=Hub.UV(p.z+.75f,p.y);
                    alpha=Mathf.InverseLerp(3.4f,4.43f,Mathf.Abs(p.x));
                }
                else
                {
                    uv[i]=Brow.UV(p.x,p.y);
                    alpha=Mathf.InverseLerp(.95f,2.35f,p.z);
                }
                colors[i]=new Color32(Byte(alpha),0,0,0);
            }
            var mesh=UnityEngine.Object.Instantiate(original);
            mesh.name=original.name;
            mesh.uv2=uv;
            mesh.colors32=colors;
            return mesh;
        }

        static byte Byte(float value)=>(byte)Mathf.RoundToInt(255*Mathf.Clamp01(value));

        internal static Texture2D Print()
        {
            var paint=new PlatePainter();
            paint.Helmet();
            paint.Temple();
            paint.Breastplate();
            var tex=new Texture2D(Width,Height,TextureFormat.RGBA32,true,true)
            {
                name="Robot_ArmorPrint", filterMode=FilterMode.Trilinear, anisoLevel=4,
                wrapModeU=TextureWrapMode.Mirror,wrapModeV=TextureWrapMode.Clamp
            };
            tex.SetPixels32(paint.pixels);
            tex.Apply();
            EditorUtility.CompressTexture(tex,TextureFormat.BC7,TextureCompressionQuality.Best);
            return tex;
        }

        // 도면은 원본 메시의 로컬 좌표를 사용한다. R 도장 명도, G 금속 광택, B 발광, A 도장 범위.
        sealed class PlatePainter
        {
            public readonly Color32[] pixels=new Color32[Width*Height];
            Layout layout;
            int mirror=1;

            void Mark(float x0,float y0,float x1,float y1,Func<float,float,Color> sample)
            {
                var a=layout.UV(mirror>0?x0:-x1,y0);
                var b=layout.UV(mirror>0?x1:-x0,y1);
                int xmin=Mathf.Max(0,Mathf.FloorToInt(a.x*Width)), xmax=Mathf.Min(Width-1,Mathf.CeilToInt(b.x*Width));
                int ymin=Mathf.Max(0,Mathf.FloorToInt(a.y*Height)), ymax=Mathf.Min(Height-1,Mathf.CeilToInt(b.y*Height));
                for(int j=ymin;j<=ymax;j++)
                for(int i=xmin;i<=xmax;i++)
                {
                    var c=sample(mirror*(i+.5f-layout.offset)/layout.scale,layout.y+(j+.5f-512)/layout.scale);
                    if(c.a<=0) continue;
                    int k=j*Width+i;
                    Color old=pixels[k];
                    float mix=c.a+old.a*(1-c.a);
                    var result=Color.Lerp(old,c,c.a/mix);
                    result.a=mix;
                    pixels[k]=result;
                }
            }

            // 다각형 경계까지의 거리로 이음매, 얕은 그림자와 빛을 받는 모서리를 그린다.
            void Panel(float tone,float metal,float opacity,float bevel,float glow,params float[] coords)
            {
                int count=coords.Length/2;
                var p=new Vector2[count];
                for(int i=0;i<count;i++)p[i]=new Vector2(coords[2*i],coords[2*i+1]);
                float margin=bevel+.02f;
                Mark(p.Min(v=>v.x)-margin,p.Min(v=>v.y)-margin,p.Max(v=>v.x)+margin,p.Max(v=>v.y)+margin,(x,y)=>{
                    float d2=float.MaxValue,light=0;
                    bool inside=false;
                    for(int i=0;i<count;i++)
                    {
                        var a=p[i];var b=p[(i+1)%count];
                        var edge=b-a;
                        if((a.y>y)!=(b.y>y) && x<a.x+edge.x*(y-a.y)/edge.y)inside=!inside;
                        var delta=new Vector2(x-a.x,y-a.y);
                        var v=delta-edge*Mathf.Clamp01(Vector2.Dot(delta,edge)/edge.sqrMagnitude);
                        float dist=v.sqrMagnitude;
                        if(dist>=d2)continue;
                        d2=dist;
                        light=-v.y+.32f*mirror*v.x;
                    }
                    float d=Mathf.Sqrt(d2)*(inside?1:-1);
                    float aa=1/layout.scale;
                    if(bevel==0)return new Color(tone,metal,glow,opacity*Mathf.Clamp01(d/aa+.5f));
                    float z=d/bevel;
                    if(z<0)return new Color(.09f,.25f,0,Mathf.Clamp01(1+z)*.56f);
                    if(z<.33f)return new Color(.115f,.39f,0,.96f);
                    if(z<1)
                    {
                        float highlight=light/Mathf.Max(d,.0001f);
                        return new Color(tone*.84f+.115f+highlight*.19f,.79f,0,.97f);
                    }
                    float fleck=Mathf.PerlinNoise(x*9.3f+117,y*7.1f)-.5f;
                    float chip=Mathf.Clamp01(2.6f-z)*Mathf.Clamp01((fleck-.11f)*5);
                    return new Color(tone+.12f*chip+.028f*fleck,metal,glow,opacity);
                });
            }

            void Fastener(float x,float y,float r)
            {
                Mark(x-r*1.3f,y-r*1.3f,x+r*1.3f,y+r*1.3f,(u,v)=>{
                    u=(u-x)/r;v=(v-y)/r;
                    float d=Mathf.Sqrt(u*u+v*v);
                    if(d>1)return new Color(.08f,.29f,0,Mathf.Clamp01((1.3f-d)*1.5f));
                    if(d>.84f)return new Color(.4f-v*.22f,.72f,0,1);
                    if(d>.63f)return new Color(.09f,.21f,0,1);
                    float hex=Mathf.Max(Mathf.Abs(u),Mathf.Abs(u)*.5f+.866f*Mathf.Abs(v));
                    return new Color(hex<.27f?.14f:.59f+v*.21f,.72f,0,1);
                });
            }

            public void Helmet()
            {
                layout=Brow;
                // 중앙 판의 끝은 원래 눈 사이의 V자보다 위에서 끝난다.
                Panel(.70f,.2f,.90f,.072f,0, -1.04f,92.14f, 1.04f,92.14f, .69f,89.14f,
                    .46f,88.61f, 0,88.23f, -.46f,88.61f, -.69f,89.14f);
                Panel(.27f,.48f,1,.045f,0, -.56f,91.84f, .56f,91.84f, .45f,91.04f, 0,90.78f, -.45f,91.04f);
                for(int k=0;k<3;k++)
                {
                    float y=91.64f-k*.215f,w=.39f-k*.055f;
                    Panel(.6f,.79f,1,0,0, -w,y, w,y, w-.03f,y-.083f, .03f-w,y-.083f);
                }
                Panel(.21f,.64f,.99f,.051f,0, -.29f,87.25f,.29f,87.25f,0,86.12f);
                for (mirror=-1;mirror<=1;mirror+=2)
                {
                    Panel(.72f,.19f,.79f,.066f,0, 1.55f,91.96f, 2.95f,90.14f, 3.17f,89.42f,
                        3.01f,88.89f, 2.51f,88.47f, 1.68f,89.26f, 1.35f,90.22f);
                    Fastener(2.71f,89.57f,.113f);
                    Panel(.27f,.42f,.82f,.035f,0, 1.46f,88.55f, 1.60f,88.97f, 1.76f,88.82f, 1.61f,88.41f);
                    // 눈 아래의 볼과 관자놀이
                    Panel(.295f,.52f,.91f,.068f,0, .93f,85.34f, 2.96f,87.38f, 3.17f,86.77f, 2.78f,85.61f,
                        2.12f,85.01f, 1.49f,84.16f, 1.18f,84.04f, 1.04f,84.65f);
                    for(int k=0;k<3;k++)
                    {
                        float x=1.58f+.33f*k,y=85.47f+.27f*k;
                        Panel(.102f,.21f,1,.032f,0, x,y, x+.175f,y+.15f, x+.04f,y-.47f, x-.13f,y-.61f);
                    }
                    Fastener(2.78f,86.48f,.112f);
                    Panel(.29f,.42f,.84f,.052f,0, .10f,84.68f,.66f,85.04f,.74f,84.31f,.22f,83.13f,.10f,83.03f);
                    // 눈은 원본의 발광 경계에 맞춘다.
                    Panel(.102f,.45f,1,.051f,0, .16f,85.82f, 2.68f,88.83f, 2.92f,88.73f, 2.93f,87.64f, .40f,84.91f);
                    Panel(.24f,.53f,1,0,.83f, .33f,85.62f, 2.65f,87.95f, 2.64f,87.49f, .47f,85.27f);
                    Panel(.5f,.23f,1,0,1, .43f,85.59f, 2.31f,87.48f, 2.29f,87.34f, .47f,85.51f);
                }
                mirror=1;
            }

            public void Temple()
            {
                layout=Hub;
                Mark(-1.86f,86.58f,1.86f,90.32f,(x,y)=>{
                    y-=88.45f;
                    float radius=Mathf.Sqrt(x*x+y*y);
                    float edge=y/Mathf.Max(.001f,radius);
                    if(radius>1.71f)return new Color(.11f,.6f,0,Mathf.Clamp01((1.85f-radius)*7));
                    if(radius>1.56f)return new Color(.49f+.22f*edge,.72f,0,1);
                    if(radius>1.26f)return new Color(.46f,.58f,0,.98f);
                    if(radius>1.15f)return new Color(.28f-.16f*edge,.81f,0,1);
                    if(radius>1.00f)return new Color(.11f,.44f,0,1);
                    if(radius>.89f)return new Color(.57f+.26f*edge,.78f,0,1);
                    if(radius>.73f)return new Color(.68f,.35f,0,1);
                    if(radius>.66f)return new Color(.30f-.2f*edge,.8f,0,1);
                    return new Color(.24f,.51f,0,.99f);
                });
                for(int i=0;i<6;i++)
                {
                    float a=(i+.5f)*Mathf.PI/3;
                    Fastener(1.412f*Mathf.Cos(a),88.45f+1.412f*Mathf.Sin(a),.106f);
                }
                Panel(.55f,.65f,1,.062f,0, -.51f,88.53f,-.36f,88.67f,.5f,88.67f,.5f,88.41f,.31f,88.24f,-.51f,88.24f);
            }

            public void Breastplate()
            {
                layout=Body;
                // 밝은 윗판, 그 아래 이음매, 하단 차콜 프레임. 중앙선은 좌우를 가로지른다.
                Panel(.765f,.14f,.79f,.094f,0, -.45f,77.41f, 1.81f,77.62f, 2.56f,77.34f, 1.92f,75.30f,
                    .46f,74.48f, -.45f,74.48f);
                Panel(.754f,.19f,.82f,.092f,0, 2.13f,75.45f, 2.78f,77.45f, 5.32f,78.41f, 6.23f,79.49f,
                    9.52f,79.37f, 9.91f,78.68f, 6.68f,77.16f);
                Panel(.23f,.58f,.97f,.069f,0, -.5f,74.32f,.37f,74.32f, 4.27f,75.96f,
                    9.93f,78.54f, 9.99f,78.26f, 4.16f,75.55f, .40f,73.94f, -.5f,73.94f);
                Panel(.52f,.41f,.78f,.095f,0, 2.04f,74.32f, 6.06f,76.19f, 9.85f,77.98f, 9.98f,76.73f,
                    6.38f,74.86f, 4.33f,72.47f, 2.78f,71.82f, 2.17f,71.85f);
                Panel(.24f,.37f,.96f,.056f,0, 3.32f,73.98f, 5.64f,75.13f, 5.19f,74.50f, 3.22f,73.49f);
                Panel(.61f,.8f,1,0,0, 3.53f,73.95f, 5.23f,74.81f, 5.05f,74.59f, 3.52f,73.80f);
                Panel(.37f,.59f,.9f,.075f,0, -.4f,73.64f,.35f,73.64f,1.79f,74.23f,
                    1.84f,72.1f, 1.23f,71.75f,-.4f,71.75f);
                Panel(.135f,.43f,1,.062f,0, -.2f,73.35f, .41f,73.35f, 1.43f,73.78f,
                    1.46f,72.34f,1.08f,72.11f,-.2f,72.11f);
                for(int k=0;k<3;k++)
                {
                    float y=73.08f-k*.30f;
                    Panel(.51f,.72f,1,.029f,0, -.16f,y, .43f,y, 1.13f,y+.27f, 1.1f,y+.12f, .44f,y-.14f, -.16f,y-.14f);
                }
                Fastener(1.73f,76.96f,.15f);
                Fastener(3.39f,77.02f,.155f);
                Fastener(8.97f,78.97f,.15f);
                Fastener(2.68f,72.36f,.158f);
                Fastener(8.82f,76.62f,.175f);
                for(int k=0;k<2;k++)
                {
                    float x=6.85f+k*.385f;
                    Panel(.31f,.52f,.87f,0,0, x,79.09f, x+.23f,79.09f, x-.07f,78.26f, x-.37f,78.13f);
                }
            }
        }
    }
}
