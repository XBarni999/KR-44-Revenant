using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using Mirage;
using Object=UnityEngine.Object;

namespace Pala144 {
[BepInPlugin("phantasm.kr44.revenant","KR-44 Revenant","1.2.1")]
[BepInDependency("com.nikkorap.blueprinter",BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Revenant:BaseUnityPlugin {
 const string Id="PALA_KR44_Revenant";
 const int Hash=144044035;
 internal static ManualLogSource Log;
 internal static Model Visual;
 static AircraftDefinition donor,variant;
 static HashSet<string>[] allowed;
 static FieldInfo hangars=AccessTools.Field(typeof(Hangar),"availableAircraft");
 bool tested;
 void Awake(){
  Log=Logger;
  using(var sr=new StreamReader(typeof(Revenant).Assembly.GetManifestResourceStream("KR44.Stock")))
   allowed=sr.ReadToEnd().Trim().Split('\n').Select(s=>new HashSet<string>(s.Trim().Split('|'),StringComparer.OrdinalIgnoreCase)).ToArray();
  var h=new Harmony("phantasm.kr44.revenant");
  var method=AccessTools.Method(AccessTools.TypeByName("Blueprinter.PatchRunner"),"ApplyAllOps");
  if(method==null||hangars==null){Log.LogError("Requires Blueprinter 2.2.1 and NO 0.35");return;}
  h.Patch(method,postfix:new HarmonyMethod(typeof(Revenant),nameof(Register)){priority=Priority.Last});
  h.Patch(AccessTools.Method(typeof(Hangar),"Awake"),postfix:new HarmonyMethod(typeof(Revenant),nameof(Extend)));
  h.Patch(AccessTools.Method(typeof(StatusDisplay),"Initialize"),postfix:new HarmonyMethod(typeof(Plan),nameof(Plan.Status)));
  Log.LogInfo("1.2 | Blueprinter registration ready");
 }
 static void Extend(Hangar __instance){
  if(!variant||!__instance)return;
  var list=hangars.GetValue(__instance) as AircraftDefinition[];
  if(list!=null&&list.Contains(donor)&&!list.Contains(variant))
    hangars.SetValue(__instance,list.Concat(new[]{variant}).ToArray());
 }
 static void Register(Encyclopedia __0){
  if(!__0||__0.aircraft==null||Encyclopedia.Lookup.ContainsKey(Id))return;
  GameObject holder=null;
  WeaponMount cannon=null;
  AircraftDefinition d=null;
  AircraftParameters ap=null;
  try{
   donor=__0.aircraft.First(x=>x&&x.jsonKey=="Multirole1");
   if(__0.aircraft.Any(x=>x&&x.unitPrefab&&x.unitPrefab.TryGetComponent<NetworkIdentity>(out var id)&&id.PrefabHash==Hash))throw new Exception("Identity collision");
   holder=new GameObject("KR44 templates");holder.SetActive(false);Object.DontDestroyOnLoad(holder);
   d=Object.Instantiate(donor);
   ap=Object.Instantiate(donor.aircraftParameters);
   var go=Object.Instantiate(donor.unitPrefab,holder.transform,false);
   var a=go.GetComponent<Aircraft>();
   d.name=d.jsonKey=go.name=Id;
   d.unitName=ap.aircraftName="KR-44 Revenant";d.code="KR-44";d.WorkshopTag=Id;
   d.mapIcon=Plan.Icon;
   d.description="The KR-44 Revenant is a PALA heavy fighter built around a broad delta wing, close-coupled canards and two afterburning engines. Its ventral bay carries air-to-air missiles for interception, leaving four wing stations free for additional weapons. With a heavy external load, allow extra room to accelerate after a tight turn.";
   d.aircraftParameters=ap;d.unitPrefab=go;
   ((Unit)a).definition=d;
   go.GetComponent<NetworkIdentity>().PrefabHash=Hash;
   d.width=14.06f;d.height=5.19f;d.length=20.57f;
   d.mass=18000;
   d.aircraftInfo=new AircraftInfo{emptyWeight=18000,maxWeight=35000,maxSpeed=2500,stallSpeed=donor.aircraftInfo.stallSpeed,maneuverability=donor.aircraftInfo.maneuverability};
   ap.maxSpeed=2500f/3.6f;
   var parts=go.GetComponentsInChildren<UnitPart>(true).Where(x=>x.mass>0).ToArray();
   float ratio=18000f/parts.Sum(x=>x.mass);
   foreach(var p in parts)p.mass*=ratio;
   var fans=go.GetComponentsInChildren<Turbojet>(true);
   if(fans.Length!=2)throw new Exception("Expected twin Ifrit engines");
   foreach(var fan in fans)fan.maxThrust+=176500f-fan.GetMaxThrust();
   ReinforceFuselage(go);
   cannon=InstallCannon(__0,a);
   Stations.Install(a,ap,allowed,cannon);
   Interceptor.Configure(a,d,ap);
   Paint.Register(ap);
   string mounts=Stations.Audit(a,allowed);
   go.AddComponent<KR44View>().Capture();
   go.SetActive(true);
   INetworkDefinition net=d;
   net.LookupIndex=__0.IndexLookup.Count;
   __0.IndexLookup.Add(net);Encyclopedia.Lookup.Add(Id,d);__0.aircraft.Add(d);
   variant=d;
   Log.LogInfo($"REGISTERED {d.unitName} index={net.LookupIndex}, stations={mounts}, parts={parts.Sum(x=>x.mass)}, engines={fans.Length} x {fans[0].GetMaxThrust()} N");
  }catch(Exception ex){
   if(d){__0.aircraft.Remove(d);__0.IndexLookup.Remove(d);if(Encyclopedia.Lookup.TryGetValue(Id,out var x)&&x==d)Encyclopedia.Lookup.Remove(Id);Object.Destroy(d);}
   if(cannon){
    __0.weaponMounts.Remove(cannon);
    __0.IndexLookup.Remove(cannon);
    Encyclopedia.WeaponLookup.Remove(cannon.jsonKey);
    Object.Destroy(cannon.info);
    Object.Destroy(cannon);
   }
   if(ap)Object.Destroy(ap);if(holder)Object.Destroy(holder);
   Log.LogError(ex);return;
  }
  foreach(var hangar in Resources.FindObjectsOfTypeAll<Hangar>())Extend(hangar);
 }
 static void ReinforceFuselage(GameObject body){
  var field=AccessTools.Field(typeof(UnitPart),"armorProperties");
  foreach(var part in body.GetComponentsInChildren<UnitPart>(true)){
   if(part.name!="fuselage_F" && part.name!="fuselage_R" && part.name!="cockpit" && part.name!="tail")continue;
   var armor=(ArmorProperties)field.GetValue(part);
   if(armor==null)continue;
   field.SetValue(part,new ArmorProperties{
    pierceArmor=armor.pierceArmor,blastArmor=armor.blastArmor,fireArmor=armor.fireArmor,
    pierceTolerance=armor.pierceTolerance*1.12f,blastTolerance=armor.blastTolerance*1.30f,
    fireTolerance=armor.fireTolerance,overpressureLimit=armor.overpressureLimit
   });
  }
 }
 internal const string CannonKey="pala_kr44_gun_30mm";
 static WeaponMount InstallCannon(Encyclopedia encyclopedia,Aircraft aircraft){
  var slot=aircraft.GetComponentInChildren<WeaponManager>(true).hardpointSets[0];
  var internalMount=slot.weaponOptions.First(w=>w && w.name=="gun_27mm_internal");
  var gunPod=encyclopedia.weaponMounts.FirstOrDefault(w=>w && w.info && w.name=="gun_30mm_rotary_pod");
  var mount=Object.Instantiate(internalMount);
  var info=Object.Instantiate(internalMount.info);
  info.name=CannonKey+"_info";
  info.weaponName="30 mm GSh-30-1";
  info.shortName="GUN 30MM";
  info.description="Internal single-barrel 30 mm cannon for the KR-44.";
  info.pierceDamage=gunPod?gunPod.info.pierceDamage:internalMount.info.pierceDamage*1.15f;
  info.blastDamage=gunPod?gunPod.info.blastDamage:internalMount.info.blastDamage*1.15f;
  Log.LogInfo("KR44 30 mm ammunition source: "+(gunPod?gunPod.name:"KR44 local profile"));
  mount.name=mount.jsonKey=CannonKey;
  mount.mountName=info.weaponName+" ("+mount.ammo+" rounds)";
  mount.description=info.description;
  mount.info=info;
  ((INetworkDefinition)mount).LookupIndex=encyclopedia.IndexLookup.Count;
  Encyclopedia.WeaponLookup.Add(CannonKey,mount);
  encyclopedia.IndexLookup.Add(mount);
  encyclopedia.weaponMounts.Add(mount);
  return mount;
 }
 void Update(){
  if(tested||!variant||SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)return;
  tested=true;
  try{
   Visual=Visual??new Model();
   Log.LogInfo(Visual.Report);
   using(var r=new Rig(Visual,variant.unitPrefab.GetComponent<Aircraft>(),Log,true))r.Test();
   var aircraft=variant.unitPrefab.GetComponent<Aircraft>();
   Interceptor.AddWeapons(aircraft.GetComponentInChildren<WeaponManager>(true).hardpointSets);
   Log.LogInfo("Stations verified: "+Stations.Audit(aircraft,allowed));
  }catch(Exception ex){Log.LogError(ex);}
 }
}
public sealed class KR44View:MonoBehaviour {
 // Preserve references across the transition from one preview body to separate physics parts.
 [SerializeField] internal Transform[] bones;
 [SerializeField] internal UnitPart[] owners;
 [SerializeField] internal Renderer[] meshes;
 [SerializeField] internal Renderer screen;
 [SerializeField] internal JetNozzle[] outlets;
 [SerializeField] internal BayDoor[] ventralDoors;
 [SerializeField] internal Turbojet[] engines;
 [SerializeField] internal Material screenMaterial;
 internal void Capture(){
  var manager=GetComponentInChildren<WeaponManager>(true);
  if(manager&&manager.hardpointSets.Length>1)
   ventralDoors=manager.hardpointSets[1].hardpoints
      .SelectMany(hp=>hp.bayDoors??Array.Empty<BayDoor>())
      .Where(door=>door).Distinct().ToArray();
  if(ventralDoors==null||ventralDoors.Length==0)
   ventralDoors=GetComponentsInChildren<BayDoor>(true)
       .Where(d=>d.name.StartsWith("weaponDoor",StringComparison.OrdinalIgnoreCase)).ToArray();
  bones=GetComponentsInChildren<Transform>(true);
  owners=bones.Select(b=>b.GetComponentInParent<UnitPart>(true)).ToArray();
  outlets=GetComponentsInChildren<JetNozzle>(true).OrderBy(x=>transform.InverseTransformPoint(x.transform.position).x).ToArray();
  engines=GetComponentsInChildren<Turbojet>(true).OrderBy(x=>transform.InverseTransformPoint(x.transform.position).x).ToArray();
  meshes=GetComponentsInChildren<Renderer>(true).Where(r=>r is MeshRenderer || r is SkinnedMeshRenderer).ToArray();
  screen=meshes.FirstOrDefault(r=>r.name=="tacScreen");
  if(screen)screenMaterial=screen.sharedMaterial;
 }
 float nextObservation;
 string lastPilotState;
 float nextFlightSample;
 int samples;
 void ObservePilot(){
  if(Time.time<nextObservation)return;
  nextObservation=Time.time+2;
  if(a.pilots==null||a.pilots.Length==0||GameManager.IsLocalAircraft(a))return;
  var pilot=a.pilots[0];
  if(!pilot||pilot.playerControlled||pilot.dead||pilot.ejected||pilot.currentState==null)return;
  string state=pilot.currentState.GetType().Name;
  if(state==lastPilotState && (samples>=8||Time.time<nextFlightSample))return;
  samples++;
  nextFlightSample=Time.time+10;
  lastPilotState=state;
  Revenant.Log.LogInfo($"AI KR44 #{a.GetInstanceID()} {state} t={Time.time:F0}s speed={a.speed:F0} m/s vertical={a.velocityPrev.y:F1} gear={a.gearState}");
 }
 Rig rig;
 Aircraft a;
 void Awake(){
  a=GetComponent<Aircraft>();
  if(bones==null||bones.Length==0)Capture();
 }
 void LateUpdate(){
  if(!a||!a.cockpit||Revenant.Visual==null)return;
  try{
   if(rig!=null&&!rig.Valid(a)){rig.Dispose();rig=null;}
   if(rig==null){
    var cam=SceneSingleton<CameraStateManager>.i;
    rig=new Rig(Revenant.Visual,a,Revenant.Log,false,gameObject.layer==15||(cam&&cam.currentState==cam.encyclopediaState));
   }
   rig.Tick();
   if(a.gameObject.layer!=15 && a.gameObject.scene.IsValid() && a.gameObject.scene.isLoaded)
    ObservePilot();
  }catch(Exception e){Revenant.Log.LogError(e);enabled=false;}
 }
 void OnDisable(){rig?.Dispose();rig=null;}
}
}












