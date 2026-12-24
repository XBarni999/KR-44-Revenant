using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.SavedMission;
using UnityEngine;

namespace Pala144 {
 internal static class Stations {
  internal const float InboardX=3.72f,OutboardX=5.91f;
  // The 1.44 demonstrator was unarmed. These are R8 game model coordinates, in local Unity axes.
  static Vector3 Deck(float x,float z,float longitudinal) =>
    new Vector3(0,1.097f,6.298f)+.884f*new Vector3(x,z-3.728f,-longitudinal-5.765f);

  internal static void Install(Aircraft a, AircraftParameters ap, HashSet<string>[] vanilla, WeaponMount gun){
    var wm=a.GetComponentInChildren<WeaponManager>(true);
    var old=wm.hardpointSets;
    if(old.Length<7 || old[4].hardpoints.Count!=2 || old[5].hardpoints.Count!=2)
      throw new InvalidOperationException("Unexpected Ifrit layout");
    HardpointSet Slot(string name,int i,IEnumerable<Hardpoint> hp){
       var entries=old[i].weaponOptions.Where(w=>!w||vanilla[i].Contains(w.name)).Distinct().ToList();
       if(!entries.Any(w=>!w))entries.Insert(0,null);
       return new HardpointSet{name=name,SymmetryName="",precludingHardpointSets=new List<byte>(),
          hardpoints=hp.ToList(),weaponOptions=entries,dimensions=old[i].dimensions,massLimit=old[i].massLimit};
    }
    var cannon=Slot("Internal Cannon",0,old[0].hardpoints);
    if(gun){
       cannon.weaponOptions.RemoveAll(w=>w);
       cannon.weaponOptions.Add(gun);
       foreach(var hp in cannon.hardpoints)
           foreach(var weapon in hp.BuiltInWeapons??Array.Empty<Weapon>()){
               if(!(weapon is Gun barrel))continue;
               barrel.info=gun.info;
               var muzzles=HarmonyLib.AccessTools.Field(typeof(Gun),"muzzles").GetValue(barrel) as Transform[];
               if(muzzles==null)continue;
               foreach(var muzzle in muzzles){
                   if(!muzzle||!muzzle.IsChildOf(a.transform))continue;
                   muzzle.position=a.transform.TransformPoint(Deck(.9375f,3.254f,-6.62f));
               }
           }
    }
    var center=Slot("Ventral Bay",1,old[1].hardpoints.Concat(old[2].hardpoints));
    var inner=Slot("Inboard Pair",4,old[4].hardpoints);
    var outer=Slot("Outboard Pair",5,old[5].hardpoints);
    if(center.hardpoints.Count!=2)throw new InvalidOperationException("Ventral rack count");
    for(int n=0;n<2;n++){
       var hp=center.hardpoints[n];
       hp.transform.position=a.transform.TransformPoint(Deck(n==0?-.51f:.51f,2.245f,1.24f));
       hp.transform.rotation=a.transform.rotation;
    }
    foreach(var slot in new[]{inner,outer}){
      bool near=slot==inner;
      foreach(var hp in slot.hardpoints){
        var pylon=hp.Pylon.transform;
        var side=Mathf.Sign(a.transform.InverseTransformPoint(hp.transform.position).x);
        var p=near?Deck(InboardX*side,2.055f,3.42f):Deck(OutboardX*side,2.10f,5.49f);
        // Translate the entire parent so that any camera or rack descendants follow it.
        pylon.position+=a.transform.TransformPoint(p)-hp.transform.position;
        hp.transform.rotation=a.transform.rotation;
        if(hp.Plug)hp.Plug.forceRenderingOff=true;
      }
    }
    wm.hardpointSets=new[]{cannon,center,inner,outer};
    var orig=ap.DefaultPlayerLoadout.mounts;
    Loadout.Mount Default(int i,HardpointSet set){
      var w=orig[i].WeaponMount;
      return w&&set.weaponOptions.Contains(w)?new Loadout.Mount(w):Loadout.Mount.Empty;
    }
    ap.DefaultPlayerLoadout=new Loadout(new List<Loadout.Mount>{gun?new Loadout.Mount(gun):Default(0,cannon),Default(1,center),Loadout.Mount.Empty,Loadout.Mount.Empty});
    ap.DebugSync();

  }
  static void DebugSync(this AircraftParameters ap){
    ap.DefaultPlayerLoadout.DebugCopyRuntimeToInspector();
  }
  internal static string Audit(Aircraft a,HashSet<string>[] vanilla){
    var wm=a.GetComponentInChildren<WeaponManager>(true);
    int[] map={0,1,4,5};
    if(wm.hardpointSets.Length>4)wm.hardpointSets=wm.hardpointSets.Take(4).ToArray();
    var result=new List<string>();
    for(int i=0;i<wm.hardpointSets.Length;i++){
      var s=wm.hardpointSets[i];
      s.weaponOptions.RemoveAll(w=>w&&!vanilla[map[i]].Contains(w.name)&&!Interceptor.IsAryx(i,w)&&!(i==0&&w.jsonKey==Revenant.CannonKey));
      int aryx=s.weaponOptions.Count(w=>w&&Interceptor.IsAryx(i,w));
      result.Add(s.name+" x"+s.hardpoints.Count+" ["+s.weaponOptions.Count(w=>w)+", Aryx="+aryx+"]");
    }
    return string.Join(", ",result);
  }
  // Short swept launch rails under the R8 wing. The native renderer still controls visibility.
  internal static Mesh Rail(bool inner){
    var mesh=new Mesh{name="KR44 swept rail"};
    var verts=new List<Vector3>();var indices=new List<int>();
    float h=inner?.40f:.34f;
    float length=inner?1f:.78f;
    void Extrude(float width,params Vector2[] profile){
      int start=verts.Count,n=profile.Length;
      foreach(float dir in new[]{-1f,1f})
        foreach(var p in profile)verts.Add(new Vector3(width*dir,p.y,length*p.x));
      for(int i=0;i<n;i++){
        int j=(i+1)%n;
        indices.AddRange(new[]{start+i,start+j,start+j+n,start+i,start+j+n,start+i+n});
      }
      for(int i=1;i<n-1;i++)
        indices.AddRange(new[]{start,start+i+1,start+i,start+n,start+n+i,start+n+i+1});
    }
    Extrude(.056f,new Vector2(-.69f,.04f),new Vector2(.72f,.04f),new Vector2(.80f,.14f),new Vector2(.48f,h),new Vector2(-.59f,h),new Vector2(-.81f,.13f));
    Extrude(.086f,new Vector2(-.75f,0),new Vector2(.79f,0),new Vector2(.76f,.058f),new Vector2(-.72f,.058f));
    mesh.SetVertices(verts);mesh.SetTriangles(indices,0);mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
  }
 }
}





