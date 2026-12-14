using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace Nabra {
// Times are expressed in milliseconds. Profile files store table indices, not the displayed units.
class Dynamics {
 internal static readonly int[] GateMs={10,20,30,40,50,60,70,80,90,100,110,120,130,140,150,160,170,180,190,200,250,300,350,400,450,500,550,600,650,700,750,800,850,900,950,1000,1100,1200,1300,1400,1500,1600,1700,1800,1900,2000};
 internal static readonly double[] Ratios={1,1.1,1.2,1.4,1.6,1.8,2,2.5,3.2,4,5.6,8,16,32,64};
 internal static readonly int[] AttackMs={0,2,3,4,5,6,7,8,9,10,12,14,16,18,20,23,26,30,35,40};
 internal static readonly int[] ReleaseMs={0,15,25,35,45,55,65,75,85,100,115,140,170,230,340,680,1000,1500,2000,3000};
 internal static readonly string[] Names={"Threshold","Attenuation","Attack","Release","Threshold","Ratio","Attack","Release","Make-up"};
 internal static readonly string[] Hints={"عتبة الفتح","خفض الضجيج","زمن الفتح","زمن الإغلاق","بدء الضغط","نسبة الضغط","زمن البدء","الاسترجاع","تعويض الكسب"};
 internal static readonly int[] Min={-59,0,0,4,-40,0,1,1,-6},Max={0,100,9,35,0,11,19,16,12};
 // Parameters 0..3 belong to Gate and 4..8 to Compressor.
 internal int[] V={-44,80,0,22,-20,7,4,11,3};
 internal bool GateOn,CompOn,Measured,RoomKnown,Conflict,Clipped,KeyOverlap,KeyKnown,WeakMiss,Conservative;
 internal double Room=-100,Keys=-100,Soft=-100,Strong=-100,Peak=-100,Normal=-100,Spread;
 internal Dynamics Duplicate(){var d=(Dynamics)MemberwiseClone();d.V=(int[])V.Clone();return d;}
 internal double Ratio {get{return Ratios[V[5]];}}
 internal double Compressed(double x){return x-Math.Max(0,x-V[4])*(1-1/Ratio)+V[8];}
 internal string Unit(int i){
   int v=V[i];
   if(i==1)return v+"%";
   if(i==2||i==3)return GateMs[v]+" ms";
   if(i==5)return Ratio.ToString("0.#")+":1";
   if(i==6)return AttackMs[v]+" ms";
   if(i==7)return ReleaseMs[v]+" ms";
   return Tone.Signed(v)+" dB";
 }
 internal string Values(int section){
   int start=section==1?0:4,n=section==1?4:5;
   return String.Join("   |   ",Enumerable.Range(start,n).Select(i=>Names[i]+" "+Unit(i)));
 }
 internal string Text(){
   return (GateOn?"Gate   "+Values(1):"Gate    —    بدون تغيير") + Environment.NewLine+
     (CompOn?"Compressor   "+Values(2):"Compressor    —    بدون تغيير");
 }
 internal bool Matches(Dynamics d,int section){
   int from=section==1?0:4,n=section==1?4:5;
   return (section==1?GateOn==d.GateOn:CompOn==d.CompOn)&&V.Skip(from).Take(n).SequenceEqual(d.V.Skip(from).Take(n));
 }
 internal void Restore(Dynamics d,int section){
   int a=section==1?0:4;
   Array.Copy(d.V,a,V,a,section==1?4:5);
   if(section==1)GateOn=d.GateOn;else CompOn=d.CompOn;
 }
 static double Q(IEnumerable<double> values,double p){
   var z=values.OrderBy(x=>x).ToArray();
   return z.Length==0?-100:z[Tone.Bound((z.Length-1)*p,0,z.Length-1)];
 }
 static int Nearest(double[] table,double desired,int lo,int hi){
   int best=lo;
   for(int i=lo+1;i<=hi;i++)if(Math.Abs(table[i]-desired)<Math.Abs(table[best]-desired))best=i;
   return best;
 }
 static double Pause(Measure m,double floor){
   // Estimate the short gaps within the spoken line. Exclude leading/trailing rest.
   var voice=new HashSet<Frame>(m.Voice(floor));int gap=-1;var gaps=new List<double>();
   double step=m.FrameMilliseconds;
   foreach(Frame f in m.Frames){
     if(voice.Contains(f)){if(gap>0&&gap*step<=550)gaps.Add(gap*step);gap=0;}
     else if(gap>=0)gap++;
   }
   return gaps.Count==0?175:Q(gaps,.65);
 }
 internal static Dynamics Fit(Reading reading){
   var d=new Dynamics();
   if(!reading.Measured)return d; // No measurement never overwrites existing dynamics by default.
   d.Measured=true;
   var m=reading.M;
   var valid=Enumerable.Range(2,m.Length-2).Where(i=>reading.Good(i)).ToArray();
   double floor=reading.Floor;
   var voice=valid.ToDictionary(i=>i,i=>m[i].Voice(floor));
   var normal=valid.Where(i=>i==2||i==3).ToArray();
   var soft=valid.Where(i=>i!=5).ToArray();
   d.Soft=soft.Min(i=>Q(voice[i].Select(f=>f.Peak),.22));
   d.Normal=normal.Average(i=>Q(voice[i].Select(f=>f.Peak),.65));
   d.Strong=valid.Max(i=>Q(voice[i].Select(f=>f.Peak),.90));
   d.Peak=m.Skip(2).Where(v=>v!=null).Max(v=>v.Peak);
   d.Clipped=d.Peak>=-.6;
   d.Spread=Math.Max(0,d.Strong-d.Soft);
   d.WeakMiss=(m.Length>4&&m[4]!=null&&!reading.Good(4))||(m[3]!=null&&!reading.Good(3));
   d.Room=m[0]!=null?m[0].P(.9,true):-100;
   d.RoomKnown=m[0]!=null&&m[0].P(.50,true)>-85&&d.Room>-82;
   if(m[1]!=null){
     double[] hits=m[1].Frames.Where(f=>f.Peak>Math.Max(-82,d.Room+2)).Select(f=>f.Peak).ToArray();
     if(hits.Length>0){d.KeyKnown=true;d.Keys=Q(hits,.85);}
   }
   double guard=d.WeakMiss?9:6;
   int ceiling=(int)Math.Floor(d.Soft-guard);
   int desired=(int)Math.Ceiling(d.Room+5);
   d.Conflict=ceiling<-59||(d.RoomKnown&&desired>ceiling);
   d.KeyOverlap=d.KeyKnown&&d.Keys+2>ceiling;
   // If a pre-existing gate hid the noise, don't infer a fictitious noise floor.
   // A speech-only starting point deliberately leaves more headroom for quiet words.
   d.Conservative=!d.RoomKnown||d.WeakMiss;
   double th=d.RoomKnown?desired:d.Soft-(d.WeakMiss?15:12);
   if(d.KeyKnown&&!d.KeyOverlap)th=Math.Max(th,Math.Ceiling(d.Keys+2));
   d.V[0]=Tone.Bound(Math.Min(ceiling,th),-59,-12);
   d.V[1]=d.Conflict?45:d.Conservative?65:d.KeyOverlap?70:(d.Soft-d.Room>19?100:85);
   d.V[2]=d.KeyKnown&&!d.KeyOverlap&&!d.Conservative&&d.Soft-d.V[0]>=11?1:0;
   double pause=normal.Average(i=>Pause(m[i],floor));
   double release=205+Math.Min(240,pause*.8)+(d.Conservative?80:0)+(d.Spread>17?55:0);
   d.V[3]=Nearest(GateMs.Select(x=>(double)x).ToArray(),release,20,26);
   d.GateOn=!d.Conflict;
   // Make compression depend on both distance and speaking dynamics, independent of EQ taste.
   double contrast=normal.Length>1?Math.Abs(Q(voice[2].Select(f=>f.Peak),.65)-Q(voice[3].Select(f=>f.Peak),.65)):0;
   double crest=valid.Average(i=>Q(voice[i].Select(f=>f.Peak-f.Db),.65));
   double ratio=1.45+Math.Max(0,d.Spread-5)*.113+Math.Min(10,contrast)*.055;
   d.V[5]=Nearest(Ratios,ratio,3,9);
   double engage=Math.Min(d.Strong-3,Math.Max(d.Strong-13,d.Normal-2.5));
   d.V[4]=Tone.Bound(engage,-40,-4);
   d.V[6]=crest>15||d.Peak>-5?1:crest>11?3:crest>8?5:8;
   d.V[7]=Nearest(ReleaseMs.Select(x=>(double)x).ToArray(),Math.Min(280,65+pause*.36+d.Spread*1.7),9,13);
   d.V[8]=0;
   double desiredMakeup=Math.Min(-15-d.Compressed(d.Normal),-8-d.Compressed(d.Peak));
   // Limit gain if a transient gets through before compression takes hold.
   double limit=Math.Min(d.Conflict?2:d.Conservative?5:8,-3-d.Peak);
   d.V[8]=Tone.Bound(Math.Min(limit,desiredMakeup),-6,8);
   d.CompOn=!d.Clipped;
   return d;
 }
 internal string GateNote(){
   if(!Measured)return "اضبط البوابة يدويًا أو ابدأ اختبار الصوت لتقدير العتبة من الغرفة والكلام.";
   if(Conflict)return "ما فيه هامش كافٍ يفصل الكلام الهادئ عن الضجيج. تركنا البوابة دون تغيير تلقائي. قرّب المايك وأعد القياس.";
   if(V[0]>Soft-3)return "العتبة قريبة من الكلام الهادئ وقد تقطع بعض الكلمات. جرّب خفضها.";
   if(RoomKnown&&V[0]<=Room)return "العتبة تحت مستوى ضجيج الغرفة. قد يظل المدخل مفتوحًا حتى وأنت ساكت.";
   if(!RoomKnown)return "لم يظهر ضجيج ثابت في السكوت. العتبة تقدير من الكلام، وقد تكون بوابة سابقة تخفي صوت الغرفة.";
   if(WeakMiss)return "ما وصل كلام كافٍ من إحدى الوضعيات الهادئة. اخترنا إغلاقًا أبطأ لتخفيف التقطيع.";
   if(KeyOverlap)return "الطقطقة تتداخل مع كلامك الهادئ. أعطينا الأولوية للكلام وقد تفتح بعض النقرات البوابة.";
   return KeyKnown?"راعينا ضجيج الغرفة ونقرات الكيبورد مع ترك هامش للكلام الهادئ.":"اعتمدنا على ضجيج الغرفة وأهدأ كلام واضح. لم تظهر نقرات منفصلة في القياس.";
 }
 internal string CompNote(){
   if(!Measured)return "ابدأ اختبار الصوت لقياس الفرق بين أخفض كلامك وأقواه. تقدر تعدّل الضغط هنا يدويًا.";
   if(Clipped)return "الإشارة قريبة من التشوّه. خفّض كسب المدخل وأعد الاختبار قبل الاعتماد على الضغط.";
   if(Compressed(Peak)>-1||Peak+V[8]>0)return "تعويض الكسب مرتفع وقد يسبب تشوّهًا عند الحروف القوية. جرّب خفضه.";
   if(Strong<=V[4])return "عتبة الضغط أعلى من أغلب كلامك. اخفضها إذا تبي تقرّب مستوى الصوت القريب والبعيد.";
   return "الفرق بين الكلام الهادئ والقوي يقارب "+Math.Round(Spread)+" ديسيبل. بعد الضغط يُتوقع حوالي "+Math.Round(Compressed(Strong)-Compressed(Soft))+" ديسيبل قبل أثر زمن الاستجابة.";
 }
 internal void WriteMini(XElement dsp,XElement ui){
   if(GateOn){
     // The basic slider has several positions for some integer thresholds.
     if((string)dsp.Attribute("MIC_GATE_THRESOLD")!=V[0].ToString()||dsp.Attribute("MIC_GATE_MACRO_AMOUNT")==null)
       dsp.SetAttributeValue("MIC_GATE_MACRO_AMOUNT",Tone.Bound((59+V[0])*100.0/59,0,100));
     dsp.SetAttributeValue("MIC_GATE_THRESOLD",V[0]);
     dsp.SetAttributeValue("MIC_GATE_ENABLE",1);dsp.SetAttributeValue("MIC_GATE_ATTEN",V[1]);
     dsp.SetAttributeValue("MIC_GATE_ATTACK",V[2]);dsp.SetAttributeValue("MIC_GATE_RELEASE",V[3]);
     if(ui!=null)ui.SetAttributeValue("gateAdvanced",1);
   }
   if(CompOn){
     dsp.SetAttributeValue("MIC_COMP_THRESHOLD",V[4]);dsp.SetAttributeValue("MIC_COMP_RATIO",V[5]);
     dsp.SetAttributeValue("MIC_COMP_ATTACK",V[6]);dsp.SetAttributeValue("MIC_COMP_RELEASE",V[7]);
     dsp.SetAttributeValue("MIC_COMP_MAKEUPGAIN",V[8]);dsp.SetAttributeValue("MIC_COMP_SELECT",1);
     if(ui!=null)ui.SetAttributeValue("compAdvanced",1);
   }
 }
}
// Preview processor. Each block has independent state and only touches the playback copy.
class DynamicsProcessor {
 readonly bool gate,comp;
 readonly double openAt,closeAt,minGain,opening,closing,ct,ratio,attack,release,makeup;
 readonly int holdSamples;
 int remaining;
 double envelope,gr;
 public DynamicsProcessor(Dynamics d,int rate){
   gate=d.GateOn;comp=d.CompOn;
   openAt=Math.Pow(10,d.V[0]/20.0);closeAt=openAt*.71;
   minGain=d.V[1]>=100?0:Math.Pow(10,-.6*d.V[1]/20);
   envelope=minGain;
   holdSamples=(int)(rate*.036);
   opening=1-Math.Exp(-3000.0/(rate*Dynamics.GateMs[d.V[2]]));
   closing=1-Math.Exp(-3000.0/(rate*Dynamics.GateMs[d.V[3]]));
   ct=d.V[4];ratio=1-1/d.Ratio;
   attack=1-Math.Exp(-1000.0/(rate*Dynamics.AttackMs[d.V[6]]));
   release=1-Math.Exp(-1000.0/(rate*Dynamics.ReleaseMs[d.V[7]]));
   makeup=d.V[8];
 }
 public double Gate(double x){
   if(!gate)return x;
   if(Math.Abs(x)>(remaining>0?closeAt:openAt))remaining=holdSamples;
   if(remaining>0){remaining--;envelope+=opening*(1-envelope);}
   else envelope+=closing*(minGain-envelope);
   return x*envelope;
 }
 public double Compress(double x){
   if(!comp)return x;
   double reduction=Math.Max(0,20*Math.Log10(Math.Max(1e-8,Math.Abs(x)))-ct)*ratio;
   gr+=(reduction-gr)*(reduction>gr?attack:release);
   return x*Math.Pow(10,(makeup-gr)/20.0);
 }
}
}
