using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Pala144 {
    internal sealed class Paint {
        internal static readonly string[] Names={"PALA Original","BDF Breakwater","PALA Nocturne"};
        internal static void Register(AircraftParameters ap){
            // Stock references keep the native colorable equipment and loader valid.
            // Null faction makes each entry available on both sides.
            var source=ap.liveries;
            if(source==null||source.Count==0)throw new InvalidOperationException("KR44: missing donor liveries");
            var list=new List<AircraftParameters.Livery>();
            for(int i=0;i<Names.Length;i++){
                var entry=source[0];
                foreach(var candidate in source){
                    if(!candidate.faction)continue;
                    if(candidate.faction.factionName==(i==1?"Boscali":"Primeva")){entry=candidate;break;}
                }
                list.Add(new AircraftParameters.Livery{name=Names[i],assetReference=entry.assetReference,faction=null});
            }
            ap.liveries=list;
        }

        readonly List<(MeshRenderer renderer,Material original)> parts=new List<(MeshRenderer,Material)>();
        readonly Dictionary<Material,Material>[] cache;
        int current=-1;
        internal Paint(GameObject root,Model model){
            cache=model.paintCache;
            foreach(var r in root.GetComponentsInChildren<MeshRenderer>(true)){
                var m=r.sharedMaterial;
                if(!m)continue;
                if(Tile(m.name)>0 || Trim(m.name,false,out _))parts.Add((r,m));
            }
        }
        internal void AddRail(MeshRenderer rail){if(rail&&rail.sharedMaterial)parts.Add((rail,rail.sharedMaterial));}
        static int Tile(string name){
            if(name.Length>=8&&name.StartsWith("144 100",StringComparison.Ordinal)){
                int n=name[7]-'0';
                if((n>=1&&n<=5)||n==7)return 1000+n;
            }
            return 0;
        }
        static bool Trim(string name,bool dark,out Color c){
            switch(name){
                case "144 Breakwater • fairing":case "144 Pearl grey":case "144 Fillet enamel":case "144 R8 pylon satin":
                    c=dark?new Color(.14f,.17f,.21f):new Color(.30f,.46f,.51f);return true;
                case "144 Ice blue":case "144 Duct • enamel":
                    c=dark?new Color(.15f,.17f,.20f):new Color(.50f,.63f,.69f);return true;
                case "144 Dielectric cap":
                    c=dark?new Color(.08f,.10f,.13f):new Color(.11f,.20f,.26f);return true;
                default:c=default;return false;
            }
        }
        static Texture2D Load(int index,int tile){
            string key="KR44."+(index==1?"Breakwater":"Nocturne")+".Color."+tile+".png";
            using(var stream=typeof(Paint).Assembly.GetManifestResourceStream(key)){
                if(stream==null)throw new InvalidDataException(key);
                using(var reader=new BinaryReader(stream)){
                    var tex=new Texture2D(2,2,TextureFormat.RGB24,true,false);
                    if(!ImageConversion.LoadImage(tex,reader.ReadBytes((int)stream.Length),true)){
                        UnityEngine.Object.Destroy(tex);throw new InvalidDataException(key);
                    }
                    tex.name=key;tex.wrapMode=TextureWrapMode.Clamp;tex.filterMode=FilterMode.Trilinear;tex.anisoLevel=4; if(tile==1002||tile==1003||tile==1005){tex.anisoLevel=8;tex.mipMapBias=-.28f;}
                    return tex;
                }
            }
        }
        Material Resolve(Material original,int index){
            if(index==0)return original;
            var set=cache[index-1];
            if(set.TryGetValue(original,out var result)&&result)return result;
            int tile=Tile(original.name);
            var tex=tile!=0?Load(index,tile):null;
            result=new Material(original){name=Names[index]+" / "+original.name};
            if(tex){
                result.SetTexture(result.HasProperty("_BaseMap")?"_BaseMap":"_MainTex",tex);
                result.SetFloat("_Smoothness",index==2?.80f:.90f);
            }else if(Trim(original.name,index==2,out var c))
                result.SetColor(result.HasProperty("_BaseColor")?"_BaseColor":"_Color",c);
            set[original]=result;
            return result;
        }
        internal void Apply(LiveryKey key){
            int next=key.Type==LiveryKey.KeyType.Builtin&&key.Index>=0&&key.Index<Names.Length?key.Index:0;
            if(current==next)return;
            current=next;
            try{
                foreach(var item in parts)if(item.renderer)item.renderer.sharedMaterial=Resolve(item.original,next);
                Revenant.Log.LogInfo("Livery: "+Names[next]+" | meshes="+parts.Count);
            }catch(Exception e){
                foreach(var item in parts)if(item.renderer)item.renderer.sharedMaterial=item.original;
                Revenant.Log.LogError("Livery fallback to original: "+e);
            }
        }
    }
}
