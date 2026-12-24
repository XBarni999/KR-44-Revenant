using System.Collections.Generic;
using UnityEngine;

namespace Pala144 {
    // A custom fracture can remove the support before the stock hardpoint detaches.
    // Only mask its visuals. The game still owns ammunition, physics and fired objects.
    internal sealed class StoreVisual {
        readonly Hardpoint hp;
        readonly int group,side;
        readonly Dictionary<Renderer,bool> saved=new Dictionary<Renderer,bool>();
        readonly List<Renderer> scan=new List<Renderer>();
        readonly List<Renderer> released=new List<Renderer>();
        GameObject rack;
        bool hidden;
        float refresh;

        public StoreVisual(Hardpoint hp,int group,Transform airframe){
            this.hp=hp;this.group=group;
            side=airframe.InverseTransformPoint(hp.transform.position).x<0?0:1;
        }
        void Mask(Transform parent){
            if(!parent)return;
            parent.GetComponentsInChildren<Renderer>(true,scan);
            foreach(var r in scan){
                if(!(r is MeshRenderer || r is SkinnedMeshRenderer) || saved.ContainsKey(r))continue;
                saved.Add(r,r.forceRenderingOff);
                r.forceRenderingOff=true;
            }
            scan.Clear();
        }
        public void Restore(){
            foreach(var kv in saved)if(kv.Key)kv.Key.forceRenderingOff=kv.Value;
            saved.Clear();hidden=false;rack=null;
        }
        public void Tick(Damage damage){
                        if(!hp.transform){if(hidden)Restore();return;}
            if(damage.Supports(group,side)&&!damage.HullCutAt(hp.transform.position)){
                if(hidden)Restore();
                return;
            }
            var current=hp.GetSpawnedPrefab();
            if(!hidden||current!=rack||Time.time>=refresh){
                hidden=true;rack=current;refresh=Time.time+.2f;
                Mask(hp.transform);
                if(rack)Mask(rack.transform);
            }
            foreach(var kv in saved){
                var r=kv.Key;
                if(!r){released.Add(r);continue;}
                if((hp.transform&&r.transform.IsChildOf(hp.transform))||
                   (rack&&r.transform.IsChildOf(rack.transform))){
                    if(!r.forceRenderingOff)r.forceRenderingOff=true;
                }else{
                    r.forceRenderingOff=kv.Value;
                    released.Add(r);
                }
            }
            foreach(var r in released)saved.Remove(r);
            released.Clear();
        }
    }
}

