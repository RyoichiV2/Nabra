using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Threading;
using System.Xml;

namespace Nabra {
partial class Studio {
 MixerLink pending;
 Recall previous;
 Button undoMix;
 static bool AirChanged(Destination a,Destination b){return a.Unit!=null&&!a.Unit.Same(b.Unit);}
 void UndoLink(){
   if(previous==null||pending!=null)return;
   ApplyMixer(true);
 }
 void ApplyMixer(bool undo,bool confirmed=false){
   if(pending!=null||running!=null)return;
   StopSound();
   var action=new MixerLink();
   var restore=undo?previous:null;
   if(undo&&restore==null)return;
   action.Target=undo?restore.Target:SelectedMixer;
   if(action.Target==null||!action.Target.Direct){DeviceOptions();return;}
   if(undo&&!confirmed&&(action.Target.Caption!=SelectedMixer.Caption||action.Target.EndpointId!=device||(AirChanged(action.Target,SelectedMixer)))){
     var prompt=Dialog("تأكيد وجهة التراجع",290);
     Txt(prompt,"آخر تطبيق كان على وجهة مختلفة عن الوجهة الحالية. سيسترجع نبرة إعدادات الوجهة التالية فقط.",33,100,563,65,16);
     Txt(prompt,action.Target.Caption+(action.Target.Unit==null?"":"  ·  "+action.Target.Unit.Address),33,170,563,34,18,Ink.Accent,true,false,true);
     Btn(prompt,"استعادة الضبط",322,224,274,43,()=>ApplyMixer(true,true),true);Btn(prompt,"إلغاء",33,224,270,43,Dismiss);return;
   }
   bool air=action.Target.Kind==Family.Air;
   var bands=gains==null?new int[6]:(int[])gains.Clone();
   var effects=chain==null?new Dynamics():chain.Duplicate();
   var a=Dialog(undo?"استعادة ضبط المايك":"تطبيق على المكسر",294);
   foreach(var element in a.Children)if(element is Button)((Button)element).Visibility=Visibility.Hidden;
   var status=Txt(a,"جارٍ الاتصال بتطبيق المكسر…",32,108,566,59,19,Ink.Accent,true);
   Txt(a,air?"سيتم تعديل القناة المحدّدة فقط. اترك المكسر متصلًا حتى نهاية التحقق.": "تظهر نافذة GoXLR لبضع ثوانٍ. اتركها في المقدمة إلى أن يكتمل التحقق.",32,167,564,75,16,Ink.Sub);
   Put(a,new ProgressBar{IsIndeterminate=true,Foreground=Ink.B(Ink.Accent),Background=Ink.B(Ink.Bg),BorderThickness=new Thickness(0)},33,250,562,5);
   pending=action;
   action.Report=message=>Dispatcher.BeginInvoke(new Action(()=>{if(pending==action)status.Text=message;}));
   ThreadPool.QueueUserWorkItem(unused=>{
     string error=null;Recall result=null;
     try{result=action.Apply(bands,effects,restore);}
     catch(LinkException e){error=e.Message;}
     catch(InvalidDataException e){error=e.Message;}
     catch(XmlException){error="تعذّرت قراءة بيانات GoXLR. تأكد من أن ملف المايك سليم ومحفوظ.";}
     catch(UnauthorizedAccessException){error="تحقّق من إمكانية الكتابة في مجلد ملفات المايك.";}
     catch(IOException){error="تعذّر الوصول إلى ملفات GoXLR. انتظر انتهاء الحفظ وجرّب مجددًا.";}
     catch(Exception){error=air?"تعذّر الاتصال بالمكسر. راجع عنوان الشبكة والقناة.":"افتح GoXLR App بالصلاحيات العادية على تبويب MIC وتأكد من اتصال المكسر.";}
     if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(new Action(()=>{
       pending=null;
       if(!IsVisible)return;
       Activate();
       if(result!=null){
         previous=undo?null:result;
         if(undoMix!=null){
           undoMix.Visibility=previous!=null?Visibility.Visible:Visibility.Hidden;
           if(previous!=null)undoMix.ToolTip="تراجع عن التطبيق على "+previous.Target.Caption;
         }
         LinkSuccess(result,undo,effects);
       }else{
         var card=Dialog(action.Requested?"لم نتأكد من التفعيل":"توقّف التطبيق",349);
         Txt(card,error,32,97,564,93,16,Ink.Ink1);
         string hint=air?"الوجهة  •  "+action.Target.Caption:action.Requested?"راجع اسم الملف المحدّد بعلامة ✓ في GoXLR قبل المحاولة مجددًا.":action.Created==null?"تقدر تستخدم «حفظ وتصدير» للاحتفاظ بالنتيجة.":"النسخة موجودة في قائمة المايك. لم يطلب نبرة تحميلها.";
         Txt(card,hint,33,191,563,61,14.5,Ink.Sub);
         if(action.Created!=null)Txt(card,Path.GetFileNameWithoutExtension(action.Created),32,246,564,29,15,Ink.Accent,true,false).TextAlignment=TextAlignment.Right;
         Btn(card,"رجوع",31,284,143,43,Dismiss,true);
       }
     }));
   });
 }
 void LinkSuccess(Recall result,bool undo,Dynamics effects){
   var a=Dialog(undo?"رجعنا للضبط السابق":"تم التطبيق على المكسر",343);
   bool air=result.Air!=null;
   string name=air?result.Target.Caption+"     ·     "+result.Target.Unit.Address:Path.GetFileNameWithoutExtension(result.After.Source);
   string sections="EQ"+(effects.GateOn?"   +   Gate":"")+(effects.CompOn?"   +   Compressor":"");
   Txt(a,air?"تطابقت القيم مع قراءة المكسر بعد التعديل.":undo?"أكّد GoXLR تحميل إعداداتك السابقة.":"أكّد GoXLR تحميل ملف المايك الجديد.",32,96,564,42,17,Ink.Ink1,true);
   Box(a,32,146,566,56,Ink.Bg,Ink.Edge,10);
   var label=Txt(a,name,49,159,530,34,18,Ink.Accent,true,false,true);
   label.TextWrapping=TextWrapping.NoWrap;label.TextTrimming=TextTrimming.CharacterEllipsis;label.ToolTip=name;
   if(!undo){
     Txt(a,sections,33,213,563,34,15,Ink.Sub,true,false,true);
     Btn(a,"تراجع عن التطبيق",200,272,205,46,UndoLink);
   }else Txt(a,air?"تمت استعادة قيم القناة السابقة.":"بقيت نسخة نبرة في قائمة ملفات المايك.",33,214,563,36,15,Ink.Sub,false,true,true);
   Btn(a,"تم",32,272,152,46,Dismiss,true);
 }
}
}
