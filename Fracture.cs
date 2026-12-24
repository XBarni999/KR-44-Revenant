using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
namespace Pala144 {
internal sealed class Fracture : IDisposable {
    struct V {
        public Vector3 p,n; public Vector2 uv; public Vector4 tangent;
        public static V Mid(V a,V b)=>new V {p=(a.p+b.p)*.5f,n=(a.n+b.n).normalized,uv=(a.uv+b.uv)*.5f,tangent=(a.tangent+b.tangent)*.5f};
    }
    sealed class Output {
        readonly List<Vector3> pos=new List<Vector3>(),normal=new List<Vector3>();
        readonly List<Vector2> uv=new List<Vector2>();
        readonly List<Vector4> tan=new List<Vector4>();
        readonly List<int> indices=new List<int>();
        public int Count=>pos.Count;
        void Push(V a){indices.Add(pos.Count);pos.Add(a.p);normal.Add(a.n);uv.Add(a.uv);tan.Add(a.tangent);}
        public void Tri(V a,V b,V c){Push(a);Push(b);Push(c);}
        public Mesh Make(){
            var m=new Mesh{name="R8 fracture",indexFormat=Count>=65535?IndexFormat.UInt32:IndexFormat.UInt16};
            m.SetVertices(pos);m.SetNormals(normal);m.SetUVs(0,uv);m.SetTangents(tan);m.SetTriangles(indices,0);m.RecalculateBounds();return m;
        }
    }
    sealed class Piece {
        public MeshFilter filter;
        public Mesh source,cut;
        public MeshRenderer renderer;
    }
    readonly List<Piece> pieces=new List<Piece>();
    readonly Transform group;
    readonly float phase;
    readonly Vector3 center;
    readonly Action<Transform,Vector3,Mesh> toss;
    float radius,span,slice,breach;
    Vector3 focus;
    Vector3 shift;
    Output keep,drop;
    public Fracture(Transform group,int seed,Action<Transform,Vector3,Mesh> toss){
        this.group=group;this.toss=toss;
        var rand=new System.Random(seed);
        phase=(float)rand.NextDouble()*100;
        int most=-1;Mesh main=null;
        foreach(var f in group.GetComponentsInChildren<MeshFilter>(true)){
            var mesh=f.sharedMesh;
            if(!mesh||!mesh.isReadable)continue;
            pieces.Add(new Piece{filter=f,source=mesh,renderer=f.GetComponent<MeshRenderer>()});
            var size=mesh.bounds.size;
            int score=(int)(1000*size.sqrMagnitude);
            if(score>most){most=score;main=mesh;}
        }
        if(!main)return;
        var ix=main.triangles;var vs=main.vertices;
        float best=-1;
        for(int i=0;i<ix.Length;i+=3){
            var a=vs[ix[i]];var b=vs[ix[i+1]];var c=vs[ix[i+2]];
            float weight=Vector3.Cross(b-a,c-a).magnitude*(float)rand.NextDouble();
            if(weight<=best)continue;
            best=weight;
            float x=.17f+.33f*(float)rand.NextDouble(),y=.15f+.30f*(float)rand.NextDouble();
            center=a*x+b*y+c*(1-x-y);
        }
    }
    float Field(Vector3 p){
        var q=p+shift;
        float hole=radius>0?radius-(p-center).magnitude:-100;
        if(breach>0)hole=Mathf.Max(hole,breach-(q-focus).magnitude);
        return Mathf.Max(hole,Mathf.Max(span>0?Mathf.Abs(q.x)-span:-100,slice>0?-q.z-slice:-100));
    }
    void Split(V a,V b,V c,int depth){
        var mid=(a.p+b.p+c.p)/3;
        float d=Field(mid);
        float ab=(a.p-b.p).sqrMagnitude,bc=(b.p-c.p).sqrMagnitude,ca=(c.p-a.p).sqrMagnitude;
        float len=Mathf.Sqrt(Mathf.Max(ab,Mathf.Max(bc,ca)));
        float rough=span>0||slice>0?.25f:Mathf.Min(.21f,radius*.30f);
        if(Mathf.Abs(d)<len+rough){
            if(len>Mathf.Clamp(radius*.16f,.095f,.18f)&&depth<18){
                if(bc>=ab&&bc>=ca){var v=V.Mid(b,c);Split(b,v,a,depth+1);Split(v,c,a,depth+1);}
                else if(ca>=ab){var v=V.Mid(c,a);Split(c,v,b,depth+1);Split(v,a,b,depth+1);}
                else {var v=V.Mid(a,b);Split(a,v,c,depth+1);Split(v,b,c,depth+1);}
                return;
            }
            var q=mid+shift;
            d+=rough*(.58f*Mathf.Sin(13*q.z+9*q.x+phase)+.42f*Mathf.Sin(21*q.y-17*q.z+phase)+.32f*Mathf.Cos(38*q.x+21*q.z));
        }
        (d>0?drop:keep).Tri(a,b,c);
    }
    public bool Apply(float r,float width,float aft,bool eject,float cockpit,Vector3 point){
        if(radius==r&&span==width&&slice==aft&&breach==cockpit)return false;
        bool more=cockpit>breach||r>radius||width>0&&(span==0||width<span)||aft>0&&(slice==0||aft<slice);
        breach=cockpit;focus=point;
        radius=r;span=width;slice=aft;
        bool changed=false;
        foreach(var part in pieces){
            var f=part.filter;
            if(!f)continue;
            var old=part.cut;
            var m=more&&old?old:part.source;
            part.cut=null;f.sharedMesh=part.source;
            if(r>0||width>0||aft>0||cockpit>0){
                shift=group.localPosition+f.transform.localPosition;
                var vs=m.vertices;var ns=m.normals;var uv=m.uv;var ts=m.tangents;var ix=m.triangles;
                V Get(int i)=>new V{p=vs[i],n=ns[i],uv=i<uv.Length?uv[i]:Vector2.zero,tangent=i<ts.Length?ts[i]:new Vector4(1,0,0,1)};
                keep=new Output();drop=new Output();
                for(int i=0;i<ix.Length;i+=3)Split(Get(ix[i]),Get(ix[i+1]),Get(ix[i+2]),0);
                if(drop.Count>0){
                    changed=true;
                    part.cut=keep.Make();f.sharedMesh=part.cut;
                    if(eject&&more&&(aft>0||drop.Count>=12&&drop.Count<80000)){
                        var fragment=drop.Make();
                        var go=new GameObject("Torn skin"){layer=group.gameObject.layer};
                        go.transform.SetParent(group.parent,false);
                        go.transform.localPosition=shift;go.transform.localRotation=group.localRotation;
                        go.AddComponent<MeshFilter>().sharedMesh=fragment;
                        go.AddComponent<MeshRenderer>().sharedMaterial=part.renderer.sharedMaterial;
                        toss(go.transform,shift+group.localRotation*fragment.bounds.center,fragment);
                    }
                }else if(m==old){part.cut=old;f.sharedMesh=old;}
                keep=drop=null;
            }
            if(old&&old!=part.cut)Object.Destroy(old);
        }
        return changed;
    }
    public void Dispose(){foreach(var p in pieces)if(p.cut)Object.Destroy(p.cut);}
}
}

