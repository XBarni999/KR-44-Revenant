using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using UnityEngine;

namespace Pala144
{
    internal sealed class Rig:IDisposable
    {
        readonly ManualLogSource log;
        readonly Aircraft ac;
        readonly Damage damage;
        readonly Paint paint;
        readonly PanelLight backlight;
        readonly bool preview;
        readonly GameObject root;
        readonly Dictionary<Renderer,bool> wheelEffectEnabled=new Dictionary<Renderer,bool>();
        readonly Dictionary<Renderer,bool> saved=new Dictionary<Renderer,bool>();
        readonly Dictionary<string,Transform> joints=new Dictionary<string,Transform>();
        readonly Transform hinge,front,left,right;
        readonly Renderer display,source;
        readonly List<Exhaust> engines=new List<Exhaust>();
        readonly List<(Renderer mount,MeshRenderer skin,int group,int side)> pylons=new List<(Renderer,MeshRenderer,int,int)>();
        float nextDamageFxCheck;
        readonly List<StoreVisual> stores=new List<StoreVisual>(6);
        static Material fallback;
        readonly List<(Transform light,Vector3 point)> lamps=new List<(Transform,Vector3)>();
        readonly HashSet<Transform> lostLights=new HashSet<Transform>();
        void AlignLights(){
            foreach(var item in lamps)if(item.light){
                if(damage!=null&&Mathf.Abs(item.point.x)>7f&&!damage.HasTip(item.point.x<0?0:1)){
                    if(item.light.gameObject.activeSelf){item.light.gameObject.SetActive(false);lostLights.Add(item.light);}
                    continue;
                }
                if(lostLights.Remove(item.light))item.light.gameObject.SetActive(true);
                item.light.position=root.transform.TransformPoint(item.point);
            }
        }
        readonly Transform[] inside;
        readonly int outerLayer,innerLayer;
        readonly Transform stick,throttle,canopy;
        readonly Vector3 fullPower;
        readonly Leg[] legs=new Leg[3];
        readonly Surface[] surfaces=new Surface[2];
        readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        const float scale=.884f;
        bool? wasCockpit;
        bool? down;
        float previousPower;
        readonly float[] travel={-1,-1,-1};
        static float Ease(float a,float b,float v)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,v));
        readonly BayDoor[] ventralDoors;
        static readonly FieldInfo bayTravel=typeof(BayDoor).GetField("openAmount",BindingFlags.NonPublic|BindingFlags.Instance);
        bool bayOpen;

        void PoseBay(float travel){
            float angle=104f*Ease(0,.9f,travel);
            var axis=new Vector3(0,-.049f,1).normalized;
            joints["BayL"].localRotation=Quaternion.AngleAxis(-angle,axis);
            joints["BayR"].localRotation=Quaternion.AngleAxis(angle,axis);
        }

        void UpdateBay(){
            float amount=0;
            foreach(var door in ventralDoors){
                if(!door)continue;
                float value=bayTravel!=null?(float)bayTravel.GetValue(door):(door.IsOpen()?1:0);
                amount=Mathf.Max(amount,value);
            }
            PoseBay(amount);
            bool open=amount>.01f;
            if(open!=bayOpen&&GameManager.IsLocalAircraft(ac))
                log.LogInfo(open?"LOCAL ventral bay opening":"LOCAL ventral bay closed");
            bayOpen=open;
        }

        static void DoorPose(Transform panel,int side,float t,bool nose){
            // Panel coordinates are relative to the outer lip of the closed opening.
            float opening=1-Ease(0,1,t);
            panel.localRotation=Quaternion.AngleAxis(side*(nose?97f:76f)*opening,Vector3.forward);
        }
        sealed class Leg{
            public Transform strut,donorWheel,wheel,driver;
            public Renderer[] visuals,stockFx;
            public bool? hidden;
            public float compression;
            public Vector3 pos;
            public int side;
        }
        sealed class Surface{
            public Transform canard,tail,elevon,rudder,nozzle,door,noseDoor;
            public int side;
        }
        public bool Valid(Aircraft a)=>root&&ac&&a==ac&&root.transform.parent==a.cockpit.transform;
        public Rig(Model model,Aircraft a,ManualLogSource logger,bool test,bool preview=false){
            this.preview=preview;
            ac=a;log=logger;
            var tr=new Dictionary<string,Transform>();
            var refs=a.GetComponent<KR44View>();
            ventralDoors=refs?refs.ventralDoors??Array.Empty<BayDoor>():Array.Empty<BayDoor>();
            if(ventralDoors.Length==0)log.LogWarning("No ventral BayDoor drivers");
            else log.LogInfo("Ventral bay drivers "+ventralDoors.Length);
            void Add(Transform t){if(t&&!tr.ContainsKey(t.name))tr[t.name]=t;}
            if(refs&&refs.bones!=null)foreach(var t in refs.bones)Add(t);
            foreach(var t in a.GetComponentsInChildren<Transform>(true))Add(t);
            foreach(var t in a.cockpit.GetComponentsInChildren<Transform>(true))Add(t);
            if(a.partLookup!=null)foreach(var p in a.partLookup)if(p&&!tr.ContainsKey(p.name))
                foreach(var t in p.GetComponentsInChildren<Transform>(true))Add(t);
            Transform Find(string n)=>tr.TryGetValue(n,out var t)?t:null;
            source=refs&&refs.screen?refs.screen:Find("tacScreen")?.GetComponent<Renderer>();
            if(source&&source.sharedMaterial)fallback=source.sharedMaterial;
            else if(refs&&refs.screenMaterial)fallback=refs.screenMaterial;
            innerLayer=source?source.gameObject.layer:3;outerLayer=a.gameObject.layer;
            void Remember(Renderer r){
                if(!r||!(r is MeshRenderer||r is SkinnedMeshRenderer))return;
                if(r==source||r.transform==a.transform||model.Stock.Contains(r.name))saved[r]=r.forceRenderingOff;
            }
            if(refs&&refs.meshes!=null)foreach(var r in refs.meshes)Remember(r);
            foreach(var t in tr.Values)Remember(t.GetComponent<Renderer>());
            foreach(int side in new[]{-1,1}){
                string suffix=side<0?"L":"R";
                var light=Find("navlight_"+suffix+"_effects");
                if(light)lamps.Add((light,new Vector3(side*7.963f,2.554f-3.728f,-7.52f-5.765f)));
                var trail=Find("wingtipvortex_"+suffix);
                if(trail)lamps.Add((trail,new Vector3(side*7.91f,2.54f-3.728f,-8.18f-5.765f)));
            }
            var lamp=Find("gearLight_F_effects");
            if(lamp)lamps.Add((lamp,new Vector3(-.52f,1.22f-3.728f,4.03f-5.765f)));
            hinge=Find("canopyHinge");front=Find("gearHinge_F");left=Find("gearHinge_L");right=Find("gearHinge_R");
            root=UnityEngine.Object.Instantiate(model.Prototype);
            try{
                root.name="PALA | MiG 1.44 R8";
                if(!test)root.transform.SetParent(a.cockpit.transform,false);
                root.transform.localScale=Vector3.one*scale;
                if(!test)root.transform.localPosition=new Vector3(0,.586f,-.103f);
                foreach(Transform t in root.transform)joints[t.name]=t;
                Transform J(string k)=>joints[k];
                stick=J("Stick");throttle=J("Throttle");fullPower=throttle.localPosition;canopy=J("Canopy");
                display=J("tacScreen").GetComponentInChildren<Renderer>(true);
                if(fallback)display.sharedMaterial=fallback;
                if(!test && !preview)backlight=new PanelLight(a,J("Deck"),log);
                inside=new[]{J("Deck"),J("Seat"),stick,throttle,canopy,J("tacScreen")};
                foreach(var t in root.GetComponentsInChildren<Transform>(true))t.gameObject.layer=outerLayer;
                for(int i=0;i<3;i++){
                    var suffix=i==0?"F":i==1?"L":"R";
                    var g=J("Gear"+suffix);
                    legs[i]=new Leg{strut=g,wheel=g.Find("Wheel"+suffix),donorWheel=Find("wheel_"+suffix),
                        driver=i==0?front:i==1?left:right,pos=g.localPosition,side=i==0?0:i==1?-1:1};
                    legs[i].visuals=g.GetComponentsInChildren<Renderer>(true);
                    var donor=legs[i].donorWheel;
                    legs[i].stockFx=donor?donor.GetComponentsInChildren<Renderer>(true):Array.Empty<Renderer>();
                    foreach(var fxRenderer in legs[i].stockFx){
                        if(!saved.ContainsKey(fxRenderer))saved[fxRenderer]=fxRenderer.forceRenderingOff;
                        if(!test&&(fxRenderer is ParticleSystemRenderer||fxRenderer is TrailRenderer||fxRenderer is LineRenderer)){
                            wheelEffectEnabled[fxRenderer]=fxRenderer.enabled;
                            fxRenderer.enabled=false;
                        }
                    }
                    if(i==0)continue;
                    surfaces[i-1]=new Surface{side=i==1?-1:1,canard=J("Canard"+suffix),tail=J("Tailplane"+suffix),
                        elevon=J("Elevon"+suffix),rudder=J("Rudder"+suffix),nozzle=J("Nozzle"+suffix),
                        door=J("Door"+suffix),noseDoor=J("NoseDoor"+suffix)};
                }
                if(refs&&refs.outlets?.Length==2&&refs.engines?.Length==2){
                    for(int i=0;i<2;i++){
                        var fx=new Exhaust(surfaces[i].nozzle,Find(i==0?"heat_haze_L":"heat_haze_R"),refs.outlets[i],refs.engines[i],i==0?-1:1);
                        engines.Add(fx);
                        if(test){fx.Update(1,0);fx.Update(1,1);fx.Update(0,0);}
                    }
                    log.LogInfo("Paired exhaust ready, haze emitters="+(Find("heat_haze_L")&&Find("heat_haze_R")));
                }else log.LogWarning("Incomplete native engine references");
                foreach(var pair in joints)if(pair.Key.StartsWith("Inner"))pair.Value.gameObject.SetActive(false);
                if(!preview)damage=new Damage(root.transform,joints,refs,log);
                var mat=display.sharedMaterial;
                var tex=mat.HasProperty("_EmissionMap")?mat.GetTexture("_EmissionMap"):mat.mainTexture;
                log.LogInfo((test?"KR-44 prefab":preview?"PREVIEW KR-44":"LOCAL KR-44")+" | "+saved.Count+" stock meshes | layers "+outerLayer+"/"+innerLayer+
                    " | display "+mat.name+" "+(tex?tex.width+"x"+tex.height:"dynamic")+" | gear="+(front&&left&&right)+" canopy="+(bool)hinge+
                    " | eye "+"fx anchors="+lamps.Count+" native screen="+(bool)source);
                if(!test){
                    foreach(string suffix in new[]{"L1","R1","L2","R2"}){
                        var mount=Find("hardpoint_pylon_"+suffix);
                        var stock=Find("pylon_"+suffix)?.GetComponent<Renderer>();
                        if(!mount||!stock)continue;
                        var rail=new GameObject("Revenant rail "+suffix);
                        rail.layer=outerLayer;
                        rail.transform.SetParent(mount,false);
                        rail.AddComponent<MeshFilter>().sharedMesh=suffix.EndsWith("1")?model.inboard:model.outboard;
                        var mr=rail.AddComponent<MeshRenderer>();mr.sharedMaterial=model.rail;
                        pylons.Add((stock,mr,suffix.EndsWith("1")?2:3,suffix[0]=='L'?0:1));
                    }
                    var wm=a.GetComponentInChildren<WeaponManager>(true);
                    if(wm&&!preview){
                        for(int g=1;g<4 && g<wm.hardpointSets.Length;g++)
                            foreach(var hp in wm.hardpointSets[g].hardpoints)
                                if(hp!=null && hp.transform)stores.Add(new StoreVisual(hp,g,a.transform));
                    }
                    paint=new Paint(root,model);
                    foreach(var p in pylons)paint.AddRail(p.skin);
                    log.LogInfo("Independent wing rail links "+pylons.Count+" | preview "+preview);
                    Tick();
                    foreach(var r in saved.Keys)if(r)r.forceRenderingOff=true;
                    root.SetActive(true);
                }
            }catch{Dispose();throw;}
        }

        public void Test(){
            Pose(0,0,0,0,0,0);
            PoseBay(1);
            foreach(string name in new[]{"BayL","BayR"}){
                var panel=joints[name];
                var lip=panel.localRotation*new Vector3(-panel.localPosition.x,0,0);
                if(lip.y>-.98f)throw new Exception("Ventral door direction "+name);
            }
            PoseBay(0);
            damage.Verify();
            damage.Tick(true);
            if(!joints["InnerEngineL"].gameObject.activeSelf||!joints["InnerWingR"].gameObject.activeSelf)throw new Exception("Damage exposure failed");
            damage.Tick();
            if(!joints["RearCoverL"].gameObject.activeSelf||joints["InnerEngineL"].gameObject.activeSelf)throw new Exception("Damage restoration failed");
            log.LogInfo("DAMAGE PASS | exposed and restored R8");
            Quaternion low=throttle.localRotation;
            Pose(.5f,-.45f,.3f,1f,.6f,.7f);
            if(Mathf.Abs(Quaternion.Angle(low,throttle.localRotation)-50f)>.01f)
                throw new Exception("Throttle travel");
            if(Quaternion.Angle(stick.localRotation,Quaternion.identity)<1)throw new Exception("Stick travel");
            if(legs[0].wheel==null||!legs[1].strut.gameObject.activeSelf)throw new Exception("Gear hierarchy");
            if(!fallback||display.sharedMaterial!=fallback)throw new Exception("Display binding");
            for(int k=0;k<=50;k++){
                Pose(0,0,0,0,k/50f,0);
                foreach(var sf in surfaces){
                    if(!float.IsFinite(sf.door.localPosition.y))throw new Exception("Door pose");
                    foreach(var door in new[]{sf.noseDoor,sf.door})
                        foreach(var filter in door.GetComponentsInChildren<MeshFilter>(true)){
                            var c=root.transform.InverseTransformPoint(filter.transform.TransformPoint(filter.sharedMesh.bounds.center));
                            if(Mathf.Abs(c.z-door.localPosition.z)>1.4f||c.y< -2.95f)throw new Exception("Detached rib "+door.name+" "+c);
                        }
                }
            }
            foreach(var sf in surfaces)if(Quaternion.Angle(sf.door.localRotation,Quaternion.identity)>.01f || Quaternion.Angle(sf.noseDoor.localRotation,Quaternion.identity)>.01f)throw new Exception("Door latch");
            foreach(var leg in legs)foreach(var r in leg.visuals)if(!r.forceRenderingOff)throw new Exception("Mock gear test failed");
            Pose(0,0,0,0,0,0);
            log.LogInfo("PREFLIGHT PASS | inactive rig, screen material, controls + gear cycle. Awaiting local KR-44.");
        }
        public void Tick(){
            paint?.Apply(ac.NetworkLiveryKey);
            bool flight=!preview&&ac.gameObject.layer!=15;
            if(flight&&damage!=null){
                damage.Tick();
                foreach(var store in stores)store.Tick(damage);
            }
            foreach(var p in pylons)if(p.skin)p.skin.enabled=p.mount&&p.mount.enabled&&p.mount.gameObject.activeInHierarchy&&
                (!flight||damage==null||damage.Supports(p.group,p.side));
            AlignLights();
                        if(!preview){
                for(int i=0;i<engines.Count;i++)engines[i].Tick(damage==null||damage.HasEngine(i));
                // A stock damage emitter can remain on a donor part beyond a custom visual split.
                // Keep its damage simulation and already detached particles active.
                if(damage!=null && damage.HasHullSplit && ac.spawnedEffects!=null && Time.time>=nextDamageFxCheck){
                    nextDamageFxCheck=Time.time+.12f;
                    foreach(var effect in ac.spawnedEffects){
                        if(!effect || !effect.transform.parent)continue;
                        var owner=effect.GetComponentInParent<UnitPart>();
                        if(!owner || owner.IsDetached() || !damage.HullCutAt(owner.transform.position))continue;
                        foreach(var renderer in effect.GetComponentsInChildren<ParticleSystemRenderer>(true))
                            renderer.forceRenderingOff=true;
                        foreach(var light in effect.GetComponentsInChildren<Light>(true))light.enabled=false;
                    }
                }
            }
            bool cockpit=!preview && GameManager.IsLocalAircraft(ac) && CameraStateManager.cameraMode==CameraMode.cockpit;
            backlight?.Sync(cockpit);
            if(wasCockpit!=cockpit){
                foreach(var t in inside){
                    int layer=cockpit?innerLayer:outerLayer;
                    foreach(var node in t.GetComponentsInChildren<Transform>(true))node.gameObject.layer=layer;
                }
                display.enabled=cockpit;
                wasCockpit=cockpit;if(!preview&&GameManager.IsLocalAircraft(ac))log.LogInfo(cockpit?"LOCAL cockpit | 4 MFD regions":"LOCAL exterior");
            }
            if(cockpit){
                if(source&&source.sharedMaterial&&display.sharedMaterial!=source.sharedMaterial)display.sharedMaterial=source.sharedMaterial;
                if(source&&source.HasPropertyBlock()){source.GetPropertyBlock(block);display.SetPropertyBlock(block);}
            }
            if(preview||ac.gameObject.layer==15){Pose(0,0,0,0,0,0);return;}
            UpdateBay();
            var input=ac.GetInputs();
            if(input==null)return;
            var state=ac.gearState;
            bool deployed=state==LandingGear.GearState.Extending || state==LandingGear.GearState.LockedExtended ||
                (state!=LandingGear.GearState.Retracting && state!=LandingGear.GearState.LockedRetracted && ac.gearDeployed);
            if(down!=deployed){
                down=deployed;
                if(GameManager.IsLocalAircraft(ac))log.LogInfo("LOCAL gear "+state);
            }
            float foldTarget=deployed?0f:1f;
            float step=Mathf.Min(Time.deltaTime,.05f)/2.75f;
            float fold=travel[0]<0?foldTarget:Mathf.MoveTowards(travel[0],foldTarget,step);
            for(int i=0;i<travel.Length;i++)travel[i]=fold;
            previousPower=Mathf.MoveTowards(previousPower,Mathf.Clamp01(input.throttle),Time.deltaTime*2.1f);
            Pose(input.pitch,input.roll,input.yaw,previousPower,fold,hinge?Mathf.Clamp01(-Mathf.DeltaAngle(0,hinge.localEulerAngles.x)/5):0);
        }

        void Pose(float pitch,float roll,float yaw,float power,float fold,float open){
            stick.localRotation=Quaternion.Euler(pitch*13,0,-roll*14);
            throttle.localPosition=fullPower;
            throttle.localRotation=Quaternion.AngleAxis(50f*power-25f,Vector3.right);
            canopy.localRotation=Quaternion.Euler(-31*open,0,0);
            bool flight=travel[0]>=0&&!preview;
            foreach(var s in surfaces){
                int side=s.side;
                s.canard.localRotation=Quaternion.Euler(-17*pitch+2*side*roll,0,0);
                joints[s.side<0?"InnerCanardL":"InnerCanardR"].localRotation=joints[s.side<0?"CanardCoverL":"CanardCoverR"].localRotation=s.canard.localRotation;
                s.tail.localRotation=Quaternion.Euler(15*pitch+side*roll*6,0,0);
                var pivot=new Vector3(0,-.05f,.35f);
                s.tail.localPosition=new Vector3(side*2f,2.5f-3.728f,-8.4f-5.765f)+pivot-s.tail.localRotation*pivot;
                s.elevon.localRotation=Quaternion.Euler(11*pitch+side*roll*18,0,0);
                s.rudder.localRotation=Quaternion.AngleAxis(-20*yaw,new Vector3(side*.21f,1,-.13f));
                DoorPose(s.noseDoor,side,Mathf.InverseLerp(.77f,1,fold),true);
                DoorPose(s.door,side,Mathf.InverseLerp(.73f,1,flight?travel[side<0?1:2]:fold),false);
            }
            foreach(var leg in legs){
                bool nose=leg.side==0;
                int index=nose?0:leg.side<0?1:2;
                float state=flight?travel[index]:fold;
                float f=Ease(0,nose?.76f:.72f,state);
                float tuck=Ease(.43f,1,f);
                bool hide=f>=.996f||damage!=null&&!damage.HasGear(index);
                if(leg.hidden!=hide){
                    foreach(var r in leg.visuals)if(r)r.forceRenderingOff=hide;
                    leg.hidden=hide;
                }
                foreach(var r in leg.stockFx)if(r)r.forceRenderingOff=hide||r is MeshRenderer||r is SkinnedMeshRenderer||saved[r];
                leg.wheel.gameObject.SetActive(!hide);
                leg.strut.gameObject.SetActive(!hide);
                if(hide)continue;
                leg.strut.localRotation=nose?Quaternion.Euler(f*88,0,0):Quaternion.Euler(-f*15,0,-leg.side*f*89);
                leg.strut.localScale=Vector3.one;
                leg.strut.localPosition=leg.pos+new Vector3(leg.side*.33f*tuck,(nose?.39f:.51f)*tuck,0);
                if(leg.donorWheel){
                    leg.wheel.localRotation=Quaternion.RotateTowards(leg.wheel.localRotation, f<.06f ? leg.donorWheel.localRotation : leg.wheel.localRotation,Time.deltaTime*720f);
                    float offset=0;
                    if(f<.2f && root.transform.parent && !preview){
                        float y=root.transform.InverseTransformPoint(leg.donorWheel.position).y;
                        offset=Mathf.Clamp(y-(nose?.32f:.427f)/scale+3.728f,-.25f,.25f);
                    }
                    leg.compression=Mathf.MoveTowards(leg.compression,offset*(1-Ease(0,.2f,f)),Time.deltaTime*1.2f);
                    leg.strut.localPosition+=Vector3.up*leg.compression;
                }
            }
        }
        public void Dispose(){
            foreach(var t in lostLights)if(t)t.gameObject.SetActive(true);
            foreach(var store in stores)store.Restore();
            damage?.Dispose();
            foreach(var fx in engines)fx.Dispose();
            foreach(var p in pylons)if(p.skin)UnityEngine.Object.Destroy(p.skin.gameObject);
            if(root){root.SetActive(false);UnityEngine.Object.Destroy(root);}
            foreach(var r in wheelEffectEnabled)if(r.Key)r.Key.enabled=r.Value;
            foreach(var r in saved)if(r.Key)r.Key.forceRenderingOff=r.Value;
            saved.Clear();
        }
    }
}









