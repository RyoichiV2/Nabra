using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Nabra {
enum Family {Other, Mini, Full, Air}
sealed class Destination {
 internal Family Kind;
 internal string Title,EndpointId,Parent;
 internal AirUnit Unit;
 internal int Channel;
 internal bool Go {get{return Kind==Family.Mini||Kind==Family.Full;}}
 internal bool Direct {get{return Go||Kind==Family.Air;}}
 internal string Caption { get{return Kind==Family.Air?Title+"   /   CH "+Channel.ToString("00"):Title;} }
 internal static Destination Detect(Mic mic){
   if(mic==null)return new Destination{Kind=Family.Other,Title="لا يوجد مدخل متصل"};
   var d=new Destination{Kind=Family.Other,EndpointId=mic.Id,Parent=mic.Parent,Title=mic.Name};
   string hw=(mic.Parent??"").ToUpperInvariant();
   var usb=Regex.Match(hw,@"VID_([0-9A-F]{4})&PID_([0-9A-F]{4})(?:&|\\|$)");
   if(usb.Success&&usb.Groups[1].Value=="1220"){
     if(usb.Groups[2].Value=="8FE4"){d.Kind=Family.Mini;d.Title="GoXLR Mini";}
     if(usb.Groups[2].Value=="8FE0"){d.Kind=Family.Full;d.Title="GoXLR";}
   }
   if(!d.Go){
     string label=mic.Name??"";
     var card=Regex.Match(label,@"\(([^()]+)\)\s*$");
     if(card.Success)d.Title=card.Groups[1].Value;
     if(Regex.IsMatch(label,@"\bGoXLR\b",RegexOptions.IgnoreCase)&&!usb.Success)d.Title+="  ·  هوية غير مؤكدة";
   }
   return d;
 }
 internal static Destination Network(Mic mic,AirUnit unit,int channel){
   if(mic==null||unit==null||channel<1||channel>unit.Limit)throw new LinkException("اختر مدخل المايك وقناته أولًا.");
   return new Destination{Kind=Family.Air,Title=unit.Model,Unit=unit,Channel=channel,EndpointId=mic.Id,Parent=mic.Parent};
 }
 internal void Validate(IEnumerable<Mic> inputs){
   var all=inputs.ToArray();
   var source=all.FirstOrDefault(m=>m.Id==EndpointId);
   if(source==null||!MixerState.Eq(source.Parent,Parent))throw new LinkException("تغيّر مدخل الصوت أو انفصل. حدّث قائمة الميكروفونات وأعد اختيار المدخل.");
   if(Kind==Family.Air){
     if(Unit==null||Channel<1||Channel>Unit.Limit)throw new LinkException("أعد ربط قناة المايك.");
     return;
   }
   if(!Go||Detect(source).Kind!=Kind)throw new LinkException("لا يتوفر تطبيق مباشر لهذا المدخل.");
   if(all.Any(m=>Detect(m).Go&&!MixerState.Eq(m.Parent,Parent)))
     throw new LinkException("ظهر أكثر من جهاز GoXLR. افصل الجهاز الآخر لتفادي تعديل المايك الخطأ.");
 }
 internal void Check(){Validate(Mic.List());}
 internal static Family Product(string value){
   if(value=="36836")return Family.Mini;
   if(value=="36832")return Family.Full;
   return Family.Other;
 }
 internal void Match(MixerState s){
   if(!Go||s.Kind!=Kind)throw new LinkException("المكسر النشط في GoXLR مختلف عن مدخل الاختبار. لم نغيّر ضبطه.");
 }
}
// Resolve the selected endpoint's own PnP ancestry, even if its display name was edited.
static class SoundHardware {
 [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]static extern uint CM_Locate_DevNodeW(out uint dev,string id,uint flags);
 [DllImport("cfgmgr32.dll")]static extern uint CM_Get_Parent(out uint dst,uint child,uint flags);
 [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]static extern uint CM_Get_Device_IDW(uint dev,StringBuilder id,uint count,uint flags);
 internal static string Identify(string id){
   try{
     uint dev;if(CM_Locate_DevNodeW(out dev,@"SWD\MMDEVAPI\"+id,0)!=0)return "";
     string first="";
     for(int n=0;n<6;n++){
       uint parent;if(CM_Get_Parent(out parent,dev,0)!=0)break;
       var name=new StringBuilder(512);
       if(CM_Get_Device_IDW(parent,name,512,0)!=0)break;
       string s=name.ToString();if(first.Length==0)first=s;
       if(s.IndexOf("VID_",StringComparison.OrdinalIgnoreCase)>=0&&s.IndexOf("PID_",StringComparison.OrdinalIgnoreCase)>=0)return s;
       dev=parent;
     }
     return first;
   }catch{return "";}
 }
}
static class BandFit {
 internal static readonly double[] Full={31.5,63,125,250,500,1000,2000,4000,8000,16000};
 internal static double[] AirCenters(int[] gains){
   // Each input has four fully variable bells. Compare the six-band shape
   // against all 15 ways of retaining four original centres.
   var grid=Enumerable.Range(0,70).Select(i=>32*Math.Pow(2,i/7.6)).ToArray();
   var bank=Filter.Bank(gains,48000);
   var goal=grid.Select(h=>bank.Sum(f=>f.Db(h,48000))).ToArray();
   double[] result=null;double best=Double.MaxValue;
   for(int a=0;a<5;a++)for(int b=a+1;b<6;b++){
     var frequencies=Tone.Hz.Where((f,i)=>i!=a&&i!=b).Select(v=>(double)v).ToArray();
     var values=Map(gains,frequencies);
     var fit=frequencies.Select((f,n)=>new Filter(f,values[n],48000)).ToArray();
     double error=0;
     for(int j=0;j<grid.Length;j++){
       double diff=goal[j]-fit.Sum(f=>f.Db(grid[j],48000));error+=diff*diff;
     }
     if(error<best){best=error;result=frequencies;}
   }
   return result;
 }
 // Minimise squared curve error on a logarithmic frequency grid. Gains are
 // bounded and integral. The source curve includes overlaps of its six bells.
 internal static int[] Map(int[] gains,double[] centers){
   if(gains==null||gains.Length!=6||gains.Any(g=>Math.Abs((long)g)>9))throw new LinkException("قيم المعادل خارج النطاق.");
   const int rate=48000;
   var hz=Enumerable.Range(0,88).Select(i=>32*Math.Pow(2,i/9.6)).ToArray();
   var original=Filter.Bank(gains,rate);
   var residual=hz.Select(f=>original.Sum(b=>b.Db(f,rate))).ToArray();
   int[] v=new int[centers.Length];
   for(int pass=0;pass<5;pass++){
     bool changed=false;
     for(int i=0;i<centers.Length;i++){
       var prev=new Filter(centers[i],v[i],rate);
       for(int j=0;j<hz.Length;j++)residual[j]+=prev.Db(hz[j],rate);
       int best=0;double min=Double.MaxValue;
       for(int g=-9;g<=9;g++){
         var f=new Filter(centers[i],g,rate);double err=.035*g*g;
         for(int j=0;j<hz.Length;j++){double e=residual[j]-f.Db(hz[j],rate);err+=e*e;}
         if(err<min){min=err;best=g;}
       }
       changed|=v[i]!=best;v[i]=best;
       var next=new Filter(centers[i],best,rate);
       for(int j=0;j<hz.Length;j++)residual[j]-=next.Db(hz[j],rate);
     }
     if(!changed)break;
   }
   return v;
 }
}
}
