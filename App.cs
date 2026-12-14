using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Markup;
using System.Windows.Automation;
using System.Windows.Shell;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Globalization;
using System.Text;
using Microsoft.Win32;
using System.Media;

[assembly:AssemblyTitle("Nabra | نبرة")]
[assembly:AssemblyDescription("معايرة نبرة الميكروفون")]
[assembly:AssemblyVersion("1.3.0.0")]
namespace Nabra {
partial class Studio:Window {
 const int W=1120,H=758;
 Canvas root,body,top,overlay;
 int tone=0;
 bool keep,keyboard=true,far=true,rangeTest=true;
 Reading reading=new Reading();
 List<Mic> mics=new List<Mic>();
 string device="";
 int[] gains;
 Capture running;
 DispatcherTimer clock=new DispatcherTimer();
 static readonly string[] Tests={"هدوء الغرفة","الكيبورد","الكلام القريب","الكلام البعيد","الكلام الهادئ","الكلام القوي"};
 static readonly string[] Steps={"النبرة والمدخل","اختبار الصوت","الضبط النهائي"};
 const string Message="صباح الخير، اليوم بنجرّب صوت المايك\nونشوف كيف يطلع الكلام من قريب ومن بعيد.";
 [STAThread] public static void Main(string[] args){
   CultureInfo.DefaultThreadCurrentCulture=CultureInfo.InvariantCulture;
   CultureInfo.DefaultThreadCurrentUICulture=new CultureInfo("ar-SA");
   var app=new Application();
   using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Skin.xaml")){
     app.Resources=(ResourceDictionary)XamlReader.Load(stream);
   }
   var studio=new Studio();
#if LAB
   if(args.Length>0){studio.Check(args);return;}
#endif
   app.Run(studio);
 }
 public Studio(){
   Title="نبرة  |  Nabra";FontFamily=new FontFamily("Segoe UI");Background=Ink.B(Ink.Bg);
   UseLayoutRounding=true;TextOptions.SetTextFormattingMode(this,TextFormattingMode.Ideal);
   WindowStartupLocation=WindowStartupLocation.CenterScreen;
   var wa=SystemParameters.WorkArea;
   double factor=Math.Min(1,Math.Min((wa.Width-32)/W,(wa.Height-26)/H));
   Width=W*factor;Height=H*factor;MinWidth=Math.Min(790,Width);MinHeight=Math.Min(535,Height);
   WindowStyle=WindowStyle.None;
   WindowChrome.SetWindowChrome(this,new WindowChrome{CaptionHeight=0,ResizeBorderThickness=new Thickness(6),CornerRadius=new CornerRadius(0),GlassFrameThickness=new Thickness(0),UseAeroCaptionButtons=false});
   root=new Canvas{Width=W,Height=H,Background=Ink.B(Ink.Bg)};
   var vb=new Viewbox{Stretch=Stretch.Uniform,Child=root};
   Content=vb;
   top=Put(root,new Canvas{Background=Ink.B(Ink.Bg)},0,0,W,79);
   body=Put(root,new Canvas(),0,80,W,678);
   top.MouseLeftButtonDown+=(s,e)=>{if(e.Source==top&&e.ButtonState==MouseButtonState.Pressed){if(e.ClickCount==2)Maximize();else DragMove();}};
   clock.Interval=TimeSpan.FromMilliseconds(45);clock.Tick+=Tick;
   Closing+=(s,e)=>{if(pending!=null){pending.Cancel=true;e.Cancel=true;return;}StopLive();StopCapture();StopSound();reading.Clear();};
   PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape&&pending==null){if(overlay!=null)Dismiss();else if(running!=null){StopCapture();Home();}else StopSound();}};
   Devices();Home();
 }
 void Maximize(){WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;}
 static T Put<T>(Canvas p,T child,double x,double y,double w,double h)where T:FrameworkElement{
   child.Width=w;child.Height=h;Canvas.SetLeft(child,x);Canvas.SetTop(child,y);p.Children.Add(child);return child;
 }
 static TextBlock Txt(Canvas p,string s,double x,double y,double w,double h,double sz=15,string color=Ink.Ink1,bool bold=false,bool ar=true,bool center=false){
   var t=new TextBlock{Text=s,FontSize=sz,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
     FontFamily=new FontFamily("Segoe UI"),Foreground=Ink.B(color),TextWrapping=TextWrapping.Wrap,
     FlowDirection=ar?FlowDirection.RightToLeft:FlowDirection.LeftToRight,TextAlignment=center?TextAlignment.Center:TextAlignment.Left,
     IsHitTestVisible=false};
   return Put(p,t,x,y,w,h);
 }
 static Border Box(Canvas p,double x,double y,double w,double h,string fill=Ink.Card,string border=Ink.Edge,double r=16){
   return Put(p,new Border{Background=Ink.B(fill),BorderBrush=Ink.B(border),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(r),IsHitTestVisible=false},x,y,w,h);
 }
 static void Rule(Canvas p,double x,double y,double w,double h=1){Box(p,x,y,w,h,Ink.Edge,Ink.Edge,0);}
 static Button Btn(Canvas p,string text,double x,double y,double w,double h,Action click,bool strong=false,bool plain=false){
   var b=new Button{Content=text,FontSize=15,FlowDirection=FlowDirection.RightToLeft,HorizontalContentAlignment=HorizontalAlignment.Center};
   if(strong){b.Background=Ink.B(Ink.Accent);b.Foreground=Ink.B(Ink.Dark);b.BorderBrush=Ink.B(Ink.Accent);b.FontWeight=FontWeights.Bold;}
   if(plain){b.Background=Brushes.Transparent;b.BorderBrush=Brushes.Transparent;b.Foreground=Ink.B(Ink.Sub);}
   b.Click+=(s,e)=>click();return Put(p,b,x,y,w,h);
 }
 static Button Ico(Canvas p,string glyph,string label,double x,double y,double w,Action click){
   Button b=Btn(p,glyph,x,y,w,36,click,false,true);
   b.FontFamily=new FontFamily("Segoe MDL2 Assets");b.FontSize=15;b.FlowDirection=FlowDirection.LeftToRight;b.ToolTip=label;
   AutomationProperties.SetName(b,label);return b;
 }
 static CheckBox CheckBoxAt(Canvas p,string s,bool value,double x,double y,double w,Action<bool> update){
   var cb=new CheckBox{Content=s,IsChecked=value,FlowDirection=FlowDirection.RightToLeft};
   cb.Click+=(a,e)=>update(cb.IsChecked==true);return Put(p,cb,x,y,w,28);
 }
 void Header(int pg){
   Dismiss();StopSound();body.Children.Clear();top.Children.Clear();
   Put(top,new Logo(),1040,20,38,36).IsHitTestVisible=false;
   Txt(top,"نبرة",944,8,80,54,31,Ink.Ink1,true);
   Txt(top,"N A B R A",889,30,80,22,12,Ink.Dim,true,false);
   Ico(top,"\uE8BB","إغلاق",21,21,39,Close);
   Ico(top,"\uE739","تكبير أو استعادة",65,21,39,Maximize);
   Ico(top,"\uE921","تصغير",109,21,39,()=>WindowState=WindowState.Minimized);
   Rule(top,164,28,1,22);
   Btn(top,"مساعدة",179,20,90,38,Help,false,true).IsEnabled=pg!=1;
   undoMix=Ico(top,"\uE7A7","تراجع عن آخر تطبيق على المكسر",273,21,42,UndoLink);
   if(previous!=null&&previous.Target!=null)undoMix.ToolTip="تراجع عن التطبيق على "+previous.Target.Caption;
   undoMix.Foreground=Ink.B(Ink.Accent);undoMix.Visibility=previous!=null&&pg!=1?Visibility.Visible:Visibility.Hidden;
   for(int i=0;i<3;i++){
     double x=767-169*i;bool active=i==pg;
     Box(top,x,25,28,28,active?Ink.Accent:i<pg?"#1B3933":Ink.Card,active?Ink.Accent:i<pg?"#285147":"#3B4452",14);
     Txt(top,i<pg?"✓":(i+1).ToString(),x,28,28,23,14,active?Ink.Dark:i<pg?Ink.Accent:Ink.Dim,true,false,true);
     Txt(top,Steps[i],x-106,27,96,27,14,active?Ink.Ink1:Ink.Sub,active);
     if(i<2)Rule(top,x-135,39,23);
   }
   Rule(top,0,77,W);
 }
 void Devices(){
   try{mics=Mic.List();}catch{mics=new List<Mic>();}
   if(!mics.Any(m=>m.Id==device)){linked=null;device=mics.Count>0?mics[0].Id:"";}
 }
 void Home(){
   StopCapture();reading.Clear();Header(0);
   Txt(body,"كيف تبي صوتك؟",460,20,618,59,34,Ink.Ink1,true);
   Txt(body,"نضبط المعادل والبوابة والضغط حسب كلامك وضجيج المكان.",381,80,697,34,17,Ink.Sub);
   TargetButton(false);
   Box(body,42,126,371,323);
   var toneColor=Ink.Accents[tone];
   Txt(body,"منحنى النبرة",195,146,194,34,18,Ink.Ink1,true);
   Txt(body,"EQ   /   dB",65,151,113,24,12,Ink.Sub,true,false);
   Put(body,new Plot{Values=Tone.All[tone].Gains,Color=toneColor},61,193,330,153);
   Rule(body,66,365,323);
   Txt(body,"بعد الاختبار تقدر تعدّل كل قسم وتسمع الفرق.",59,384,329,49,15,Ink.Sub,false,true,true);
   for(int i=0;i<6;i++){
     int pick=i;double x=765-(i%2)*331,y=126+(i/2)*112;
     bool on=i==tone;string color=Ink.Accents[i];
     var b=Btn(body,"",x,y,313,99,()=>{tone=pick;Home();});
     AutomationProperties.SetName(b,Tone.All[i].Name);
     b.Background=Ink.B(on?"#20312F":Ink.Card);b.BorderBrush=Ink.B(on?Ink.Accent:Ink.Edge);
     b.BorderThickness=new Thickness(on?1.5:1);
     var tile=new Canvas{Width=309,Height=94,FlowDirection=FlowDirection.LeftToRight};
     b.Padding=new Thickness(0);b.FlowDirection=FlowDirection.LeftToRight;b.Content=tile;
     Box(tile,240,22,50,50,"#19"+color.Substring(1),"#10"+color.Substring(1),13);
     Put(tile,new Plot{Values=Tone.All[i].Gains,Color=color,Mini=true},250,26,31,41);
     Txt(tile,Tone.All[i].Name,29,16,195,34,19,on?Ink.Accent:Ink.Ink1,true);
     Txt(tile,Tone.All[i].Sub,5,52,219,34,13.5,Ink.Sub);
     if(on)Txt(tile,"✓",11,14,25,30,17,Ink.Accent,true,false,true);
   }
   Box(body,42,472,1036,133);
   Txt(body,"الميكروفون",844,483,209,32,16,Ink.Ink1,true);

   var mic=Put(body,new ComboBox{ItemsSource=mics},633,521,421,46);
   mic.SelectedIndex=mics.FindIndex(m=>m.Id==device);
   mic.SelectionChanged+=(o,e)=>{if(mic.SelectedItem!=null){device=((Mic)mic.SelectedItem).Id;linked=null;LabelMixer();}};
   AutomationProperties.SetName(mic,"الميكروفون");
   if(mics.Count==0)Txt(body,"لم نجد مدخل صوت متصلًا",666,531,329,26,15,Ink.Red);
   Ico(body,"\uE72C","تحديث قائمة الميكروفونات",575,526,44,()=>{Devices();Home();});
   CheckBoxAt(body,"الكيبورد",keyboard,456,481,92,v=>{keyboard=v;UpdateTime();});
   CheckBoxAt(body,"من بعيد",far,360,481,85,v=>{far=v;UpdateTime();});
   CheckBoxAt(body,"هادئ وقوي",rangeTest,228,481,114,v=>{rangeTest=v;UpdateTime();}).ToolTip="مرحلتان إضافيتان لضبط البوابة والضغط";
   CheckBoxAt(body,"مقارنة صوتية",keep,69,481,139,v=>keep=v).ToolTip="احتفظ بالكلام مؤقتًا لسماع الفرق قبل وبعد";
   var start=Btn(body,"ابدأ الاختبار",304,521,244,46,Begin,true);start.IsEnabled=mics.Count>0;
   Btn(body,"ضبط يدوي دون اختبار",66,521,222,46,Manual);
   duration=Txt(body,"",310,570,235,23,12.5,Ink.Sub,false,true,true);UpdateTime();
   Txt(body,"اختر مدخلًا بلا فلاتر إن أمكن وأوقف الموسيقى وقت الاختبار.",583,570,470,22,12.5,Ink.Sub);
   Txt(body,"التحليل على جهازك. المقارنة الاختيارية تحتفظ بالكلام مؤقتًا في الذاكرة فقط.",228,629,850,32,14,Ink.Dim);
   Txt(body,"NABRA   /   1.3",43,631,143,24,12,Ink.Dim,true,false);
 }
 TextBlock duration;
 int[] TestPlan(){return Enumerable.Range(0,Tests.Length).Where(i=>(i!=1||keyboard)&&(i!=3||far)&&(i<4||rangeTest)).ToArray();}
 void UpdateTime(){duration.Text=TestPlan().Sum(i=>Capture.Seconds[i]+Capture.Prep[i])+" ثانية تقريبًا";}
 void Manual(){reading.Clear();NewMix();}
 void Dismiss(){
   StopLive();
   if(overlay!=null){root.Children.Remove(overlay);overlay=null;}
   top.IsEnabled=body.IsEnabled=true;
 }
 Canvas Dialog(string title,int height){
   Dismiss();top.IsEnabled=body.IsEnabled=false;
   overlay=Put(root,new Canvas{Background=Ink.B("#C606080D")},0,0,W,H);
   var a=Put(overlay,new Canvas(),(W-630)/2,(H-height)/2,630,height);
   Box(a,0,0,630,height,Ink.Card,"#444D5D",20);
   Txt(a,title,85,22,512,48,25,Ink.Ink1,true);
   Ico(a,"\uE8BB","رجوع",20,23,40,Dismiss);Rule(a,30,79,568);
   return a;
 }
 void Help(){
   if(running!=null)return;
   var a=Dialog("استخدام نبرة",501);
   string[] titles={"قبل القياس","أثناء الاختبار","المقارنة والخصوصية","تطبيق الضبط"};
   string[] desc={
     "اختر مدخلًا مباشرًا بلا بوابة أو ضغط أو معادل إن أمكن. إذا مرّ الصوت بفلاتر سابقة، فالبرنامج يقيس أثرها أيضًا. أوقف الموسيقى.",
     "اترك المكيف كالمعتاد. اقرأ الجملة من المسافتين، ثم بهدوء وبحماس بنفس المسافة. يحدّد الفرق بينهما مقدار الضغط.",
     "المقارنة اختيارية. نحتفظ بمقاطع الكلام في الذاكرة فقط ونمسحها عند العودة للبداية أو إغلاق البرنامج. استخدم سماعات عند الاستماع.",
     "اضغط اسم المكسر لخيارات الربط. تأكّد من المدخل والقناة ثم اختر «تطبيق على المكسر». يمكنك التراجع خلال الجلسة."};
   for(int i=0;i<4;i++){
     Txt(a,titles[i],26,93+84*i,570,28,17,Ink.Accent,true);
     Txt(a,desc[i],32,122+84*i,564,56,14.3,Ink.Ink1);
   }
   Btn(a,"تم",28,442,140,40,Dismiss,true);
 }
 void Info(string title,string desc){
   var a=Dialog(title,285);Txt(a,desc,32,103,565,105,16,Ink.Ink1);
   Btn(a,"رجوع",30,224,138,41,Dismiss,true);
 }
}
}
