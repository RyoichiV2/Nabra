using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Nabra {
partial class Studio {
 TextBlock headline,instruction,timeleft,level,progress,prelabel;
 Plot wave;
 Border progressBar;
 TextBlock[] stages,markers;
 int lastStage=-1;
 double[] history;
 void Begin(){
   if(String.IsNullOrEmpty(device))return;
   StopCapture();reading.Clear();Header(1);
   var plan=TestPlan();
   running=new Capture();
   running.Start(device,plan,keep);TestUI(plan);clock.Start();
 }
 void TestUI(int[] plan){
   Txt(body,"اختبار الصوت",520,23,559,56,32,Ink.Ink1,true);
   var mic=mics.FirstOrDefault(m=>m.Id==device);
   Txt(body,mic==null?"Microphone":mic.Name,374,78,701,30,15,Ink.Sub,false,false).TextAlignment=TextAlignment.Right;
   Btn(body,"إيقاف الاختبار",42,43,154,42,()=>{StopCapture();Home();});
   Box(body,42,125,738,456);
   Box(body,801,125,277,456);
   Txt(body,"خطوات القياس",823,148,229,34,19,Ink.Ink1,true);
   stages=new TextBlock[Tests.Length];markers=new TextBlock[Tests.Length];
   lastStage=-1;
   int num=0;
   foreach(int k in plan){
     double y=196+num*(plan.Length>5?44:plan.Length>4?52:62);
     markers[k]=Txt(body,(num+1).ToString("00"),998,y,48,32,17,Ink.Dim,true,false,true);
     stages[k]=Txt(body,Tests[k],819,y-2,165,34,18,Ink.Sub,true);
     num++;
   }
   Rule(body,825,465,228);
   Txt(body,"النبرة المختارة",825,484,226,26,14,Ink.Sub);
   Txt(body,Tone.All[tone].Name,825,512,226,40,20,Ink.Accents[tone],true);
   prelabel=Txt(body,"جارٍ توصيل المايك",115,151,592,35,16,Ink.Accent,true,true,true);
   headline=Txt(body,"استعد",76,192,670,65,33,Ink.Ink1,true,true,true);
   instruction=Txt(body,"",71,262,680,90,22,Ink.Ink1,false,true,true);
   history=Enumerable.Repeat(-96.0,98).ToArray();
   wave=Put(body,new Plot{Signal=true,Bars=history},87,372,648,98);
   Rule(body,78,491,665);
   level=Txt(body,"— dBFS",85,515,194,36,18,Ink.Accent,true,false);
   timeleft=Txt(body,"",483,510,257,45,22,Ink.Ink1,true);
   progress=Txt(body,"",278,519,258,32,14,Ink.Sub,false,true,true);
   Box(body,43,606,1034,6,Ink.Edge,Ink.Edge,3);
   progressBar=Box(body,43,606,1,6,Ink.Accent,Ink.Accent,3);
   Txt(body,keep?"المقارنة مفعّلة. تبقى مقاطع الكلام في الذاكرة إلى أن تعود للبداية.":"نحلّل الشدة والترددات دون حفظ مقاطع صوتية.",87,627,950,32,14,Ink.Dim,false,true,true);
 }
 void TestStep(int stage,int left,double pk,int elapsed,int total){
   if(stage<0)return;
   if(stage!=lastStage){
     for(int i=0;i<stages.Length;i++)if(stages[i]!=null){
       stages[i].Foreground=Ink.B(i==stage?Ink.Accent:i<stage?Ink.Ink1:Ink.Sub);
       markers[i].Foreground=Ink.B(i<=stage?Ink.Accent:Ink.Dim);
       if(i<stage)markers[i].Text="✓";
     }
     lastStage=stage;
   }
   string[] prep={"جهّز المكان","جهّز يدك على الكيبورد","خذ وضعيتك العادية","ابتعد إلى مسافتك المعتادة","ارجع لمسافتك العادية","ابقَ على نفس المسافة"};
   string[] titles={"خلّ المكان هادي","اكتب بدون كلام","اقرأ بصوتك الطبيعي","كرّر الجملة من بعيد","اقرأ بهدوء بدون همس","ارفع صوتك قليلًا بدون صراخ"};
   string[] description={"لا تتكلم ولا تضغط أي زر.\nخلّ المكيف على وضعه المعتاد.","اضغط أزرار الحروف مثل عادتك.\nتجنّب زر المسافة والاختصارات.",Message,Message,"صباح الخير، اليوم بنجرّب صوت المايك.\nردّد الجملة بهدوء.","صباح الخير، اليوم بنجرّب صوت المايك.\nكررها بنبرة حماسية."};
   prelabel.Text=left<0?"استعد للخطوة التالية":"جارٍ القياس الآن";
   prelabel.Foreground=Ink.B(left<0?Ink.Warm:Ink.Accent);
   headline.Text=left<0?prep[stage]:titles[stage];
   instruction.Text=left<0?(stage>=2?"ابدأ القراءة بعد انتهاء العد التنازلي.":"يبدأ القياس بعد انتهاء العد التنازلي."):description[stage];
   timeleft.Text=left<0?"نبدأ بعد "+(-left):"المتبقي  "+left+"  ث";
   level.Text=(pk<-90?"< −90":pk.ToString("0.0").Replace("-","−"))+" dBFS";
   level.Foreground=Ink.B(pk>-2?Ink.Red:Ink.Accent);
   progress.Text=pk>-1?"إشارة عالية جدًا":pk<-85?"لا توجد إشارة حاليًا":"مستوى مدخل المايك";
   Array.Copy(history,1,history,0,history.Length-1);history[history.Length-1]=pk;wave.InvalidateVisual();
   progressBar.Width=Math.Max(1,Math.Min(1034,1034.0*elapsed/(1000*total)));
   Canvas.SetLeft(progressBar,1077-progressBar.Width);
 }
 void Tick(object sender,EventArgs e){
   var c=running;if(c==null)return;
   if(!c.Ended){TestStep(c.Stage,c.Left,c.Level,c.Elapsed,c.Total);return;}
   clock.Stop();running=null;
   if(c.Cancel){Home();return;}
   if(!String.IsNullOrEmpty(c.Error)){Devices();Home();Info("تعذّر القياس",c.Error);return;}
   reading.M=c.Results;
   if(!reading.Measured){
     Home();
     var b=Dialog("ما وصل كلام كافٍ للمعايرة",309);
     Txt(b,"تأكد من اختيار مدخل المايك وفك الكتم. اقرأ الجملة كاملة عند ظهورها، وتجنّب تشغيل الموسيقى. إذا كان صوتك يتقطّع، راجع عتبة بوابة الصوت في المكسر.",31,105,563,103,17);
     Btn(b,"إعادة المحاولة",30,237,176,46,()=>{Dismiss();Begin();},true);
     Btn(b,"تغيير المايك",222,237,173,46,Dismiss);
     Btn(b,"ضبط يدوي",413,237,176,46,Manual);return;
   }
   NewMix();
 }
 void StopCapture(){
   clock.Stop();
   if(running!=null){
     running.Cancel=true;
     if(running.Ended&&running.Results!=null)foreach(var m in running.Results)if(m!=null)m.Forget();
     running=null;
   }
 }
}
}
