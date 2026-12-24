using System;
using System.Collections.Generic;
using UnityEngine;
using HarmonyLib;
using BepInEx.Logging;
using Object=UnityEngine.Object;
namespace Pala144 {
internal sealed class Damage {
    static readonly System.Reflection.FieldInfo critical=AccessTools.Field(typeof(Turbojet),"criticalParts");
    static readonly System.Reflection.FieldInfo operable=AccessTools.Field(typeof(Turbojet),"operable");
    static readonly System.Reflection.FieldInfo condition=AccessTools.Field(typeof(Turbojet),"condition");
    readonly Dictionary<string,Transform> groups;
    readonly Dictionary<string,UnitPart> parts=new Dictionary<string,UnitPart>();
    readonly ManualLogSource log;
    readonly Transform root;
    readonly List<Debris> debris=new List<Debris>();
    readonly Side[] sides=new Side[2];
    readonly Zone fore,centre,aft,nose,noseBay,glass;
    readonly bool[] gearOk={true,true,true};
    readonly Vector3 impact;
    public bool HasGear(int index)=>gearOk[index];
    public bool HasEngine(int index)=>!sides[index].ejected;
    public bool HasHullSplit=>fractureAt>0;
    public bool HullCutAt(Vector3 position)=>fractureAt>0 && root.InverseTransformPoint(position).z < -fractureAt;
    bool live;
    float fractureAt;
    Transform section;
    List<Mesh> sectionMeshes;
    void Fragment(Transform tr,Vector3 pos,Mesh mesh){
        if(!section||pos.z> -fractureAt+.35f){Toss(tr,pos,mesh);return;}
        tr.SetParent(section,false);
        sectionMeshes.Add(mesh);
    }
    void ReleaseSection(){
        if(!section)return;
        if(section.childCount==0)Object.Destroy(section.gameObject);
        else {
            Toss(section,new Vector3(0,-1,-fractureAt),null,true);
            debris[debris.Count-1].sectionMeshes=sectionMeshes;
        }
        section=null;sectionMeshes=null;
    }
    sealed class Debris {
        public Transform t; public Mesh owned; public bool heavy;
        public Vector3 centerLocal,position,velocity,axis;
        public float spin;
        public float age;
        public List<Mesh> sectionMeshes;
        public void DestroyFragment(){
            if(owned)Object.Destroy(owned);
            if(sectionMeshes!=null)foreach(var m in sectionMeshes)if(m)Object.Destroy(m);
            if(t)Object.Destroy(t.gameObject);
        }
    }
    sealed class Zone {
        readonly UnitPart[] parts;
        public bool detached;
        public float loss;
        public Zone(params UnitPart[] parts){this.parts=parts??Array.Empty<UnitPart>();}
        public void Read(){
            detached=false;loss=0;
            foreach(var p in parts){
                if(ReferenceEquals(p,null))continue;
                if(!p||p.IsDetached()){detached=true;loss=1;break;}
                loss=Mathf.Max(loss,Mathf.Clamp01(1-p.hitPoints*.01f));
            }
        }
    }
    sealed class Side {
        public string id;
        public Zone bay;
        public Zone wing,tip,fin,pod,inner,end,mount; public bool ejected; public float endCut,midCut;
        public Turbojet engine;
        public Light fire;
        public bool failed;
        public float nextRead,loss;
        public int stage;
        public Transform[] panels;
    }
    UnitPart Part(string key)=>parts.TryGetValue(key,out var p)?p:null;
    public Damage(Transform root,Dictionary<string,Transform> groups,KR44View refs,ManualLogSource log){
        this.root=root;this.groups=groups;this.log=log;
        if(refs&&refs.bones!=null){
            for(int i=0;i<refs.bones.Length;i++){
                var t=refs.bones[i];
                if(!t)continue;
                var part=refs.owners!=null&&i<refs.owners.Length?refs.owners[i]:t.GetComponentInParent<UnitPart>(true);
                if(part)parts[t.name]=part;
            }
        }
        impact=new Vector3(root.GetInstanceID()%4==0?-.58f:.58f,-.53f,.24f+Mathf.Sin(root.GetInstanceID()*.55f)*.45f);
        noseBay=new Zone(Part("gear_F_unsprung"),Part("gear_F_sprung"),Part("gearDoor_FFL"));
        glass=new Zone(Part("canopy_F"),Part("canopy_R"));
        fore=new Zone(Part("fuselage_F"),Part("cockpit"));
        centre=new Zone(Part("fuselage_R"));
        aft=new Zone(Part("tail"));
        nose=new Zone(Part("nose"));
        for(int i=0;i<2;i++){
            string id=i==0?"L":"R";
            var s=sides[i]=new Side{id=id};
            s.engine=refs&&refs.engines?.Length==2?refs.engines[i]:null;
            var criticalParts=s.engine?critical?.GetValue(s.engine) as UnitPart[]:null;
            s.pod=new Zone(criticalParts!=null&&criticalParts.Length>0?criticalParts:new[]{Part("engine_"+id)});
            s.bay=new Zone(Part("gear_"+id+"_sprung"),Part("gear_"+id+"_unsprung"),Part("gearDoor_"+id));
            s.inner=new Zone(Part("wingRoot_"+id));
            s.wing=new Zone(Part("wing1_"+id),Part("wing1_F"+id));
            s.tip=new Zone(Part("wing2_"+id),Part("wing2_F"+id));
            s.end=new Zone(Part("wingtip_"+id));s.mount=new Zone(Part("engine_"+id));
            var rand=new System.Random(root.GetInstanceID()+i);
            s.endCut=6.7f+(float)rand.NextDouble()*.85f;s.midCut=4.45f+(float)rand.NextDouble()*1.5f;
            s.fin=new Zone(Part("tail_"+id));
            string[] keys={"RearCover","FrontCover","Pod","Burner","Nozzle","InnerEngine","Root","RootCover","Wing","WingCover","TipCover","InnerWing","Elevon","Fin","FinCover","InnerFin","Rudder","Tailplane","Canard","CanardCover","InnerCanard"};
            s.panels=Array.ConvertAll(keys,k=>groups[k+id]);
            var g=new GameObject("Scorch "+id);
            g.transform.SetParent(root,false);
            g.transform.localPosition=new Vector3(i==0?-.84f:.84f,-.24f,-11.75f);
            s.fire=g.AddComponent<Light>();s.fire.type=LightType.Point;
            s.fire.shadows=LightShadows.None;s.fire.color=new Color(1,.19f,.026f);s.fire.range=2.3f;s.fire.enabled=false;
            log.LogInfo($"Damage {id} | critical={criticalParts?.Length} root={Part("wingRoot_"+id)?.name} wing={Part("wing1_"+id)?.name} tip={Part("wing2_"+id)?.name} tail={Part("tail_"+id)?.name}");
        }
    }
    readonly Dictionary<Transform,Fracture> cuts=new Dictionary<Transform,Fracture>();
    void Toss(Transform t,Vector3 pivot,Mesh owned=null,bool heavy=false){
        if(debris.Count>=32&&!heavy){Object.Destroy(t.gameObject);if(owned)Object.Destroy(owned);return;}
        float side=pivot.x<0?-1:1;
        float variation=Mathf.Abs(t.GetInstanceID()%11)*.1f;
        Bounds bounds=default;
        bool found=false;
        foreach(var renderer in t.GetComponentsInChildren<MeshRenderer>(true)){
            var mesh=renderer.GetComponent<MeshFilter>()?.sharedMesh;
            if(!renderer.enabled||!mesh||mesh.vertexCount==0)continue;
            var extent=mesh.bounds.extents;
            var center=mesh.bounds.center;
            for(int corner=0;corner<8;corner++){
                var offset=new Vector3((corner&1)==0?-extent.x:extent.x,
                    (corner&2)==0?-extent.y:extent.y,(corner&4)==0?-extent.z:extent.z);
                var local=t.InverseTransformPoint(renderer.transform.TransformPoint(center+offset));
                if(!found){bounds=new Bounds(local,Vector3.zero);found=true;}else bounds.Encapsulate(local);
            }
        }
        var centerLocal=found?bounds.center:t.InverseTransformPoint(root.TransformPoint(pivot));
        var position=t.TransformPoint(centerLocal);
        var body=root.GetComponentInParent<Rigidbody>();
        var kick=root.TransformDirection(new Vector3(side*(2+variation*3),heavy?-3:variation*4,-4-variation*5));
        var velocity=(body?body.GetPointVelocity(position):Vector3.zero)+kick;
        t.SetParent(null,true);
        debris.Add(new Debris{t=t,centerLocal=centerLocal,position=position,owned=owned,heavy=heavy,velocity=velocity,
            axis=root.TransformDirection(new Vector3(.65f+variation,side*.44f,side*.38f)).normalized,
            spin=heavy?45+38*variation:80+95*variation});
    }
    void DropEngine(Side s){
        var pod=new GameObject("Separated core "+s.id).transform;pod.SetParent(root,false);
        foreach(int idx in new[]{5,3,4}){
            var clone=Object.Instantiate(s.panels[idx],pod,false);clone.gameObject.SetActive(true);
            foreach(var f in clone.GetComponentsInChildren<MeshRenderer>(true))
                if(f.sharedMaterial&&f.sharedMaterial.renderQueue>=3000)f.enabled=false;
        }
        Toss(pod,new Vector3(s.id=="L"?-.84f:.84f,-1.18f,-10.1f),null,true);
    }
    void Show(Transform t,bool show,bool shed=false){
        if(t.gameObject.activeSelf==show)return;
        if(!show&&live&&shed&&debris.Count<32){
            var r=t.GetComponentInChildren<Renderer>();
            if(r){
                var copy=Object.Instantiate(t,root,false);copy.name="Torn "+t.name;
                Toss(copy,root.InverseTransformPoint(r.bounds.center));
            }
        }
        t.gameObject.SetActive(show);
    }
    bool Cut(Transform t,float r,float span=0,float aftCut=0,float cockpit=0){
        if(!cuts.TryGetValue(t,out var f)){
            if(r==0&&span==0&&aftCut==0&&cockpit==0)return false;
            cuts[t]=f=new Fracture(t,t.GetInstanceID(),Fragment);
        }
        return f.Apply(r,span,aftCut,live&&(section||debris.Count<30),cockpit,impact);
    }
    static float Hole(float loss,float max){
        if(loss<.025f)return 0;
        return max*(.10f+.15f*Mathf.Ceil(Mathf.Clamp01(loss)*6));
    }
    internal static bool Supported(int group,bool bay,float width){
        if(group==1)return bay;
        float x=group==2?Stations.InboardX:Stations.OutboardX;
        return width==0 || width>=x+.12f;
    }
    bool bayIntact=true;
    readonly float[] spanLeft=new float[2];
    public bool Supports(int group,int side)=>Supported(group,bayIntact,spanLeft[side]);
    public bool HasTip(int side){
        var s=sides[side];
        return fractureAt==0&&!s.inner.detached&&!s.wing.detached&&!s.tip.detached&&!s.end.detached&&s.tip.loss<=.9f&&s.end.loss<=.8f&&!centre.detached;
    }
    public void Verify(){
        live=false;
        if(Supported(1,false,0)||Supported(2,false,2.96f)||Supported(3,false,2.96f)||
           !Supported(2,true,4.45f)||Supported(3,true,4.45f)||!Supported(3,true,6.7f)||
           !Supported(1,true,0)||!Supported(3,true,0))throw new Exception("Store support mismatch");
        var wing=groups["WingL"];
        if(!Cut(wing,0,5.6f)||!Cut(groups["RearCoverR"],.68f))throw new Exception("Fracture test failed");
        bool kept=false;
        foreach(var f in wing.GetComponentsInChildren<MeshFilter>(true)){
            if(f.sharedMesh.vertexCount==0)continue;
            kept=true;if(f.sharedMesh.bounds.min.x< -6.15f)throw new Exception("Tip cut overflow");
        }
        if(!kept)throw new Exception("Whole wing removed");
        Cut(wing,0);Cut(groups["RearCoverR"],0);
        DropEngine(sides[0]);
        if(debris.Count!=1||debris[0].t.childCount!=3||debris[0].t.parent)throw new Exception("Engine separation");
        Object.Destroy(debris[0].t.gameObject);debris.Clear();
        if(!Cut(groups["Airframe"],0,0,0,1.12f)||!Cut(groups["Canopy"],0,0,0,1.08f))throw new Exception("Cockpit opening");
        Cut(groups["Canopy"],0);Cut(groups["Airframe"],0);
        if(!Cut(groups["Airframe"],0,0,7.6f))throw new Exception("Fuselage breakup");
        if(!Cut(groups["Airframe"],0,0,3.55f))throw new Exception("Progressive hull fracture");
        foreach(var f in groups["Airframe"].GetComponentsInChildren<MeshFilter>(true))
            if(f.sharedMesh.vertexCount>0&&f.sharedMesh.bounds.min.z< -4.1f)throw new Exception("Hull cut overflow");
        Cut(groups["Airframe"],0);
        log.LogInfo("FRACTURE PASS | cockpit, partial wing, nacelle puncture, separated engine, fuselage split and repair");
    }
    public void Dispose(){
        foreach(var f in cuts.Values)f.Dispose();
        foreach(var d in debris){
            d.DestroyFragment();
        }
        debris.Clear();
    }
    public void Tick(bool test=false){
        fore.Read();centre.Read();aft.Read();nose.Read();
        int mounts=0,roots=0;
        foreach(var side in sides){
            side.mount.Read();side.inner.Read();side.pod.Read();
            if(side.mount.detached||side.mount.loss>=.98f||side.pod.detached)mounts++;
            if(side.inner.detached||side.inner.loss>=.95f)roots++;
        }
        float split=0;
        if(!test){
            if(fore.detached && (centre.detached || centre.loss>=.98f))split=3.55f;
            else if(centre.detached || centre.loss>=.98f && roots==2)split=7.35f;
            else if(aft.detached)split=10.45f;
        }
        if(split>0&&fractureAt>0)split=Mathf.Min(split,fractureAt);
        bool tearing=split>0&&split!=fractureAt&&live;
        if(tearing){
            log.LogInfo($"Hull fracture {split:F2} m | fore={fore.loss:F2} centre={centre.loss:F2} aft={aft.loss:F2} mounts={mounts} roots={roots}");
        }
        fractureAt=split;
        bool breakup=split>0;
        float rear=Mathf.Max(aft.loss,centre.loss*.72f);
        float body=Mathf.Max(centre.loss,rear);
        noseBay.Read();glass.Read();
        float frontLoss=Mathf.Max(fore.loss,Mathf.Max(glass.loss,nose.loss*.69f));
        if(split==3.55f)frontLoss=1;
        float puncture=Hole(frontLoss,1.42f);
        gearOk[0]=!fore.detached&&!noseBay.detached&&!breakup&&noseBay.loss<.99f&&fore.loss<.92f;
        bool frontDoors=gearOk[0]&&noseBay.loss<.66f&&fore.loss<.69f;
        Show(groups["NoseDoorL"],frontDoors,true);Show(groups["NoseDoorR"],frontDoors,true);
        bool lostGlass=frontLoss>.82f||glass.detached;
        Show(groups["Canopy"],!lostGlass,true);
        if(!lostGlass)Cut(groups["Canopy"],0,0,0,puncture*.83f);
        Cut(groups["Deck"],0,0,0,puncture*.67f);
        bool instruments=frontLoss<.94f;
        Show(groups["tacScreen"],instruments);Show(groups["Stick"],instruments);Show(groups["Throttle"],instruments);
        Show(groups["Seat"],!fore.detached&&split!=3.55f);
        
        Cut(groups["HullNose"],Hole(nose.loss,1.05f));
        // Keep canopy, cockpit and nose debris independent of the heavy rear section.
        if(tearing){
            section=new GameObject("KR44 fuselage section").transform;
            section.SetParent(root,false);sectionMeshes=new List<Mesh>();
        }
        Cut(groups["HullFore"],Hole(frontLoss,1.65f),0,split);
        Cut(groups["HullCentre"],Hole(centre.loss,1.8f),0,split);
        Cut(groups["HullAft"],Hole(rear,1.85f),0,split);
        Cut(groups["SpineCover"],Hole(body,1.4f),0,split,puncture);
        Cut(groups["Airframe"],Hole(body,1.4f),0,split,puncture);
        Cut(groups["InnerBody"],0,0,split);
        ReleaseSection();
        Show(groups["Probe"],!nose.detached,true);
        Show(groups["Cannon"],!fore.detached && !nose.detached && split!=3.55f);
        bool bodyOpen=test||breakup||frontLoss>=.025f||body>=.025f||nose.loss>=.025f;
        foreach(var s in sides){
            s.wing.Read();s.tip.Read();s.fin.Read();s.end.Read();
            var p=s.panels;
            bool burn=s.engine&&s.engine.engineFire;
            if(s.engine&&Time.time>=s.nextRead){
                s.nextRead=Time.time+.12f;
                s.failed=operable?.GetValue(s.engine) is bool ok&&!ok;
                s.loss=condition?.GetValue(s.engine) is float c?1-c:0;
            }
            float loss=Mathf.Max(s.loss,s.pod.loss);
            bool missing=split>0 && split<=7.35f || s.mount.detached;
            if(missing&&!s.ejected&&live)DropEngine(s);
            s.ejected=missing;
            bool broken=test||missing||s.failed||loss>.65f;
            float damage=broken?1:Mathf.Max(loss,burn?.59f:rear*.56f);
            bool open=damage>=.025f;
            int stage=missing?4:broken?3:burn?2:open?1:0;
            if(stage!=s.stage&&!test&&live)log.LogInfo($"Damage {s.id} stage={stage} loss={loss:F2} fire={burn} failed={s.failed}");
            s.stage=stage;
            Cut(p[0],Hole(damage,1.55f));Cut(p[1],Hole(damage,1.7f));Cut(p[2],Hole(damage,1.45f));
            for(int j=0;j<3;j++)Show(p[j],!missing,true);
            Show(p[3],!missing);Show(p[4],!missing);Show(p[5],open&&!missing);
            bodyOpen|=open;
            s.fire.enabled=burn&&!missing;
            if(s.fire.enabled)s.fire.intensity=2+4*Mathf.PerlinNoise(Time.time*19,s.id=="L"?7:43);
            bool rootGone=split>0 && split<=7.35f || s.inner.detached;
            s.bay.Read();
            int leg=s.id=="L"?1:2;
            gearOk[leg]=!rootGone&&!s.bay.detached&&s.bay.loss<.99f&&!centre.detached;
            Show(groups[leg==1?"DoorL":"DoorR"],gearOk[leg]&&s.bay.loss<.68f&&centre.loss<.75f&&!missing,true);
            bool gone=rootGone||s.wing.detached;
            float width=gone?2.96f:s.tip.detached||s.tip.loss>.9f?s.midCut:s.end.detached||s.end.loss>.8f?s.endCut:0;
            spanLeft[leg-1]=width;
            float tipLoss=Mathf.Max(s.tip.loss,s.end.loss);
            bool expose=test||width>0||s.inner.loss>=.025f||s.wing.loss>=.025f||tipLoss>=.025f;
            Show(p[6],!rootGone,true);Show(p[7],!rootGone,true);
            Cut(p[6],Hole(s.inner.loss,1.3f));Cut(p[7],Hole(s.inner.loss,1.4f));
            if(!gone){
                Cut(p[8],Hole(s.wing.loss,1.65f),width);Cut(p[9],Hole(s.wing.loss,1.75f),width);
                Cut(p[10],Hole(tipLoss,1.24f),width);Cut(p[12],0,width);
            }
            Show(p[8],!gone,true);Show(p[9],!gone,true);Show(p[10],!gone,true);
            Cut(p[11],0,width);
            Show(p[11],!rootGone&&expose);Show(p[12],!gone,true);
            bool tailGone=s.fin.detached||aft.detached||breakup;
            float finLoss=Mathf.Max(s.fin.loss,rear*.45f);
            Cut(p[13],Hole(finLoss,1.2f));Cut(p[14],Hole(finLoss,1.4f));
            Show(p[13],!tailGone,true);Show(p[14],!tailGone,true);Show(p[15],!tailGone&&(test||finLoss>=.025f));
            Show(p[16],!tailGone,true);Show(p[17],!tailGone,true);
            float canardLoss=Mathf.Max(fore.loss,s.inner.loss*.45f);
            Cut(p[19],Hole(canardLoss,1.16f));
            Show(p[18],split!=3.55f,true);Show(p[19],split!=3.55f,true);Show(p[20],split!=3.55f&&(test||canardLoss>=.025f));
        }
        bool intactBay=(split==0||split>7.35f)&&!centre.detached;
        bayIntact=intactBay;
        Show(groups["BayWell"],intactBay);
        Show(groups["BayL"],intactBay,true);
        Show(groups["BayR"],intactBay,true);
        Show(groups["InnerBody"],bodyOpen);
        for(int i=debris.Count-1;i>=0;i--){
            var d=debris[i];float dt=Time.deltaTime;d.age+=dt;
            if(d.age>(d.heavy?3.2f:1.9f)){d.DestroyFragment();debris.RemoveAt(i);continue;}
            d.velocity+=Vector3.down*(9.81f*dt);
            d.position+=d.velocity*dt;
            d.t.rotation=Quaternion.AngleAxis(d.spin*dt,d.axis)*d.t.rotation;
            d.t.position+=d.position-d.t.TransformPoint(d.centerLocal);
        }
        live=!test;
    }
}
}









