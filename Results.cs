using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Automation;
using System.Linq;
using System.Text;
using Microsoft.Win32;
using System.Media;
using System.Xml;
namespace Nabra {
partial class Studio {
 TextBlock[] readout;
 Slider[] sliders;
 Plot eq;
 SoundPlayer player;
 MemoryStream buffer;
 Button lastPlayback;
 DispatcherTimer playtime;
 string lastName;
 int sampleIndex=2;
 TextBlock manualFlag;
 Button playDry,playWet;
 void Results(){
   if(chain==null){originalChain=Dynamics.Fit(reading);chain=originalChain.Duplicate();}
   Header(2);TargetButton(true);
   Txt(body,reading.Measured?"ضبط صوتك":"الضبط اليدوي",665,12,412,55,31,Ink.Ink1,true);
   manualFlag=Txt(body,"",449,69,627,30,15,Ink.Sub);
   Flag();
   Btn(body,"العودة للبداية",42,32,144,44,Home);
   Btn(body,"استعادة هذا القسم",201,32,158,44,()=>{if(page==0)gains=reading.Recommend(tone);else chain.Restore(originalChain,page);Results();});
   var change=Put(body,new ComboBox{ItemsSource=Tone.All,SelectedIndex=tone,FlowDirection=FlowDirection.RightToLeft},388,32,248,44);
   AutomationProperties.SetName(change,"تغيير النبرة");
   change.SelectionChanged+=(s,e)=>{if(change.SelectedIndex<0||change.SelectedIndex==tone)return;tone=change.SelectedIndex;gains=reading.Recommend(tone);Results();};
   Box(body,384,111,694,465);
   var c=Ink.Accents[tone];
   MixTabs();
   if(page==0){
   eq=Put(body,new Plot{Color=c,Values=gains,Thin=true},410,175,637,143);
   Rule(body,411,332,637);
   readout=new TextBlock[6];sliders=new Slider[6];
   for(int i=0;i<6;i++){
     int j=i;double x=410+107*i;
     Txt(body,Tone.Labels[i].Contains("k")?Tone.Labels[i].Replace("k"," kHz"):Tone.Labels[i]+" Hz",x,345,102,25,14,Ink.Ink1,true,false,true);
     Txt(body,Tone.Terms[i],x,368,102,25,13,Ink.Sub,false,true,true);
     var slider=Put(body,new Slider{Orientation=Orientation.Vertical,Minimum=-9,Maximum=9,Value=gains[i],TickFrequency=1,IsSnapToTickEnabled=true,SmallChange=1,LargeChange=1,IsMoveToPointEnabled=true,Foreground=Ink.B(c)},x+26,398,50,111);
     AutomationProperties.SetName(slider,Tone.Terms[i]+" "+Tone.Hz[i]+" Hz");
     readout[i]=Txt(body,Tone.Signed(gains[i])+" dB",x,523,102,31,15,c,true,false,true);
     sliders[i]=slider;
     slider.ValueChanged+=(s,e)=>{StopSound();gains[j]=(int)Math.Round(slider.Value);readout[j].Text=Tone.Signed(gains[j])+" dB";eq.InvalidateVisual();Flag();};
     slider.MouseDoubleClick+=(s,e)=>{slider.Value=0;e.Handled=true;};
   }
   }else DynamicEdit();
   Box(body,42,111,321,465);
   if(page!=0)DynamicSide();else{
   if(reading.Measured){
     Txt(body,"نتيجة الاختبار",104,128,237,35,19,Ink.Ink1,true);
     Txt(body,"dBFS",65,136,86,23,13,Ink.Sub,true,false);
     for(int i=0;i<Tests.Length;i++){
       double y=171+31*i;
       Txt(body,Tests[i],129,y,209,31,15,Ink.Sub);
       Txt(body,reading.Value(i),65,y,97,31,16,reading.Good(i)&&i>=2?Ink.Accent:Ink.Ink1,true,false);
     }
     Rule(body,64,361,275);
     Txt(body,"ملاحظة القياس",65,374,273,30,16,Ink.Accent,true);
     Txt(body,reading.Hint(),62,410,276,86,14,Ink.Ink1);
     Btn(body,"تفاصيل القياس",64,510,276,43,Details);
   }else{
     Txt(body,"دليل الترددات",70,130,268,33,19,Ink.Ink1,true);
     string[] notes={"خفّف الدوي واهتزاز المكتب","أضف عمقًا ودفئًا للنبرة","قلّل الإحساس بالصوت المكتوم","أبرز مخارج الحروف","ارفع وضوح التفاصيل","خفّف حدّة السين والشين"};
     for(int i=0;i<6;i++){
       int y=182+52*i;
       Txt(body,Tone.Labels[i],64,y,60,28,15,c,true,false);
       Txt(body,notes[i],118,y,220,45,14,Ink.Sub);
     }
     Btn(body,"ضبط حسب قياس المايك",64,510,276,43,Home);
   }
   }
   Btn(body,"حفظ وتصدير",42,598,117,51,SaveOptions);
   var mixer=SelectedMixer;
   Btn(body,mixer.Direct?"تطبيق على المكسر":"خيارات المكسر",170,598,193,51,()=>{if(mixer.Direct)ApplyMixer(false);else DeviceOptions();},true).ToolTip=mixer.Direct?"تطبيق المعادل والأقسام المضمّنة على "+mixer.Caption:"ربط جهاز مدعوم أو تصدير القيم";
   if(reading.Measured&&reading.M.Skip(2).Any(m=>m!=null&&m.Clip!=null)){
     playWet=Btn(body,"◀   بعد",384,598,120,51,()=>Play(true));
     playDry=Btn(body,"◀   قبل",516,598,120,51,()=>Play(false));
     var available=Enumerable.Range(2,reading.M.Length-2).Where(i=>reading.Good(i)&&reading.M[i].Clip!=null).ToArray();
     if(!available.Contains(sampleIndex))sampleIndex=available[0];
     var clips=Put(body,new ComboBox{ItemsSource=available.Select(i=>Tests[i]).ToArray(),SelectedIndex=Array.IndexOf(available,sampleIndex),FlowDirection=FlowDirection.RightToLeft},650,601,186,45);
     clips.SelectionChanged+=(s,e)=>{if(clips.SelectedIndex>=0){StopSound();sampleIndex=available[clips.SelectedIndex];}};
     Txt(body,"استمع للأقسام المفعّلة",851,609,225,36,16,Ink.Sub,true);
   }else{
     Txt(body,reading.Measured?"للاستماع قبل وبعد، فعّل المقارنة الصوتية قبل بدء اختبار جديد." : page==0?"انقر مرتين لتصفير تردد واحد. اختر البوابة أو الضغط لتعديلهما.":"فعّل القسم لتضمين قيمه عند المعاينة أو التطبيق أو التصدير.",386,610,689,39,15,Ink.Sub);
   }
 }
 void Flag(){
   if(page!=0){manualFlag.Text=!chain.Matches(originalChain,page)?"تعديل يدوي على هذا القسم":!reading.Measured?"إعداد مبدئي دون قياس":(page==1&&chain.Conflict||page==2&&chain.Clipped)?"نوصي بإعادة القياس قبل التفعيل":(page==1&&chain.Conservative)?"تقدير تحفظي من الكلام المتاح":"اقتراح حسب اختبار صوتك";return;}
   manualFlag.Text=gains.SequenceEqual(reading.Recommend(tone))?(reading.Measured?"اقتراح حسب القياس والنبرة المختارة":"اقتراح مبدئي دون تشغيل الميكروفون"):"تعديل يدوي على النبرة المختارة";
 }
 void Details(){
   StopSound();
   var a=Dialog("قراءة الاختبار",520);
   Txt(a,reading.Hint(),35,95,558,65,16);
   Txt(a,"التغيير المقترح عن النبرة الأصلية",35,168,558,32,16,Ink.Ink1,true);
   var suggested=reading.Recommend(tone);
   for(int i=0;i<6;i++){
     double x=31+96*i;int delta=suggested[i]-Tone.All[tone].Gains[i];
     Box(a,x,210,86,68,Ink.Bg,Ink.Edge,8);
     Txt(a,Tone.Labels[i],x,214,86,24,14,Ink.Sub,false,false,true);
     Txt(a,Tone.Signed(delta)+" dB",x,242,86,27,15,delta==0?Ink.Dim:Ink.Accents[tone],true,false,true);
   }
   Txt(a,chain.GateNote(),35,300,558,56,16,Ink.Accent,true);
   Txt(a,"الأرقام هي ذروة الإشارة بعد المعالجة الموجودة على المدخل. بوابة الصوت تفيد وقت السكوت، وقد تبقى أصوات الخلفية مسموعة مع الكلام. المعادل يغيّر النبرة فقط.",35,365,558,88,15,Ink.Sub);
   Btn(a,"رجوع",30,459,152,40,Dismiss,true);
 }
 void StopSound(){
   if(playtime!=null){playtime.Stop();playtime=null;}
   if(player!=null){try{player.Stop();player.Dispose();}catch{}player=null;}
   if(buffer!=null){Array.Clear(buffer.GetBuffer(),0,(int)buffer.Length);buffer.Dispose();buffer=null;}
   if(lastPlayback!=null){lastPlayback.Content=lastName;lastPlayback=null;}
 }
 void Play(bool wet){
   Button b=wet?playWet:playDry;
   bool stop=lastPlayback==b;StopSound();if(stop)return;
   var m=reading.M[sampleIndex];
   if(m==null||m.Clip==null||m.Size<1)return;
   try{
     buffer=Filter.Wav(m,gains,wet,chain);player=new SoundPlayer(buffer);player.Load();player.Play();
     lastPlayback=b;lastName=(string)b.Content;b.Content="■   إيقاف";
     playtime=new DispatcherTimer{Interval=TimeSpan.FromSeconds(m.Size/(double)m.Rate+.12)};
     playtime.Tick+=(s,e)=>StopSound();playtime.Start();
   }catch{StopSound();Info("تعذّر الاستماع","تأكد من توصيل السماعات واختيار مخرج صوت متاح في ويندوز.");}
 }
 void SaveOptions(){
   StopSound();
   var a=Dialog("حفظ وتصدير",476);
   Txt(a,"احفظ إعدادات الصوت أو انسخها بدون أي مقطع صوتي.",32,99,566,46,16);
   Btn(a,"حفظ صورة",417,146,179,48,SavePicture,true);
   Btn(a,"حفظ ملف نصّي",225,146,178,48,SaveText);
   Btn(a,"نسخ الإعدادات",33,146,178,48,CopyReport);
   Rule(a,32,219,562);
   var dest=SelectedMixer;
   if(!dest.Go){
     Txt(a,dest.Kind==Family.Air?"قناة الشبكة":"مشاركة القيم",32,246,562,33,18,Ink.Accent,true);
     Txt(a,dest.Kind==Family.Air?"التطبيق المباشر يقرّب منحنى المعادل إلى أربعة نطاقات ويستخدم أقرب نسبة ضغط متاحة. تعرض الصورة والنص إعدادات نبرة الأساسية.":"التطبيق المباشر يحتاج مكسرًا مدعومًا. تقدر تحفظ قيمك أو تنسخها وتدخلها في برنامج جهازك.",32,300,562,90,16,Ink.Sub);
     Btn(a,"رجوع",32,397,160,49,Dismiss);return;
   }
   Txt(a,dest.Title,300,232,294,30,18,Ink.Accent,true,false).TextAlignment=TextAlignment.Right;
   Txt(a,"EQ"+(chain.GateOn?"    +    Gate":"")+(chain.CompOn?"    +    Compressor":""),33,233,322,34,16,Ink.Accent,true,false);
   Txt(a,"نحدّث الأقسام الموضحة أعلاه في نسخة جديدة من ملفك. نترك نوع المدخل وكسب المايك والأقسام المستثناة كما هي. للتفعيل المباشر استخدم «تطبيق على المكسر» من صفحة الضبط.",32,280,562,92,16,Ink.Sub);
   Btn(a,"إنشاء نسخة من ملف المايك",32,397,563,49,()=>SaveMini(false));
 }
 void CopyReport(){
   try{Clipboard.SetText(Export.Report(reading,gains,tone,chain));Info("تم النسخ","تقدر الآن تلصق القيم في رسالة أو مستند.");}
   catch{Info("تعذّر النسخ","الحافظة مشغولة. جرّب حفظ الإعدادات كملف نصّي.");}
 }
 void SaveText(){
   var d=new SaveFileDialog{FileName="Nabra - "+Tone.All[tone].Code+".txt",Filter="Text (*.txt)|*.txt",DefaultExt=".txt",Title="حفظ إعدادات نبرة",OverwritePrompt=true};
   if(d.ShowDialog(this)!=true)return;
   try{File.WriteAllText(d.FileName,Export.Report(reading,gains,tone,chain),new UTF8Encoding(true));Info("تم حفظ الإعدادات","حفظنا الأرقام والملاحظات فقط في ملف نصّي، بدون أي مقطع صوتي.");}
   catch{Info("تعذّر الحفظ","اختر مجلدًا يمكنك الكتابة فيه ثم حاول مرة أخرى.");}
 }
 void PrepareMini(){
   var a=Dialog("معايرة "+SelectedMixer.Title,439);
   Txt(a,"إذا كانت البوابة والضغط شغّالين، فقد يختفي صوت الغرفة ويقل الفرق بين الكلام الهادئ والقوي قبل ما يوصل للبرنامج.",34,99,562,72,16);
   Txt(a,"اختياري • نسخة مؤقتة للقياس",34,178,562,37,17,Ink.Accent,true);
   Txt(a,"اختر ملف المايك الخاص بك. نحفظ نسخة محايدة للمعادل والبوابة والضغط مع نفس نوع المدخل وكسبه. فعّلها من صفحة MIC قبل الاختبار، ثم ارجع لملفك أو للنسخة النهائية.",34,219,562,94,15);
   Txt(a,"استخدمها خارج المكالمات والبث، لأن أصوات الغرفة قد تمرّ.",34,310,562,38,15,Ink.Warm,true);
   Btn(a,"إنشاء نسخة المعايرة",288,364,308,49,()=>SaveMini(true),true);
   Btn(a,"رجوع",33,364,239,49,Dismiss);
 }
 void SaveMini(bool calibration){
   string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"GoXLR","MicProfiles");
   var o=new OpenFileDialog{Title="اختر ملف الميكروفون الأساسي",Filter="GoXLR (*.goxlrMicProfile)|*.goxlrMicProfile",Multiselect=false};
   if(Directory.Exists(folder))o.InitialDirectory=folder;
   if(o.ShowDialog(this)!=true)return;
   try{
     var xml=calibration?Export.Calibration(o.FileName,SelectedMixer.Kind):Export.Profile(o.FileName,gains,chain,SelectedMixer.Kind);
     string dir=Path.GetDirectoryName(o.FileName);string stem="Nabra - "+(calibration?"Calibration":Tone.All[tone].Code);
     string name=stem+".goxlrMicProfile";int n=2;
     while(File.Exists(Path.Combine(dir,name)))name=stem+" "+n++ +".goxlrMicProfile";
     var d=new SaveFileDialog{Title="احفظ باسم جديد",InitialDirectory=dir,FileName=name,Filter=o.Filter,DefaultExt=".goxlrMicProfile",OverwritePrompt=true};
     if(d.ShowDialog(this)!=true)return;
     if(!String.Equals(Path.GetExtension(d.FileName),".goxlrMicProfile",StringComparison.OrdinalIgnoreCase)||File.Exists(d.FileName)){
       Info("اختر اسمًا جديدًا","نبرة لا يكتب فوق ملفات المايك الموجودة. استخدم اسمًا جديدًا وامتداد goxlrMicProfile.");return;}
     using(var stream=File.Open(d.FileName,FileMode.CreateNew,FileAccess.Write,FileShare.None))
     using(var wr=XmlWriter.Create(stream,new XmlWriterSettings{Encoding=new UTF8Encoding(false),Indent=false}))xml.Save(wr);
     if(calibration)Info("نسخة المعايرة جاهزة","فعّل النسخة من تبويب MIC في GoXLR ثم ابدأ الاختبار خارج البث. عند تصدير الضبط النهائي اختر ملفك الأصلي كمرجع. لم نغيّر الإعداد النشط.");
     else Info("تم إنشاء ملف المايك","إذا حفظته في مجلد ملفات المايك، افتح تبويب MIC في تطبيق GoXLR وانقر مرتين على اسم النسخة الجديدة. لم نغيّر الإعداد النشط.");
   }catch(InvalidDataException ex){Info("ملف غير متوافق",ex.Message);}
    catch(XmlException){Info("تعذّرت قراءة الملف","اختر ملف ميكروفون سليمًا لجهاز GoXLR.");}
    catch{Info("تعذر إنشاء النسخة","تحقق من اسم الملف ومجلد الحفظ وجرّب مرة أخرى.");}
 }
}
}
