using UnityEngine;
using HarmonyLib;
using System.Collections.Generic;
using BepInEx.Logging;

namespace Pala144 {
    // One per KR-44. Read the same aggregate light state used for the game's Nav Lights report.
    internal sealed class PanelLight {
        readonly NavLights nav;
        readonly AccessTools.FieldRef<NavLights, bool> read;
        readonly List<(Renderer target, Color color)> items = new List<(Renderer, Color)>(3);
        readonly MaterialPropertyBlock props = new MaterialPropertyBlock();
        static readonly int emission = Shader.PropertyToID("_EmissionColor");
        bool active;
        public PanelLight(Aircraft aircraft, Transform deck, ManualLogSource log) {
            nav=aircraft.GetComponentInChildren<NavLights>(true);
            if(!nav){
                var refs=aircraft.GetComponent<KR44View>();
                if(refs && refs.bones!=null) foreach(var bone in refs.bones){
                    if(bone && (nav=bone.GetComponent<NavLights>()))break;
                }
            }
            if(!nav){ log.LogWarning("KR-44 | no NavLights found on airframe"); return; }
            try { read=AccessTools.FieldRefAccess<NavLights,bool>("isOn"); }
            catch(System.Exception e) { log.LogWarning("KR-44 | panel backlight unavailable: "+e.Message); return; }
            foreach(var renderer in deck.GetComponentsInChildren<MeshRenderer>(true)) {
                Color tint;
                switch(renderer.name) {
                    case "KR44 Keys": tint=new Color(.058f,.96f,.4f)*1.05f;break;
                    case "KR44 Stencil":
                    case "KR44 Legends": tint=new Color(.18f,1f,.53f)*.64f;break;
                    case "KR44 Amber": tint=new Color(1f,.275f,.025f)*.92f;break;
                    default:continue;
                }
                var m=renderer.sharedMaterial;
                if(!m || !m.HasProperty(emission))continue;
                // The material is dedicated to these legends. Brightness is per renderer.
                m.EnableKeyword("_EMISSION");
                m.SetColor(emission,Color.black);
                items.Add((renderer,tint));
            }
            if(items.Count!=4)log.LogWarning("KR-44 | expected 4 backlight batches, found "+items.Count);
        }
        public void Sync(bool inCockpit) {
            bool on=inCockpit && nav && read!=null && read(nav);
            if(on==active)return;
            active=on;
            foreach(var item in items) {
                if(!item.target)continue;
                item.target.GetPropertyBlock(props);
                props.SetColor(emission,on ? item.color : Color.black);
                item.target.SetPropertyBlock(props);
            }
        }
    }
}
