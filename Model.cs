using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.Rendering;

namespace Pala144
{
    internal sealed class Model
    {
        public readonly HashSet<string> Stock;
        public readonly GameObject Prototype;
        internal readonly Dictionary<Material,Material>[] paintCache={
            new Dictionary<Material,Material>(),new Dictionary<Material,Material>()};
        public int Triangles, Batches;
        public Mesh inboard,outboard;
        public Material rail;
        readonly Dictionary<string,Material> materials = new Dictionary<string, Material>();
        readonly Texture2D[] maps=new Texture2D[23];
        readonly Shader lit;

        static byte[] Bytes(BinaryReader r) => r.ReadBytes(r.ReadInt32());
        static string Text(BinaryReader r) => System.Text.Encoding.UTF8.GetString(Bytes(r));
        static Vector3 V(BinaryReader r) => new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        static Transform Child(Transform parent,string name,Vector3 origin)
        {
            var t=new GameObject(name).transform;
            t.SetParent(parent,false);
            t.localPosition=origin;
            return t;
        }

        readonly Texture2D enamel=PanelTexture("Enamel");
        readonly Texture2D lettering=PanelTexture("Legends");
        static Texture2D PanelTexture(string name){
            using(var stream=typeof(Model).Assembly.GetManifestResourceStream("KR44."+name))
            using(var data=new MemoryStream()){
                stream.CopyTo(data);
                var image=new Texture2D(2,2,TextureFormat.RGBA32,true,false);
                if(!ImageConversion.LoadImage(image,data.ToArray(),true))throw new InvalidDataException(name);
                image.name=name;
                image.wrapMode=TextureWrapMode.Clamp;
                image.anisoLevel=4;
                return image;
            }
        }
        public Model()
        {
            lit=Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Simple Lit") ?? Shader.Find("Standard");
            if(!lit||!lit.isSupported) throw new Exception("Missing supported Lit shader");
            inboard=Stations.Rail(true);outboard=Stations.Rail(false);
            rail=Finish("R8 pylon satin",new Vector3(.16f,.224f,.263f),.37f,.39f,0);
            Prototype=new GameObject("PALA 1.44 | visual template");
            Prototype.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(Prototype);
            using(var source=typeof(Model).Assembly.GetManifestResourceStream("PALA.Visuals"))
            using(var r=new BinaryReader(new GZipStream(source,CompressionMode.Decompress)))
            {
                if(r.ReadInt32()!=14409)throw new InvalidDataException();
                for(int j=0;j<maps.Length;j++){
                    var tex=new Texture2D(2,2,TextureFormat.RGB24,true,j%2==1||j>=16);
                    if(!ImageConversion.LoadImage(tex,Bytes(r),true))throw new Exception("PALA texture "+j);
                    tex.name="PALA "+j;
                    tex.wrapMode=(j==12||j==13)?TextureWrapMode.Repeat:TextureWrapMode.Clamp;
                    tex.filterMode=FilterMode.Trilinear;
                    tex.anisoLevel=4; if(j==2||j==4||j==8){tex.anisoLevel=8;tex.mipMapBias=-.28f;}
                    maps[j]=tex;
                }
                Stock=new HashSet<string>(Text(r).Split('|'));
                Batches=r.ReadInt32();
                for(int k=0;k<Batches;k++){
                    string g=Text(r),n=Text(r);
                    var org=V(r);var color=V(r);
                    float metal=r.ReadSingle(),rough=r.ReadSingle();
                    int tile=r.ReadInt32(),v=r.ReadInt32(),j=r.ReadInt32();
                    var verts=new Vector3[v];var normals=new Vector3[v];var uv=new Vector2[v];
                    float[] raw=new float[v*8];
                    Buffer.BlockCopy(r.ReadBytes(v*32),0,raw,0,v*32);
                    for(int a=0,b=0;a<v;a++,b+=8){
                        verts[a]=new Vector3(raw[b],raw[b+1],raw[b+2]);
                        normals[a]=new Vector3(raw[b+3],raw[b+4],raw[b+5]);
                        uv[a]=new Vector2(raw[b+6],raw[b+7]);
                    }
                    if(g.Contains("Door")&&n=="Ice blue"){
                        tile=1007;n="1007 / Doors";
                        for(int a=0;a<v;a++)uv[a].x-=6;
                    }
                    var ix=new int[j];Buffer.BlockCopy(r.ReadBytes(j*4),0,ix,0,j*4);
                    var mesh=new Mesh{name="144 "+g+" "+n,indexFormat=v>=65535?IndexFormat.UInt32:IndexFormat.UInt16};
                    mesh.vertices=verts;mesh.normals=normals;mesh.uv=uv;mesh.triangles=ix;
                    mesh.RecalculateBounds();
                    if(tile!=0 || n.StartsWith("Flight deck"))mesh.RecalculateTangents();
                    mesh.UploadMeshData(g.StartsWith("Gear")||g.StartsWith("Wheel")||g=="Seat");
                    Triangles+=j/3;
                    var group=Prototype.transform.Find(g)??Child(Prototype.transform,g,org);
                    var t=Child(group,n.Replace('/','-'),Vector3.zero);
                    t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
                    var mr=t.gameObject.AddComponent<MeshRenderer>();
                    mr.sharedMaterial=Finish(n,color,metal,rough,tile);
                    if(n.EndsWith("CanopyGlass")||n.EndsWith("Combiner")||g=="tacScreen")
                        mr.shadowCastingMode=ShadowCastingMode.Off;
                }
            }
            foreach(int side in new[]{-1,1}){
                // Fill the triangular cut-back behind the wing root, keeping the moving tail free.
                var fair=Child(Prototype.transform.Find(side<0?"RootL":"RootR"),"Aft fillet "+side,Vector3.zero);
                var m=new Mesh{name="R8 trailing fairing"};
                var v=new List<Vector3>();var uv=new List<Vector2>();var ix=new List<int>();
                float[] xx={1.37f,1.75f,2.3f,2.70f,3.06f};
                foreach(float x in xx){
                    float forward=8f-.60f*Mathf.Clamp01((x-1.75f)/1.17f)-.31f;
                    foreach(int dir in new[]{1,-1})for(int k=0;k<4;k++){
                        float t=k/3f;
                        float y=Mathf.Lerp(forward,8.29f,t);
                        float h=Mathf.Lerp(.048f,.014f,t);
                        v.Add(new Vector3(side*x,Mathf.Lerp(2.54f,2.495f,t)+h*dir-3.728f,-y-5.765f));
                        uv.Add(new Vector2(x-1.5f,t));
                    }
                }
                for(int i=0;i<4;i++)for(int j=0;j<8;j++){
                    int b=i*8+j,c=i*8+(j==3?7:j==4?0:j<=2?j+1:j-1);
                    ix.AddRange(new[]{b,c,c+8,b,c+8,b+8});
                }
                if(side<0)ix.Reverse();
                m.SetVertices(v);m.SetUVs(0,uv);m.SetTriangles(ix,0);m.RecalculateNormals();m.RecalculateBounds();
                fair.gameObject.AddComponent<MeshFilter>().sharedMesh=m;
                fair.gameObject.AddComponent<MeshRenderer>().sharedMaterial=Finish("Fillet enamel",new Vector3(.293f,.376f,.438f),.16f,.62f,0);
            }
            foreach(string side in new[]{"F","L","R"}){
                var w=Prototype.transform.Find("Wheel"+side);
                w.SetParent(Prototype.transform.Find("Gear"+side),true);
            }
        }

        Material Finish(string name, Vector3 c,float metal,float rough,int tile)
        {
            if(materials.TryGetValue(name,out var m))return m;
            m=new Material(lit){name="144 "+name};materials[name]=m;
            bool glass=name.EndsWith("CanopyGlass")||name.EndsWith("Combiner");
            bool deck=name.StartsWith("Flight deck");
            var col=tile!=0?Color.white:new Color(c.x,c.y,c.z).gamma;
            if(glass){
                col=name.EndsWith("Combiner")?new Color(.38f,.71f,.65f,.115f):new Color(.24f,.41f,.51f,.215f);
                m.SetFloat("_Surface",1);m.SetFloat("_Mode",3);
                m.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);m.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite",0);m.SetOverrideTag("RenderType","Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");m.EnableKeyword("_ALPHABLEND_ON");
                m.SetShaderPassEnabled("ShadowCaster",false);
                m.SetShaderPassEnabled("DepthOnly",false);m.SetShaderPassEnabled("DepthNormals",false);
                m.renderQueue=3000;
            }
            m.SetColor(m.HasProperty("_BaseColor")?"_BaseColor":"_Color",col);
            m.SetFloat("_Metallic",metal);
            m.SetFloat("_Smoothness",glass?.94f:tile!=0&&tile!=1006?.57f:Mathf.Clamp(1-rough,.14f,.82f));
            m.SetFloat("_Cull",0);
            if(!glass && (tile>0||deck && !name.EndsWith("Legend"))){
                int a=tile==0?12:tile==1007?14:(tile-1001)*2;
                if(tile>0&&m.HasProperty("_MetallicGlossMap")){
                    m.SetTexture("_MetallicGlossMap",maps[16+tile-1001]);
                    m.EnableKeyword("_METALLICSPECGLOSSMAP");
                    m.SetFloat("_Smoothness",.92f);
                }
                if(tile!=0||name.EndsWith("Slate")||name.EndsWith("Graphite")||name.EndsWith("Rubber")||name.EndsWith("Alloy"))
                    m.SetTexture(m.HasProperty("_BaseMap")?"_BaseMap":"_MainTex",maps[a]);
                m.SetTexture("_BumpMap",maps[a+1]);m.SetFloat("_BumpScale",tile==0?.56f:tile==1006?.64f:.46f);
                m.EnableKeyword("_NORMALMAP");
            }
            string baseMap=m.HasProperty("_BaseMap")?"_BaseMap":"_MainTex";
            if(name=="KR44 Stencil"){
                m.SetTexture(baseMap,lettering);
                m.SetFloat("_Cutoff",.34f);
                if(m.HasProperty("_AlphaClip"))m.SetFloat("_AlphaClip",1);
                m.EnableKeyword("_ALPHATEST_ON");
                m.SetOverrideTag("RenderType","TransparentCutout");
                m.renderQueue=2450;
            }
            if(name=="KR44 / Phosphate"||name=="KR44 / Anodized"||name=="KR44 / Guard"||name=="KR44 / Bakelite")
                m.SetTexture(baseMap,enamel);
            return m;
        }
        public string Report => $"{Triangles} triangles, {Batches} meshes, {maps.Length} textures, shader={lit.name}";
    }
}
