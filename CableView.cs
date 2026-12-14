using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
namespace Nabra {
partial class Studio {
 CableStream live;
 DispatcherTimer liveClock;
 void StopLive(){
   if(liveClock!=null){liveClock.Stop();liveClock=null;}
   if(live!=null){live.Cancel=true;live=null;}
 }
 void CableOptions(){
   StopSound();
   var mic=ActiveMic;ShowCable(mic,CablePair.Detect(mic));
 }
 void ShowCable(Mic mic,CablePair pair){
   var a=Dialog("معالجة الصوت في ويندوز",501);
   Txt(a,"تبقى إعدادات المكسر كما هي. يمرّ صوت المايك بعد المعالجة إلى الكابل الافتراضي طوال تشغيل هذه النافذة.",33,97,563,66,16,Ink.Ink1);
   Box(a,33,168,563,86,Ink.Bg,Ink.Edge,11);
   Txt(a,ShortLabel(mic==null?"—":mic.Name,52),44,181,539,32,15,Ink.Ink1,true,false,true);
   Txt(a,"EQ    "+(chain.GateOn?"+    Gate    ":"")+(chain.CompOn?"+    Compressor    ":"")+" →    CABLE Output",44,216,539,29,14,Ink.Accent,true,false,true);
   if(pair==null){
     Txt(a,"ما لقينا زوج VB-CABLE القياسي أو المدخل غير متاح. تحتاج مايكًا مستقلًا ومدخلي CABLE Input وCABLE Output من VB-Audio. البرنامج ما يثبّت تعريفات ولا يغيّر الجهاز الافتراضي.",34,279,560,117,15,Ink.Warm);
     Btn(a,"حفظ وتصدير",323,427,272,47,SaveOptions,true);
     Btn(a,"رجوع",33,427,272,47,DeviceOptions);return;
   }
   var status=Txt(a,"اختر CABLE Output كميكروفون في تطبيقك. أي برنامج يستمع لهذا الكابل يقدر يسمعك بعد التشغيل. أوقف الاستماع من السماعات الخارجية لتجنب الصدى.",33,271,563,87,15,Ink.Sub);
   var input=Put(a,new ComboBox{ItemsSource=new[]{"المدخل الأول أو الأحادي","المدخل الثاني"},SelectedIndex=0,FlowDirection=FlowDirection.RightToLeft},325,366,271,40);
   AutomationProperties.SetName(input,"قناة الميكروفون للمعالجة");
   var bar=Put(a,new ProgressBar{Maximum=1,Minimum=0,Foreground=Ink.B(Ink.Accent),Background=Ink.B(Ink.Bg),BorderThickness=new Thickness(0)},33,380,269,10);
   Button start=null;
   start=Btn(a,"تشغيل المعالجة",323,427,272,47,()=>{
     if(live!=null){StopLive();Dismiss();return;}
     var session=new CableStream();live=session;
     int channel=input.SelectedIndex;input.IsEnabled=false;
     start.Content="إيقاف المعالجة";status.Text="جارٍ توصيل المايك بالكابل…";
     session.Start(mic,pair,(int[])gains.Clone(),chain.Duplicate(),channel);
     liveClock=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(80)};
     liveClock.Tick+=(s,e)=>{
       if(live!=session)return;
       if(session.Ended){
         StopLive();status.Text=session.Error??"توقفت المعالجة.";
         status.Foreground=Ink.B(Ink.Warm);bar.Value=0;
         start.Content="إعادة التشغيل";input.IsEnabled=true;return;
       }
       if(session.Ready){
         status.Text="المايك يعمل الآن عبر CABLE Output. إغلاق هذه النافذة أو الضغط على Esc يوقف تمرير الصوت.";
         status.Foreground=Ink.B(Ink.Accent);bar.Value=Math.Sqrt(session.Peak);
       }
     };liveClock.Start();
   },true);
   Btn(a,"إغلاق",33,427,272,47,Dismiss);
 }
}
}
