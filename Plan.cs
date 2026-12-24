using System;
using System.IO;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
namespace Pala144 {
internal static class Plan {
 static readonly Dictionary<string,Sprite> cache=new Dictionary<string,Sprite>();
 static readonly byte[] alpha=new byte[65536];
 static Plan(){
  using(var r=new BinaryReader(typeof(Plan).Assembly.GetManifestResourceStream("KR44.Plan")))alpha=r.ReadBytes(65536);
 }
 static Sprite Make(string key,byte[] a){
  if(cache.TryGetValue(key,out var s)&&s)return s;
  var tex=new Texture2D(256,256,TextureFormat.RGBA32,true){wrapMode=TextureWrapMode.Clamp,name="KR44 "+key};
  var pixels=new Color32[a.Length];
  for(int i=0;i<a.Length;i++)pixels[i]=new Color32(255,255,255,a[i]);
  tex.SetPixels32(pixels);tex.Apply(true,true);
  s=Sprite.Create(tex,new Rect(0,0,256,256),Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
  s.name=tex.name;return cache[key]=s;
 }
 internal static Sprite Icon=>Make("plan",alpha);
 static readonly Lazy<Dictionary<string,byte[]>> damageOutlines =
  new Lazy<Dictionary<string,byte[]>>(ReadDamageOutlines);

 static Dictionary<string,byte[]> ReadDamageOutlines(){
  var result=new Dictionary<string,byte[]>(StringComparer.Ordinal);
  using(var stream=typeof(Plan).Assembly.GetManifestResourceStream("KR44.DamageOutline"))
  using(var reader=new BinaryReader(stream)){
   int count=reader.ReadInt32();
   for(int i=0;i<count;i++){
    string name=System.Text.Encoding.ASCII.GetString(reader.ReadBytes(reader.ReadByte()));
    byte[] pixels=reader.ReadBytes(256*256);
    if(pixels.Length!=256*256)throw new EndOfStreamException(name);
    result.Add(name,pixels);
   }
  }
  return result;
 }

 static Sprite DamagePart(string name){
  if(damageOutlines.Value.TryGetValue(name,out var pixels))
   return Make("damage/"+name,pixels);
  return null;
 }

 internal static void Status(StatusDisplay __instance,Aircraft __0){
  if(!__0||!__0.GetComponent<KR44View>())return;
  try{
   var bg=AccessTools.Field(typeof(StatusDisplay),"aircraftBackground").GetValue(__instance) as Image;
   var parts=AccessTools.Field(typeof(StatusDisplay),"statusDisplays").GetValue(__instance) as List<PartStatusDisplay>;
   if(!bg||parts==null)return;
   bg.sprite=DamagePart("background");
   bg.type=Image.Type.Simple;
   bg.preserveAspect=true;
   var boundParts=new List<string>();
   foreach(var p in parts){
    if(p==null||!p.partImage||p.partImage==bg)continue;
    var im=p.partImage;var rt=im.rectTransform;
    string key=im.name;
    // Preserve native subscriptions by keeping the UnitPart names.
    var outline=DamagePart(key);
    if(!outline){
     im.enabled=false;
     continue;
    }
    boundParts.Add(key);
    im.sprite=outline;
    im.type=Image.Type.Simple;
    im.preserveAspect=true;
    if(!bg.transform.IsChildOf(rt))rt.SetParent(bg.transform,false);
    rt.localScale=Vector3.one;rt.localRotation=Quaternion.identity;
    rt.anchorMin=Vector2.zero;rt.anchorMax=Vector2.one;rt.pivot=Vector2.one*.5f;
    rt.sizeDelta=Vector2.zero;rt.anchoredPosition3D=Vector3.zero;
   }
   Revenant.Log.LogInfo("KR44 HUD outlines "+string.Join(",",boundParts));
  }catch(Exception e){Revenant.Log.LogWarning("KR44 status diagram "+e);}
 }
}
}
