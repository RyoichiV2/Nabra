using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;
namespace Nabra {
class Frame {
 public double Peak,Db; public double[] Power;
}
class Measure {
 readonly int N;
 readonly double[] re,im,win;
 readonly int[] edges={35,110,245,830,2300,5100,11500};
 public readonly int Rate;
 public double FrameMilliseconds {get{return N*1000.0/Rate;}}
 int pos;double sum,max;
 public float[] Clip;public int Size;
 public List<Frame> Frames=new List<Frame>();
 public double Peak=-100;
 public Measure(int rate,int clipSeconds){
   Rate=rate;N=rate>96000?16384:rate>48000?8192:rate>24000?4096:2048;
   re=new double[N];im=new double[N];win=new double[N];
   for(int i=0;i<N;i++)win[i]=0.5-0.5*Math.Cos(2*Math.PI*i/(N-1));
   if(clipSeconds>0)Clip=new float[rate*clipSeconds];
 }
 public void Forget(){if(Clip!=null)Array.Clear(Clip,0,Clip.Length);Clip=null;Size=0;Array.Clear(re,0,N);Array.Clear(im,0,N);}
 public static double Db(double p){return 10*Math.Log10(Math.Max(1e-10,p));}
 public void Push(float x) {
   if(Clip!=null&&Size<Clip.Length)Clip[Size++]=x;
   re[pos]=x*win[pos];im[pos]=0;pos++;max=Math.Max(max,Math.Abs(x));sum+=x*x;
   if(pos!=N)return;
   pos=0;
   var fr=new Frame{Peak=Db(max*max),Db=Db(sum/N),Power=new double[6]};
   Peak=Math.Max(Peak,fr.Peak);Frames.Add(fr);max=sum=0;
   if(fr.Db>-95){
     for(int i=1,j=0;i<N;i++){
       int bit=N>>1;for(; (j&bit)!=0;bit>>=1)j^=bit;j^=bit;
       if(i<j){double a=re[j];re[j]=re[i];re[i]=a;}
     }
     for(int len=2;len<=N;len*=2){
       double a=Math.Cos(-2*Math.PI/len),b=Math.Sin(-2*Math.PI/len);
       for(int i=0;i<N;i+=len){
         double u=1,v=0;
         for(int j=i;j<i+len/2;j++){
           int k=j+len/2;double r=u*re[k]-v*im[k],q=u*im[k]+v*re[k];
           re[k]=re[j]-r;im[k]=im[j]-q;re[j]+=r;im[j]+=q;
           double t=u*a-v*b;v=u*b+v*a;u=t;
         }
       }
     }
     int index=0;
     for(int i=1;i<N/2;i++){
       double f=i*(double)Rate/N;if(f<edges[0])continue;
       while(index<6 && f>=edges[index+1])index++;
       if(index>=6)break;
       fr.Power[index]+=2*(re[i]*re[i]+im[i]*im[i])/(0.375*N*N);
     }
   }
   Array.Clear(re,0,N);Array.Clear(im,0,N);
 }
 public double P(double q,bool peak=false){
   if(Frames.Count==0)return -100;
   var a=Frames.Select(f=>peak?f.Peak:f.Db).OrderBy(v=>v).ToArray();
   return a[(int)Math.Round(q*(a.Length-1))];
 }
 public List<Frame> Voice(double floor){
   double min=Math.Max(-63,Math.Max(floor+7,P(0.90)-18));
   return Frames.Where(f=>f.Db>min && Db(f.Power[1]+f.Power[2]+f.Power[3]+f.Power[4])>min-4).ToList();
 }
 public bool Valid(double floor){
   var voiced=Voice(floor);
   if(voiced.Count*N<0.85*Rate || P(.92)-floor<8 || Peak<-51 || P(.93)-P(.12)<4)return false;
   return voiced.Sum(f=>f.Power[2]+f.Power[3]+f.Power[4])>0.015*voiced.Sum(f=>f.Power.Sum());
 }
 public double[] Shape(double floor){
   var voice=Voice(floor);
   if(voice.Count==0)return new double[6];
   var raw=new double[6];
   foreach(var f in voice){for(int i=0;i<6;i++)raw[i]+=f.Power[i];}
   double all=Math.Max(1e-12,raw.Sum());
   return raw.Select(v=>Db(v/all)).ToArray();
 }
}
class Tone {
 public string Name,Sub,Code; public int[] Gains;
 public Tone(string n,string s,string c,params int[] g){Name=n;Sub=s;Code=c;Gains=g;}
 public override string ToString(){return Name;}
 public static readonly int[] Hz={80,150,480,1600,3200,7800};
 public static readonly string[] Labels={"80","150","480","1.6k","3.2k","7.8k"};
 public static readonly string[] Terms={"القرار","الدفء","الوسط","النطق","الوضوح","البريق"};
 public static readonly Tone[] All={
   new Tone("بودكاست دافئ","دفء وعمق مع وضوح الحروف","Podcast",-4,2,-3,1,0,-1),
   new Tone("طبيعي","توازن يحافظ على طابع صوتك","Natural",-2,0,-1,0,0,0),
   new Tone("ألعاب ومحادثات","كلام أوضح وسط أصوات اللعبة","Gaming",-5,-1,-2,2,3,-1),
   new Tone("إذاعي","حضور قوي وقرار ممتلئ","Radio",-3,3,-3,1,2,1),
   new Tone("ناعم","حدّة أقل في السين والشين","Soft",-3,1,-1,0,-1,-3),
   new Tone("شرح وتعليق","تفاصيل أوضح للكلام الهادئ","Narration",-4,0,-2,1,2,1)
 };
 public static string Signed(int x){return x.ToString("+0;-0;0",CultureInfo.InvariantCulture);}
 public static int Bound(double x,int lo,int hi){return Math.Max(lo,Math.Min(hi,(int)Math.Round(x,MidpointRounding.AwayFromZero)));}
}
class Reading {
 public Measure[] M;
 public double Floor {get{return M==null||M[0]==null?-100:M[0].P(0.85);}}
 public bool Good(int i){return i>=2&&M!=null&&i<M.Length&&M[i]!=null&&M[i].Valid(Floor);}
 public bool Measured{get{return Good(2)||Good(3);}}
 public void Clear(){if(M!=null)foreach(var m in M)if(m!=null)m.Forget();M=null;}
 public int[] Recommend(int tone){
   int[] g=(int[])Tone.All[tone].Gains.Clone();
   if(!Measured)return g;
   double[] a=Good(2)?M[2].Shape(Floor):M[3].Shape(Floor),b=Good(3)?M[3].Shape(Floor):a;
   // Broad speech zones, in dB relative to all six zones. A conservative correction is added to each chosen preset.
   double[] reference={-17,-6,-3.6,-11,-15,-21};
   for(int i=0;i<6;i++){
     double band=.50*a[i]+.50*b[i];
     int adjust=Tone.Bound((reference[i]-band)*.24,-2,2);
     if(i==0)adjust=Math.Min(0,adjust);
     if(band<-41||i==5)adjust=Math.Min(1,adjust);
     if(i==5 && M[2]!=null && M[2].Rate<20000)adjust=0;
     if(i==1 && b[i]<a[i]-4)adjust=Math.Max(adjust,1);
     if(i==0 && Floor>-50)adjust=Math.Min(adjust,-1);
     if(M[1]!=null && M[1].Peak>-48 && i>=4)adjust=Math.Min(adjust,0);
     g[i]=Tone.Bound(g[i]+adjust,-7,5);
   }
   return g;
 }
 public string Value(int i){
   if(M==null||i>=M.Length||M[i]==null)return "—";
   return M[i].Peak<=-90?"< −90":M[i].Peak.ToString("0.0",CultureInfo.InvariantCulture).Replace("-","−");
 }
 public string Hint(){
   if(!Measured)return "هذا ضبط مبدئي بلا قياس. ابدأ الاختبار لتخصيصه حسب صوتك وغرفتك.";
   if(M.Skip(2).Any(x=>x!=null&&x.Peak>=-.6))return "الصوت قريب من التشوّه. خفّض كسب المدخل قليلًا وأعد الاختبار.";
   if(!Good(2)||!Good(3))return "اعتمدنا على مسافة واحدة فقط. أعد الاختبار للحصول على مقارنة بين القريب والبعيد.";
   if(M[3].Peak<-35||M[2].Peak-M[3].Peak>12)return "الإشارة تضعف من بعيد. قرّب المايك أو وجّهه نحو فمك قبل زيادة الكسب.";
   if(Floor>-44)return "ضجيج الغرفة مرتفع. أبعد المايك عن تيار الهواء وجرّب وضعه أقرب إلى فمك.";
   if(M[1]!=null && M[1].Peak>M[3].Peak-13)return "نبضات الكيبورد قريبة من مستوى الكلام. أبعده عن المايك واستخدم ذراعًا معزولًا.";
   if(M[0]!=null&&M[0].Peak<=-90)return "لم تمر إشارة وقت السكوت. قد تكون بوابة الصوت مفعّلة، لذلك لا يمكن تقدير ضجيج الغرفة الخام.";
   return "التقط المدخل كلامك من المسافتين. استمع للمقارنة وغيّر الترددات درجة واحدة كل مرة.";
 }
}
class Filter {
 double b0,b1,b2,a1,a2,z1,z2;
 public Filter(double hz,int gain,int rate){
   double w=2*Math.PI*Math.Min(rate*.44,hz)/rate;
   double a=Math.Pow(10,gain/40.0),alpha=Math.Sin(w)/(2*1.04),d=1+alpha/a;
   b0=(1+alpha*a)/d;b1=-2*Math.Cos(w)/d;b2=(1-alpha*a)/d;a1=b1;a2=(1-alpha/a)/d;
 }
 public double Run(double x){double y=b0*x+z1;z1=b1*x-a1*y+z2;z2=b2*x-a2*y;return y;}
 public double Db(double freq,int rate){
   double w=2*Math.PI*freq/rate;
   double r=b0+b1*Math.Cos(w)+b2*Math.Cos(2*w),i=b1*Math.Sin(w)+b2*Math.Sin(2*w);
   double u=1+a1*Math.Cos(w)+a2*Math.Cos(2*w),v=a1*Math.Sin(w)+a2*Math.Sin(2*w);
   return 10*Math.Log10((r*r+i*i)/(u*u+v*v));
 }
 public static Filter[] Bank(int[] gains,int rate){return Tone.Hz.Select((v,i)=>new Filter(v,gains[i],rate)).ToArray();}
 public static MemoryStream Wav(Measure m,int[] gains,bool wet,Dynamics dyn=null){
   var processor=new DynamicsProcessor(dyn??new Dynamics(),m.Rate);
   var bank=Bank(gains,m.Rate);var processed=new float[m.Size];double peak=0;
   for(int i=0;i<m.Size;i++){
     double x=processor.Gate(m.Clip[i]);
     foreach(var f in bank)x=f.Run(x);
     x=processor.Compress(x);processed[i]=(float)x;peak=Math.Max(Math.Abs(x),peak);
   }
   // Both versions use the same ceiling trim. Do not undo the selected make-up gain.
   double scale=Math.Min(1,.86/Math.Max(.001,Math.Max(peak,Math.Pow(10,m.Peak/20))));
   var ms=new MemoryStream();var wr=new BinaryWriter(ms);
   wr.Write(Encoding.ASCII.GetBytes("RIFF"));wr.Write(36+m.Size*2);wr.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
   wr.Write(16);wr.Write((short)1);wr.Write((short)1);wr.Write(m.Rate);wr.Write(2*m.Rate);wr.Write((short)2);wr.Write((short)16);
   wr.Write(Encoding.ASCII.GetBytes("data"));wr.Write(2*m.Size);
   for(int i=0;i<m.Size;i++)wr.Write((short)(32767*scale*(wet?processed[i]:m.Clip[i])));
   Array.Clear(processed,0,processed.Length);wr.Flush();ms.Position=0;return ms;
 }
}
class Export {
 public static XDocument Calibration(string source,Family kind=Family.Mini){
   var neutral=new Dynamics{GateOn=true,CompOn=true,V=new[]{-59,0,0,23,0,0,3,11,0}};
   var xml=Profile(source,new int[6],neutral,kind);
   var dsp=xml.Root.Element("dspTreeMicProfile");
   dsp.SetAttributeValue("MIC_GATE_ENABLE",0);
   if(dsp.Attribute("MIC_DEESS_AMOUNT")!=null)dsp.SetAttributeValue("MIC_DEESS_AMOUNT",0);
   return xml;
 }
 public static XDocument Mini(string source,int[] gains,Dynamics dyn=null){
   return Profile(source,gains,dyn,Family.Mini);
 }
 public static XDocument Profile(string source,int[] gains,Dynamics dyn,Family kind){
   if(kind!=Family.Mini&&kind!=Family.Full)throw new InvalidDataException("هذا المدخل لا يستخدم ملفات GoXLR.");
   var opt=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1024*512};
   XDocument x;using(var rd=XmlReader.Create(source,opt))x=XDocument.Load(rd,LoadOptions.PreserveWhitespace);
   string bad="اختر ملف ميكروفون GoXLR صالحًا بامتداد goxlrMicProfile.";
   if(x.Root==null||x.Root.Name!="MicProfileTree"||x.Root.Elements("dspTreeMicProfile").Count()!=1||x.Root.Elements("setupTreeMicProfile").Count()!=1)throw new InvalidDataException(bad);
   var dsp=x.Root.Element("dspTreeMicProfile");
   bool full=kind==Family.Full;
   string[] fields=full?new[]{"31.5HZ","63HZ","125HZ","250HZ","500HZ","1KHZ","2KHZ","4KHZ","8KHZ","16KHZ"}:new[]{"90HZ","250HZ","500HZ","1KHZ","3KHZ","8KHZ"};
   int[] levels=full?BandFit.Map(gains,BandFit.Full):gains;
   for(int i=0;i<fields.Length;i++){
     string k=(full?"MIC_EQ_":"MIC_MINI_EQ_")+fields[i];
     if(dsp.Attribute(k+"_GAIN")==null||dsp.Attribute(k+"_F")==null)throw new InvalidDataException(bad);
     if(full)dsp.SetAttributeValue(k+"_F",BandFit.Full[i].ToString("0.0",CultureInfo.InvariantCulture));
     else dsp.SetAttributeValue(k+"_F",Tone.Hz[i]);
     dsp.SetAttributeValue(k+"_GAIN",levels[i]);
   }
   if(dyn!=null)dyn.WriteMini(dsp,x.Root.Element("micProfileUIMicProfile"));
   return x;
 }
 public static string Report(Reading reading,int[] gains,int tone,Dynamics dyn=null){
   if(dyn==null)dyn=Dynamics.Fit(reading);
   var sb=new StringBuilder();
   sb.AppendLine("نبرة   /   NABRA     •     "+Tone.All[tone].Name);
   sb.AppendLine(reading.Measured?"ضبط مبني على قياس الميكروفون":"ضبط يدوي دون قياس");
   sb.AppendLine("EQ · Peaking · Q ≈ 1.04");
   for(int i=0;i<6;i++)sb.AppendLine(String.Format(CultureInfo.InvariantCulture,"{0,5} Hz    {1,3} dB",Tone.Hz[i],Tone.Signed(gains[i])));
   sb.AppendLine();sb.AppendLine(dyn.Text());
   if(reading.Measured){
     sb.AppendLine();sb.AppendLine("ذروة الإشارة   (dBFS)");
     string[] names={"الغرفة","الكيبورد","الكلام القريب","الكلام البعيد","الكلام الهادئ","الكلام القوي"};
     for(int i=0;i<names.Length;i++)sb.AppendLine(names[i]+"    \u200e"+reading.Value(i));
     sb.AppendLine(dyn.GateNote());sb.AppendLine(dyn.CompNote());
   }
   sb.AppendLine(reading.Hint());sb.AppendLine("الأرقام تقريبية. تأكد من مستوى الخرج بعد التطبيق، وتجنب تكرار المعالجة على أكثر من برنامج.");
   return sb.ToString();
 }
}
}
