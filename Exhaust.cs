using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
namespace Pala144 {
internal sealed class Exhaust:IDisposable {
    sealed class Petal {
        internal Mesh mesh;
        internal Vector3[] original,work;
        internal float[] weights;
    }
    readonly List<Petal> petals=new List<Petal>();
    readonly Transform anchor,haze;
    readonly JetNozzle nozzle;
    readonly Turbojet engine;
    readonly int side;
    readonly Transform jet,halo;
    readonly Material light,bloom,hot;
    readonly Vector3 exhaustPoint=new Vector3(0,0,-.858f);
    float last=-1;
    float heat;
    float blueFade;
    readonly Transform face;
    static Mesh volume;
    static Texture3D gas;
    static Shader program;
    static bool attempted;
    static AssetBundle bundle;
    static void Prepare(){
        if(attempted)return;
        attempted=true;
        try{
            using(var stream=typeof(Exhaust).Assembly.GetManifestResourceStream("PALA.Plume"))
            using(var reader=new System.IO.BinaryReader(stream)){
                bundle=AssetBundle.LoadFromMemory(reader.ReadBytes((int)stream.Length));
            }
            if(!bundle)throw new Exception("Unity could not open kr44plume");
            var shader=bundle.LoadAsset<Shader>("Assets/Plume.shader");
            if(!shader||!shader.isSupported)throw new Exception("Unsupported plume shader");
            const int size=32;
            gas=new Texture3D(size,size,size,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Bilinear};
            var rng=new System.Random(144);
            var noise=new Color32[size*size*size];
            for(int i=0;i<noise.Length;i++)noise[i]=new Color32((byte)rng.Next(18,238),(byte)rng.Next(18,238),(byte)rng.Next(36,256),255);
            gas.SetPixels32(noise);gas.Apply(false,true);
            volume=new Mesh{name="R9 exhaust bounds"};
            volume.vertices=new[]{new Vector3(-1,-1,-1),new Vector3(1,-1,-1),new Vector3(1,1,-1),new Vector3(-1,1,-1),
              new Vector3(-1,-1,0),new Vector3(1,-1,0),new Vector3(1,1,0),new Vector3(-1,1,0)};
            volume.triangles=new[]{0,2,1,0,3,2,4,5,6,4,6,7,0,4,7,0,7,3,1,2,6,1,6,5,2,3,7,2,7,6,0,1,5,0,5,4};
            volume.RecalculateBounds();program=shader;
            Revenant.Log.LogInfo("R9 VOLUME READY "+shader.name);
        }catch(Exception e){Revenant.Log.LogWarning("Using fallback exhaust "+e.Message);}
    }
    readonly bool volumetric;

    static Mesh ribbon,disc;
    static Texture2D jetMap,haloMap,faceMap;
    // Axis-aligned billboard, with the short edge locked to the nozzle.
    // Scroll the turbulent filaments downstream, with both ends pinned.
    readonly Vector2[] flowUV=new Vector2[33*13];
    Mesh flow;
    void Flow(float phase){
        bool create=!flow;
        var v=create?new Vector3[flowUV.Length]:null;
        var indices=create?new List<int>():null;
        for(int j=0;j<=32;j++){
            float b=j/32f,env=b*(1-b);
            float bend=Mathf.Sin(b*17-phase*19)+.4f*Mathf.Sin(b*33-phase*31);
            for(int i=0;i<=12;i++){
                int k=j*13+i;
                float a=i/12f;
                if(create){
                    v[k]=new Vector3(a*2-1,0,-b);
                    if(i<12&&j<32)indices.AddRange(new[]{k,k+1,k+13,k+1,k+14,k+13});
                }
                float w=Mathf.Sin(11*a+25*b-phase*28);
                flowUV[k]=new Vector2(a+env*a*(1-a)*(.39f*bend+.19f*w),b+env*(.11f*w+.055f*bend));
            }
        }
        if(create){
            flow=new Mesh{name="Convected exhaust"};flow.MarkDynamic();flow.vertices=v;
            flow.SetTriangles(indices,0);flow.RecalculateNormals();flow.RecalculateBounds();
        }
        flow.uv=flowUV;
    }
    static Mesh Quad(bool axial){
        var m=new Mesh{name=axial?"Reheat sheet":"Exit radiance"};
        m.vertices=axial?new[]{new Vector3(-1,0,0),new Vector3(1,0,0),new Vector3(1,0,-1),new Vector3(-1,0,-1)}:
            new[]{new Vector3(-1,-1,0),new Vector3(1,-1,0),new Vector3(1,1,0),new Vector3(-1,1,0)};
        m.uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};
        m.triangles=new[]{0,1,2,0,2,3};m.RecalculateNormals();m.RecalculateBounds();return m;
    }
    static float Fall(float a,float b,float v){
        float t=Mathf.Clamp01((v-a)/(b-a));return 1-t*t*(3-2*t);
    }
    static Texture2D Ramp(int layer){
        const int w=256,h=512;
        var t=new Texture2D(w,h,TextureFormat.RGBA32,true,true){wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
        var pixels=new Color32[w*h];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            float a=2*x/(w-1f)-1,b=y/(h-1f);
            Color c;
            if(layer==2){
                float r=Mathf.Sqrt(a*a+(2*b-1)*(2*b-1));
                float angle=Mathf.Atan2(2*b-1,a);
                float inner=Mathf.Abs(r-.39f);
                float outer=Mathf.Abs(r-.74f);
                float bands=Fall(.018f,.061f,Mathf.Min(inner,outer));
                float spokes=Fall(.013f,.046f,Mathf.Abs(Mathf.Sin(5*angle))*r)*
                             (1-Fall(.25f,.38f,r))*Fall(.81f,.93f,r);
                float glow=.19f+.23f*Fall(.02f,.24f,Mathf.Min(inner,outer));
                float intensity=(glow+.62f*bands+.46f*spokes)*Fall(.84f,1,r);
                c=new Color(1,1,1,Mathf.Clamp01(intensity));
            }else{
                bool inner=layer==0;
                float noise=Mathf.PerlinNoise(7+10*a,2+14*b)-.5f;
                float curl=Mathf.PerlinNoise(3+29*a,7+9*b)-.5f;
                float d=Mathf.Abs(a+b*(.065f*noise+.026f*curl+.018f*Mathf.Sin(17*b)));
                float width=inner?.82f-.39f*b:.61f+.28f*b;
                float q=d/width;
                float pulse=.5f+.5f*Mathf.Cos(19*b+4*b*b);
                float edge=Fall(.84f,1,b)*Fall(.81f,.99f,Mathf.Abs(a));
                float intensity=inner?Fall(.08f,.97f,q)*(.76f+.24f*pulse)*Mathf.Pow(1-b,1.08f):
                    Mathf.Exp(-2.4f*q*q)*Mathf.Pow(1-b,1.15f)*Fall(.68f,1.04f,q);
                float baseGlow=Fall(0,.19f,b);
                c=inner?new Color(1,.17f+.15f*baseGlow+.05f*pulse,.038f+.058f*baseGlow,intensity):
                    new Color(1,.114f+.09f*baseGlow,.035f,intensity);
                c.a=Mathf.Clamp01(c.a*edge*(1+(.38f+.71f*b)*noise+.59f*curl));
            }
            float mask=Mathf.Sqrt(c.a);
            pixels[y*w+x]=new Color(c.r*mask,c.g*mask,c.b*mask,mask);
        }
        t.SetPixels32(pixels);t.Apply(true,true);return t;
    }
    void Orient(ScriptableRenderContext context,Camera camera){
        if(!jet||!jet.gameObject.activeSelf||!camera)return;
        var eye=anchor.InverseTransformDirection(camera.orthographic?-camera.transform.forward:
            camera.transform.position-jet.position);
        var roll=Quaternion.AngleAxis(Mathf.Atan2(-eye.x,eye.y)*Mathf.Rad2Deg,Vector3.forward);
        jet.localRotation=halo.localRotation=roll;
    }
    static Material Add(Texture tex){
        var shader=Shader.Find("Universal Render Pipeline/Unlit");
        if(!shader)shader=Shader.Find("Universal Render Pipeline/Lit");
        var m=new Material(shader){name="R8 additive heat",renderQueue=3020};
        m.SetFloat("_Surface",1);m.SetFloat("_Blend",2);m.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);m.SetFloat("_DstBlend",1);
        m.SetFloat("_ZWrite",0);m.SetFloat("_Cull",0);
        m.SetOverrideTag("RenderType","Transparent");m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        if(tex)m.SetTexture("_BaseMap",tex);
        if(m.HasProperty("_EmissionColor")){m.EnableKeyword("_EMISSION");if(tex)m.SetTexture("_EmissionMap",tex);}
        foreach(string pass in new[]{"ShadowCaster","DepthOnly","DepthNormals"})m.SetShaderPassEnabled(pass,false);
        return m;
    }
    static void Bright(Material m,Color c){
        m.SetVector("_BaseColor",(Vector4)c);
        if(m.HasProperty("_EmissionColor"))m.SetVector("_EmissionColor",(Vector4)c);
    }
    Transform Piece(string n,Mesh m,Material mat,Vector3 at){
        var go=new GameObject(n);go.layer=anchor.gameObject.layer;
        go.transform.SetParent(anchor,false);go.transform.localPosition=at;
        go.AddComponent<MeshFilter>().sharedMesh=m;
        var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=mat;r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
        return go.transform;
    }
    public Exhaust(Transform t,Transform mist,JetNozzle nozzle,Turbojet engine,int side){
        anchor=t;this.nozzle=nozzle;this.engine=engine;this.side=side;haze=mist;
        foreach(var f in t.GetComponentsInChildren<MeshFilter>(true)){
            var mesh=f.mesh;mesh.MarkDynamic();
            var vs=mesh.vertices;
            petals.Add(new Petal{mesh=mesh,original=vs,work=new Vector3[vs.Length],weights=vs.Select(v=>Mathf.InverseLerp(.015f,.85f,-v.z)).ToArray()});
        }
        Prepare();
        volumetric=program;
        if(!disc){disc=Quad(false);faceMap=Ramp(2);}
        hot=Add(faceMap);
        if(volumetric){
            light=new Material(program){name="Revenant volume",renderQueue=3018};
            light.SetTexture("_Flow",gas);light.SetFloat("_Phase",side*2.72f);
            jet=Piece("Reheat volume",volume,light,exhaustPoint);
        }else{
            if(!ribbon){ribbon=Quad(true);jetMap=Ramp(0);haloMap=Ramp(1);}
            light=Add(jetMap);bloom=Add(haloMap);Flow(0);
            jet=Piece("Amber core",flow,light,exhaustPoint);
            halo=Piece("Hot shear layer",flow,bloom,exhaustPoint);
            RenderPipelineManager.beginCameraRendering+=Orient;
        }
        face=Piece("Incandescent exit",disc,hot,exhaustPoint+Vector3.forward*.40f);
        Update(0,0);
    }
    public void Update(float dry,float ab){
        float radius=1.035f-.16f*dry+.175f*ab;
        if(Mathf.Abs(radius-last)>.002f){
            foreach(var p in petals){
                for(int i=0;i<p.work.Length;i++){
                    var v=p.original[i];float s=1+(radius-1)*p.weights[i];
                    p.work[i]=new Vector3(v.x*s,v.y*s,v.z);
                }
                p.mesh.vertices=p.work;
            }
            last=radius;
        }
        if(haze)haze.position=anchor.TransformPoint(exhaustPoint);
        float phase=Time.time+side*1.43f;
        float flicker=.97f+.06f*Mathf.PerlinNoise(phase*19,3+side);
        bool on=ab>.008f;
        if(jet.gameObject.activeSelf!=on){jet.gameObject.SetActive(on);if(halo)halo.gameObject.SetActive(on);}
        float power=Mathf.Sqrt(ab)*flicker;
        if(on&&volumetric){
            jet.localScale=new Vector3(.81f*radius,.81f*radius,(.72f+3.68f*ab)*flicker);
            light.SetFloat("_Power",power*1.06f);
        }else if(on){
            Flow(phase);
            float length=(.61f+3.59f*ab)*flicker;
            jet.localScale=new Vector3(.61f*radius,1,length*.93f);
            halo.localScale=new Vector3(.81f*radius,1,length*(.97f+.05f*Mathf.Sin(phase*27)));
            Bright(light,new Color(1.61f,1.61f,1.61f,1)*new Color(power,power,power,1));
            Bright(bloom,new Color(.79f*power,.79f*power,.79f*power,1));
        }
        face.localScale=new Vector3(.536f*radius,.536f*radius,1);
        bool lit=on||blueFade>.003f;
        if(face.gameObject.activeSelf!=lit)face.gameObject.SetActive(lit);
        if(lit){
            var orange=new Color(1.48f,.40f,.068f,1);
            var cooling=new Color(.18f,.105f,.66f,1);
            Color emission=orange*power+cooling*blueFade;
            emission.a=1;
            Bright(hot,emission);
        }
    }
        public void Tick(bool attached){
        if(!attached){heat=blueFade=0;Update(0,0);return;}
        float ab=nozzle&&nozzle.GetMaxThrust()>0?Mathf.Clamp01(nozzle.GetTotalThrust()/nozzle.GetMaxThrust()):0;
        float dry=engine?Mathf.Clamp01(engine.GetThrustRatio()):nozzle?Mathf.Clamp01(nozzle.thrustRatio):0;
        // Gas clears faster than the visible flame-holder glow.
        heat=Mathf.MoveTowards(heat,ab,Time.deltaTime*(ab>heat?5.5f:7f));
        float residual=ab<.01f?heat:0;
        blueFade=Mathf.Max(residual,Mathf.MoveTowards(blueFade,0,Time.deltaTime*1.15f));
        if(ab>.01f)blueFade=0;
        Update(dry,heat);
    }
    public void Dispose(){
        RenderPipelineManager.beginCameraRendering-=Orient;
        foreach(var p in petals)if(p.mesh)Object.Destroy(p.mesh);
        if(flow)Object.Destroy(flow);
        Object.Destroy(light);if(bloom)Object.Destroy(bloom);Object.Destroy(hot);
    }
}
}





