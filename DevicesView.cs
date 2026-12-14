using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;

namespace Nabra {
partial class Studio {
 Destination linked;
 bool onResults;
 Button targetButton;
 Mic ActiveMic {get{return mics.FirstOrDefault(m=>m.Id==device);}}
 Destination SelectedMixer {
   get{return linked!=null&&linked.EndpointId==device&&ActiveMic!=null?linked:Destination.Detect(ActiveMic);}
 }
 static string ShortLabel(string s,int n){return String.IsNullOrEmpty(s)?"—":s.Length<=n?s:s.Substring(0,n-1)+"…";}
 void LabelMixer(){
   if(targetButton==null)return;
   var d=SelectedMixer;
   string label=d.Direct?(d.Kind==Family.Mini?"تطبيق مباشر":"ربط تجريبي"):ActiveMic==null?"خيارات المكسر":"خيارات الصوت";
   string caption=label+"    ·    \u200e"+ShortLabel(d.Caption,23)+"\u200e";
   targetButton.Content=caption;targetButton.Foreground=Ink.B(d.Direct?Ink.Accent:Ink.Sub);
   targetButton.ToolTip=d.Caption+"\nخيارات المكسر وربط قناة شبكة";
   AutomationProperties.SetName(targetButton,"خيارات المكسر "+d.Caption);
 }
 void TargetButton(bool results){
   onResults=results;
   targetButton=results?Btn(body,"",42,78,321,31,()=>DeviceOptions(),false,true):Btn(body,"",42,37,331,51,()=>DeviceOptions());
   targetButton.FontSize=results?13:14;LabelMixer();
 }
 void RefreshTarget(){
   Dismiss();if(onResults)Results();else Home();
 }
 void DeviceOptions(){
   StopSound();var d=SelectedMixer;var mic=ActiveMic;
   var a=Dialog("المكسر والمدخل",504);
   Txt(a,"مدخل القياس في ويندوز",32,93,564,28,14,Ink.Sub);
   var source=Txt(a,mic==null?"—":mic.Name,32,122,564,36,17,Ink.Ink1,true,false);
   source.TextAlignment=TextAlignment.Right;source.TextWrapping=TextWrapping.NoWrap;source.TextTrimming=TextTrimming.CharacterEllipsis;
   Box(a,32,169,566,107,Ink.Bg,Ink.Edge,12);
   Txt(a,d.Direct?(d.Kind==Family.Mini?"تطبيق مباشر":"تطبيق مباشر تجريبي"):"لا يتوفر تحكم مباشر",318,183,258,31,16,d.Direct?Ink.Accent:Ink.Warm,true);
   var title=Txt(a,d.Caption,50,183,263,30,16,Ink.Ink1,true,false);
   title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;
   string hint=d.Go?"تعرّفنا على الجهاز من هوية USB. شغّل GoXLR App واحفظ تعديلاتك قبل التطبيق.":d.Unit!=null?
     "القناة المختارة على "+d.Unit.Address+" مستقلة عن مدخل ويندوز. تأكد أنها قناة مايكك.":
     "تقدر تختبر صوتك وتصدّر القيم. بعد القياس تتوفر معالجة في ويندوز إذا كان VB-CABLE مثبتًا.";
   Txt(a,hint,49,215,530,56,14.5,Ink.Sub);
   string bands=d.Kind==Family.Full?"نحوّل منحنى النبرة إلى ١٠ ترددات. البوابة والضغط حسب التضمين.":d.Kind==Family.Air?
     "تقريب المعادل إلى ٤ نطاقات. نقرّب النسبة والتعويض للقيم المتاحة ونحافظ على وضع البوابة. استخدم قناة منفردة في وضع Gate.":d.Kind==Family.Mini?
     "نستخدم ترددات المعادل الستة ونحافظ على نوع المدخل وكسب المايك. يمكنك تجهيز ملف محايد اختياري قبل القياس.":"يدعم الربط الشبكي مكسرات Behringer X AIR وMidas MR على الشبكة المحلية. لا يتم إرسال صوتك.";
   Txt(a,bands,32,293,564,76,15,Ink.Ink1);
   var net=Btn(a,d.Unit==null?"ربط مكسر شبكة":"تغيير مكسر الشبكة",323,370,274,46,AirDialog,!d.Direct);
   net.IsEnabled=mic!=null;
   if(d.Unit!=null)Btn(a,"إلغاء ربط الشبكة",32,370,275,46,()=>{linked=null;RefreshTarget();});
   else if(d.Go)Btn(a,"تجهيز قياس "+d.Title,32,370,275,46,PrepareMini);
   else if(onResults)Btn(a,"معالجة عبر VB-CABLE",32,370,275,46,CableOptions);
   else Btn(a,"تحديث المداخل",32,370,275,46,()=>{Devices();Home();});
   Btn(a,"رجوع",32,438,148,42,Dismiss,d.Direct);
 }
 void AirDialog(){
   var a=Dialog("ربط مكسر شبكة",550);
   Txt(a,"ابحث في الشبكة المحلية عن X AIR أو M AIR، أو اكتب عنوان المكسر. نطلب هوية الجهاز فقط عند البحث. ما نرسل صوتك.",34,94,562,58,15,Ink.Sub);
   Txt(a,"عنوان المكسر اختياري",34,153,562,30,15,Ink.Ink1,true);
   var ip=Put(a,new TextBox{Text=linked==null?"":linked.Unit.Address.ToString(),MaxLength=15,FontSize=16,Background=Ink.B(Ink.Bg),BorderBrush=Ink.B(Ink.Edge),Foreground=Ink.B(Ink.Ink1),Padding=new Thickness(13,9,5,4),CaretBrush=Ink.B(Ink.Accent)},205,188,391,45);
   AutomationProperties.SetName(ip,"عنوان IP اختياري");
   var units=Put(a,new ComboBox(),205,289,391,45);
   var channels=Put(a,new ComboBox(),33,289,155,45);
   AutomationProperties.SetName(units,"المكسر المكتشف");AutomationProperties.SetName(channels,"قناة المايك");
   Txt(a,"المكسر المكتشف",205,253,391,29,15,Ink.Ink1,true);
   Txt(a,"قناة المايك",33,253,155,29,15,Ink.Ink1,true);
   var note=Txt(a,"اختر قناة المايك المنفردة يدويًا. الربط لا يغيّر إعدادات المكسر.",33,355,563,71,15,Ink.Sub);
   Txt(a,"تحقق من رقم القناة قبل التطبيق واستخدم شبكة تثق بها.",33,419,563,33,14,Ink.Warm);
   var confirm=Btn(a,"ربط القناة",310,474,286,48,()=>{
     if(units.SelectedItem==null||channels.SelectedIndex<0||ActiveMic==null)return;
     linked=Destination.Network(ActiveMic,(AirUnit)units.SelectedItem,channels.SelectedIndex+1);
     RefreshTarget();
   },true);
   confirm.IsEnabled=units.IsEnabled=channels.IsEnabled=false;
   channels.SelectionChanged+=(s,e)=>confirm.IsEnabled=units.SelectedItem!=null&&channels.SelectedIndex>=0;
   units.SelectionChanged+=(s,e)=>{
     var u=units.SelectedItem as AirUnit;channels.SelectedIndex=-1;
     channels.ItemsSource=u==null?null:Enumerable.Range(1,u.Limit).Select(n=>"CH   "+n.ToString("00")).ToArray();
     channels.IsEnabled=u!=null;
   };
   ip.TextChanged+=(s,e)=>{units.ItemsSource=null;units.IsEnabled=confirm.IsEnabled=false;};
   Button search=null;
   search=Btn(a,"بحث محلي",33,188,155,45,()=>{
     search.IsEnabled=ip.IsEnabled=units.IsEnabled=confirm.IsEnabled=false;units.ItemsSource=null;
     note.Text="جارٍ طلب هوية المكسر…";string addr=ip.Text.Trim();var current=overlay;
     ThreadPool.QueueUserWorkItem(o=>{
       var found=new List<AirUnit>();string error=null;
       try{found=AirWire.Discover(addr);}catch(LinkException ex){error=ex.Message;}catch{error="لم نتمكن من قراءة ردود الشبكة المحلية.";}
       if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(new Action(()=>{
         if(current!=overlay)return;
         search.IsEnabled=ip.IsEnabled=true;units.ItemsSource=found;units.IsEnabled=found.Count>0;
         if(found.Count==1)units.SelectedIndex=0;
         note.Text=error??(found.Count==0?"لم يظهر مكسر مدعوم. تحقق من الاتصال أو اكتب عنوان المكسر المحلي.":"حدّد المكسر واختر القناة المطابقة لمدخل المايك. الربط لا يغيّر الإعدادات.");
       }));
     });
   });
   Btn(a,"رجوع",33,474,257,48,DeviceOptions);
 }
}
}
