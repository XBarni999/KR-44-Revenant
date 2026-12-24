using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace Pala144 {
internal static class Interceptor {
    static readonly string[][] AryxKeys = {
        Array.Empty<string>(),
        new[] { "Aryx_LRIRM1_Triple_Internal", "Aryx_SRIRM1_Single_Internal",
            "Aryx_Wep_ARM2_single_internal", "Aryx_FastAGM1_Internal_x2",
            "Aryx_ClusterBomb1_Double_Internal", "aryx_glidebomb400_double_internal" },
        new[] { "Aryx_LRIRM1_Single", "Aryx_LRIRM1_Double", "Aryx_SRIRM1_Single", "Aryx_SRIRM1_Double",
            "Aryx_Wep_ARM2_single", "Aryx_Wep_ARM2_double", "Aryx_FastAGM1_x1", "Aryx_FastAGM1_x2",
            "Aryx_ClusterBomb1_Single", "aryx_glidebomb400_single", "Aryx_FastAShM1_Single" },
        new[] { "Aryx_LRIRM1_Single", "Aryx_SRIRM1_Single", "Aryx_SRIRM1_Double",
            "Aryx_Wep_ARM2_single", "Aryx_FastAGM1_x1", "Aryx_ClusterBomb1_Single" }
    };

    internal static bool IsAryx(int index, WeaponMount mount) =>
        index < AryxKeys.Length && AryxKeys[index].Contains(mount.jsonKey, StringComparer.OrdinalIgnoreCase);

    internal static void AddWeapons(HardpointSet[] sets) {
        var lookup=Encyclopedia.WeaponLookup;
        if(lookup==null || sets.Length!=4)return;
        for(int index=1;index<sets.Length;index++){
            var set=sets[index];
            foreach(var key in AryxKeys[index]){
                if(!lookup.TryGetValue(key,out var mount) || !mount || !mount.prefab || !mount.info)continue;
                if(set.massLimit>0 && mount.mass>set.massLimit)continue;
                if(set.weaponOptions.Any(existing=>existing && existing.jsonKey==mount.jsonKey))continue;
                set.weaponOptions.Add(mount);
            }
        }
    }

    internal static void Configure(Aircraft aircraft,AircraftDefinition definition,AircraftParameters parameters){
        var manager=aircraft.GetComponentInChildren<WeaponManager>(true);
        var sets=manager.hardpointSets;
        AddWeapons(sets);
        var role=definition.roleIdentity;
        role.antiAir=1f;
        role.antiSurface=.14f;
        role.antiRadar=.12f;
        definition.roleIdentity=role;

        // The native HQ samples these presets after checking its restricted weapons.
        var choices=new List<StandardLoadout>();
        void Preset(string name,float fuel,string bay,string inner,string outer){
            var mounts=new List<Loadout.Mount>();
            string[] keys={sets[0].weaponOptions.FirstOrDefault(w=>w)?.jsonKey,bay,inner,outer};
            for(int i=0;i<keys.Length;i++){
                string key=keys[i];
                if(key==null){
                    mounts.Add(Loadout.Mount.Empty);
                    continue;
                }
                var mount=sets[i].weaponOptions.FirstOrDefault(w=>w && (w.jsonKey==key || w.name==key));
                if(!mount)return;
                mounts.Add(new Loadout.Mount(mount));
            }
            var loadout=new Loadout(mounts);
            loadout.DebugCopyRuntimeToInspector();
            choices.Add(new StandardLoadout{Name=name,FuelRatio=fuel,loadout=loadout,disabled=false});
        }
        Preset("Intercept",.76f,"AAM2_triple_internal",null,null);
        Preset("Combat air patrol",.9f,"AAM2_triple_internal","AAM1_single",null);
        Preset("Point defence",.72f,"AAM1_internalx3",null,"AAM1_single");
        Preset("Mixed patrol",.86f,"AAM2_triple_internal",null,"Aryx_SRIRM1_Single");
        if(choices.Count==0){
            choices.Add(new StandardLoadout{Name="Patrol",FuelRatio=.85f,loadout=parameters.DefaultPlayerLoadout});
        }
        parameters.StandardLoadouts=choices.ToArray();
        parameters.cornerSpeed=193f;
        parameters.turningRadius=1820f;
        parameters.cruiseThrottle=.86f;

        // Edit the cloned surfaces before their job data is initialized.
        FieldInfo pitch=AccessTools.Field(typeof(ControlSurface),"pitchRange");
        FieldInfo roll=AccessTools.Field(typeof(ControlSurface),"rollRange");
        FieldInfo rate=AccessTools.Field(typeof(ControlSurface),"servoSpeed");
        int pitchCount=0,rollCount=0;
        foreach(var surface in aircraft.GetComponentsInChildren<ControlSurface>(true)){
            float p=(float)pitch.GetValue(surface);
            float r=(float)roll.GetValue(surface);
            if(Mathf.Abs(p)>.01f){
                pitch.SetValue(surface,p*1.035f);
                rate.SetValue(surface,(float)rate.GetValue(surface)*1.06f);
                pitchCount++;
            }else if(Mathf.Abs(r)>.01f){
                roll.SetValue(surface,r*.94f);
                rate.SetValue(surface,(float)rate.GetValue(surface)*.93f);
                rollCount++;
            }
        }
        foreach(var panel in aircraft.GetComponentsInChildren<AeroPart>(true)){
            if(panel.name=="fuselage_F" || panel.name=="fuselage_R")panel.dragArea*=.96f;
        }
        Revenant.Log.LogInfo($"Interceptor pitch={pitchCount} roll={rollCount}, AI presets="+
            string.Join(", ",choices.Select(c=>c.Name)));
    }
}
}

