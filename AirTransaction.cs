using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;

namespace Nabra {
sealed class AirParam {
 internal string Path;
 internal char Tag;
 internal double Value,Tolerance;
 internal int Max;
 internal bool Valid(double v){return !Double.IsNaN(v)&&!Double.IsInfinity(v)&&v>=0&&(Tag=='i'?v==Math.Truncate(v)&&v<=Max:v<=1.00001);}
 internal bool Near(double v){return Valid(v)&&Math.Abs(v-Value)<=Tolerance;}
 internal AirParam Copy(double value){
   if(!Valid(value))throw new LinkException("القناة أعادت قيمة خارج النطاق. أوقفنا التبديل.");
   var copy=(AirParam)MemberwiseClone();copy.Value=value;return copy;
 }
}
sealed class AirSnapshot {
 internal List<AirParam> Before,After;
 internal int GateMode;
}
static class AirTransaction {
 static double Linear(double v,double low,double high){return Math.Max(0,Math.Min(1,(v-low)/(high-low)));}
 static double Log(double v,double a,double b){return Linear(Math.Log(v),Math.Log(a),Math.Log(b));}
 internal static string Channel(int ch){return "/ch/"+ch.ToString("00")+"/";}
 internal static string Pair(int ch){int left=(ch-1)/2*2+1;return "/config/chlink/"+left+"-"+(left+1);}
 internal static List<AirParam> Plan(int ch,int[] gains,Dynamics d){
   if(ch<1||ch>16)throw new LinkException("رقم قناة غير صالح.");
   var changes=new List<AirParam>();string root=Channel(ch);
   Action<string,int,int> integer=(path,value,max)=>changes.Add(new AirParam{Path=root+path,Tag='i',Value=value,Max=max});
   Action<string,double> number=(path,value)=>changes.Add(new AirParam{Path=root+path,Tag='f',Value=value,Tolerance=.009});
   var centers=BandFit.AirCenters(gains);var db=BandFit.Map(gains,centers);
   for(int n=0;n<4;n++){
     string band="eq/"+(n+1)+"/";
     integer(band+"type",2,5);
     number(band+"f",Log(centers[n],20,20000));
     number(band+"q",1-Log(1.04,.3,10));
     number(band+"g",Linear(db[n],-15,15));
   }
   if(d.GateOn&&d.V[1]!=0){
     number("gate/thr",Linear(d.V[0],-80,0));
     number("gate/range",Linear(d.V[1]*.60,3,60));
     number("gate/attack",Linear(Dynamics.GateMs[d.V[2]],0,120));
     number("gate/release",Log(Dynamics.GateMs[d.V[3]],5,4000));
   }
   if(d.CompOn){
     double[] ratios={1.1,1.3,1.5,2,2.5,3,4,5,7,10,20,100};
     int ratio=Enumerable.Range(0,ratios.Length).OrderBy(i=>Math.Abs(ratios[i]-d.Ratio)).First();
     integer("dyn/mode",0,1);integer("dyn/auto",0,1);
     number("dyn/thr",Linear(d.V[4],-60,0));integer("dyn/ratio",ratio,11);
     number("dyn/attack",Linear(Dynamics.AttackMs[d.V[6]],0,120));
     number("dyn/release",Log(Dynamics.ReleaseMs[d.V[7]],5,4000));
     number("dyn/mgain",Linear(d.V[8],0,24));number("dyn/mix",1);
   }
   integer("eq/on",1,1);
   if(d.GateOn)integer("gate/on",d.V[1]==0?0:1,1);
   if(d.CompOn)integer("dyn/on",1,1);
   return changes;
 }
 static int Guard(IAir wire,Destination target,List<AirParam> plan){
   if(!target.Unit.Same(wire.Info())||target.Channel<1||target.Channel>target.Unit.Limit)
     throw new LinkException("اختلفت هوية المكسر أو القناة. أعد ربط المكسر.");
   if(wire.Read(Pair(target.Channel),'i')!=0)
     throw new LinkException("القناة مرتبطة بقناة أخرى. اختر قناة مايك منفردة لحماية القناة الثانية.");
   int mode=-1;string prefix=Channel(target.Channel);
   if(plan.Any(p=>p.Path==prefix+"gate/thr")){
     // Retain the installed gate/expander characteristic. Never repurpose a ducker.
     mode=(int)wire.Read(prefix+"gate/mode",'i');
     if(mode<0||mode>=4||wire.Read(prefix+"gate/keysrc",'i')!=0)
       throw new LinkException("اختر وضع Gate ومصدر SELF على قناة المايك قبل ضبط البوابة.");
   }
   if(plan.Any(p=>p.Path==prefix+"dyn/thr")&&wire.Read(prefix+"dyn/keysrc",'i')!=0)
     throw new LinkException("الضغط مرتبط بصوت قناة ثانية. اختَر SELF أو استبعد الضغط.");
   return mode;
 }
 static List<AirParam> ReadAll(IAir wire,List<AirParam> plan){
   return plan.Select(p=>p.Copy(wire.Read(p.Path,p.Tag))).ToList();
 }
 static bool Equal(List<AirParam> a,List<AirParam> b){
   return a.Count==b.Count&&a.Zip(b,(x,y)=>x.Path==y.Path&&x.Tag==y.Tag&&Math.Abs(x.Value-y.Value)<.00001).All(x=>x);
 }
 static AirParam Set(IAir wire,AirParam p){
   for(int i=0;i<2;i++){
     wire.Write(p.Path,p.Tag,p.Value);Thread.Sleep(8);
     double read=wire.Read(p.Path,p.Tag);
     if(p.Near(read))return p.Copy(read);
   }
   throw new LinkException("لم يؤكد المكسر القيمة المطلوبة.");
 }
 internal static AirSnapshot Apply(IAir wire,Destination target,int[] gains,Dynamics dsp,AirSnapshot undo,MixerLink op){
   var plan=undo==null?Plan(target.Channel,gains,dsp):undo.Before;
   int mode=Guard(wire,target,plan);op.Check();
   var saved=ReadAll(wire,plan);
   if(undo!=null&&(mode!=undo.GateMode||!Equal(saved,undo.After)))throw new LinkException("تغيّر ضبط القناة منذ آخر تطبيق. أوقفنا التراجع لحماية التعديل الأخير.");
   var changed=new List<int>();var confirmed=new List<AirParam>(saved);
   if(mode!=Guard(wire,target,plan))throw new LinkException("تغيّر وضع البوابة أثناء قراءة القناة.");
   op.Report("تطبيق القيم على القناة المحددة والتحقق من رد المكسر…");
   try{
     for(int i=0;i<plan.Count;i++){
       op.Check();var p=plan[i];
       if(Math.Abs(p.Value-saved[i].Value)<.00001)continue;
       if(Math.Abs(wire.Read(p.Path,p.Tag)-saved[i].Value)>.00001||wire.Read(Pair(target.Channel),'i')!=0)
         throw new LinkException("تغيّرت القناة أثناء التطبيق.");
       op.Requested=true;changed.Add(i);
       confirmed[i]=Set(wire,p);
     }
     if(mode!=Guard(wire,target,plan)||!Equal(confirmed,ReadAll(wire,plan)))throw new LinkException("لم تتطابق القراءة النهائية للقناة.");
     return new AirSnapshot{Before=saved,After=confirmed,GateMode=mode};
   }catch{
     if(changed.Count==0)throw;
     bool restored=false;
     try{
       if(mode==Guard(wire,target,plan)){
         foreach(int i in changed.AsEnumerable().Reverse()){
           var p=plan[i];double live=wire.Read(p.Path,p.Tag);
           if(Math.Abs(live-saved[i].Value)<.00001)continue;
           if(!p.Near(live)||wire.Read(Pair(target.Channel),'i')!=0)continue;
           Set(wire,saved[i]);
         }
         restored=Equal(saved,ReadAll(wire,plan));
       }
     }catch{}
     if(restored){op.Requested=false;throw new LinkException("لم يكتمل التعديل. تحققنا من عودة القيم السابقة للقناة.");}
     throw new LinkException("تعذّر تأكيد جميع التعديلات أو استعادتها. قد تكون بعض القيم تغيّرت. راجع القناة في تطبيق المكسر.");
   }
 }
}
}
