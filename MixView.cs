using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using System.Globalization;
using System.Linq;
namespace Nabra {
partial class Studio {
 int page;
 Dynamics originalChain,chain;
 TextBlock dynNote,detailValue;
 Slider[] controls;
 TextBlock[] units;
 Transfer curve;
 string SectionColor{get{return page==1?Ink.Accent:Ink.Accents[2];}}
 void NewMix(){
   page=0;sampleIndex=2;gains=reading.Recommend(tone);
   originalChain=Dynamics.Fit(reading);chain=originalChain.Duplicate();
   Results();
 }
 void MixTabs(){
   string[] labels={"المعادل   EQ","البوابة   Gate","الضغط   Compressor"};
   for(int i=0;i<3;i++){
     int k=i;string color=i==0?Ink.Accents[tone]:i==1?Ink.Accent:Ink.Accents[2];
     bool on=i==0||(i==1?chain.GateOn:chain.CompOn);
     var b=Btn(body,labels[k],844-218*k,124,211,39,()=>{page=k;Results();});
     b.FontSize=14;b.Foreground=Ink.B(page==k?color:on?Ink.Ink1:Ink.Sub);
     b.Background=Ink.B(page==k?"#24"+color.Substring(1):"#141821");
     b.BorderBrush=Ink.B(page==k?color:Ink.Edge);
     b.ToolTip=on?"مضمّن في المعاينة والتطبيق والتصدير":"مستثنى من المعاينة والتطبيق والتصدير";
     Box(body,856-218*k,140,7,7,on?color:"#3B4452",on?color:"#3B4452",4);
   }
 }
 void DynamicEdit(){
   bool gate=page==1;
   string color=SectionColor;
   curve=Put(body,new Transfer{D=chain,Gate=gate,Tint=color},409,175,639,147);
   Rule(body,411,332,637);
   int from=gate?0:4,n=gate?4:5;
   double stride=642.0/n;
   controls=new Slider[9];units=new TextBlock[9];
   for(int i=0;i<n;i++){
     int j=from+i;double x=410+i*stride;
     Txt(body,Dynamics.Names[j],x,345,stride,24,14.5,Ink.Ink1,true,false,true);
     Txt(body,Dynamics.Hints[j],x,369,stride,24,13.5,Ink.Sub,false,true,true);
     var slider=Put(body,new Slider{Orientation=Orientation.Vertical,Minimum=Dynamics.Min[j],Maximum=Dynamics.Max[j],
       Value=chain.V[j],TickFrequency=1,IsSnapToTickEnabled=true,SmallChange=1,LargeChange=1,IsMoveToPointEnabled=true,Foreground=Ink.B(color)},x+stride*.5-25,398,50,111);
     controls[j]=slider;
     AutomationProperties.SetName(slider,Dynamics.Hints[j]+" "+Dynamics.Names[j]);
     units[j]=Txt(body,chain.Unit(j),x,523,stride,29,15.5,color,true,false,true);
     slider.ValueChanged+=(s,e)=>{
       StopSound();chain.V[j]=(int)Math.Round(slider.Value);units[j].Text=chain.Unit(j);
       curve.InvalidateVisual();Flag();UpdateExplanation();
     };
     slider.MouseDoubleClick+=(s,e)=>{slider.Value=originalChain.V[j];e.Handled=true;};
     slider.ToolTip="انقر مرتين لاستعادة القيمة المقترحة";
   }
 }
 void UpdateExplanation(){
   if(dynNote==null||detailValue==null)return;
   dynNote.Text=page==1?chain.GateNote():chain.CompNote();
   detailValue.Text=page==1?chain.Unit(0):chain.Unit(5);
 }
 static string DbLabel(double v){return v< -90?"—":v.ToString("0.0").Replace("-","−")+" dB";}
 void DynamicSide(){
   bool gate=page==1,on=gate?chain.GateOn:chain.CompOn;
   string c=SectionColor;
   Txt(body,gate?"بوابة الصوت":"ضغط الصوت",65,127,273,38,20,Ink.Ink1,true);
   CheckBoxAt(body,"تضمين في المعاينة والتطبيق",on,65,172,273,v=>{
     if(gate)chain.GateOn=v;else chain.CompOn=v;Results();
   });
   Rule(body,64,213,275);
   if(chain.Measured){
     string[] keys=gate?new[]{"ضجيج الغرفة","نقرات الكيبورد","أهدأ كلام","عتبة الفتح"}:new[]{"الكلام الهادئ","الكلام القوي","الفرق بينهما","نسبة الضغط"};
     double[] values=gate?new[]{chain.RoomKnown?chain.Room:-100,chain.Keys,chain.Soft}:new[]{chain.Soft,chain.Strong,chain.Spread};
     for(int i=0;i<4;i++){
       Txt(body,keys[i],155,228+i*34,181,29,14.5,i==3?c:Ink.Sub,i==3);
       var val=Txt(body,i<3?DbLabel(values[i]):"",65,227+i*34,93,29,15,i==3?c:Ink.Ink1,true,false);
       if(i==3)detailValue=val;
     }
   }else{
     Txt(body,gate?"تفتح البوابة عند تجاوز العتبة. رفعها كثيرًا قد يقطع الكلام الهادئ. زمن الإغلاق الأطول يحافظ على نهايات الكلمات.":"يخفّف الضغط من تفاوت علو الكلام. النسبة الأعلى تخفض الأجزاء القوية أكثر. التعويض يرفع الصوت بعد الضغط.",65,229,273,103,15,Ink.Ink1);
     Txt(body,gate?"عتبة الفتح":"نسبة الضغط",155,334,181,29,15,c,true);
     detailValue=Txt(body,"",65,333,93,29,15,c,true,false);
   }
   Rule(body,64,371,275);
   Txt(body,on?"ملاحظة الضبط":"مستثنى من التطبيق",63,383,275,28,15,on?c:Ink.Warm,true);
   dynNote=Txt(body,"",63,416,275,92,14,Ink.Ink1);
   UpdateExplanation();
   Btn(body,gate?"شرح إعدادات البوابة":"شرح إعدادات الضغط",64,511,276,42,DynamicsHelp);
 }
 void DynamicsHelp(){
   StopSound();bool gate=page==1;
   var a=Dialog(gate?"كيف تضبط البوابة؟":"كيف تضبط الضغط؟",529);
   int start=gate?0:4;
   string[] notes=gate?new[]{
     "مستوى الصوت الذي يفتح البوابة. خفّض العتبة إذا ضاعت أول الكلمات أو الكلام البعيد.",
     "مقدار خفض الإشارة تحت العتبة. القيمة الأعلى تعني خفضًا أقوى عند السكوت.",
     "الوقت اللازم لفتح البوابة. زمن قصير يحافظ على الحروف الأولى.",
     "مدة الرجوع إلى الخفض عند السكوت. زِدها إذا تقطّعت نهايات الكلام."
   }:new[]{
     "يبدأ خفض الأجزاء التي تتجاوز العتبة. خفضها يوسّع نطاق الضغط.",
     "تحدد مقدار خفض الجزء الأعلى من العتبة. اختر نسبة أخف إذا فقدت نبرتك حيويتها.",
     "سرعة استجابة الضغط للحروف العالية. الزمن الأقصر يحدّ من النبضات المفاجئة.",
     "سرعة الرجوع للكسب المعتاد. زِد الوقت إذا تغيّر علو الصوت بسرعة مزعجة.",
     "رفع أو خفض الإشارة بعد الضغط. الزيادة الكبيرة قد تعيد الضجيج أو تشوّه الصوت."
   };
   for(int i=0;i<notes.Length;i++){
     double y=94+i*(gate?88:72);
     Txt(a,Dynamics.Names[start+i],40,y,552,23,15,SectionColor,true,false).TextAlignment=TextAlignment.Right;
     Txt(a,notes[i],40,y+24,552,47,15,Ink.Ink1);
   }
   Btn(a,"رجوع",30,468,140,41,Dismiss,true);
 }
}
class Transfer:FrameworkElement{
 public Dynamics D;
 public bool Gate;
 public string Tint;
 static Pen Line(string hex,double k){return new Pen(Ink.B(hex),k){LineJoin=PenLineJoin.Round,StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};}
 void Caption(DrawingContext dc,string s,double x,double y,double align,string color){
   var t=new FormattedText(s,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),s.Length>10?11:12,Ink.B(color),1);
   dc.DrawText(t,new Point(x-t.Width*align,y));
 }
 protected override void OnRender(DrawingContext dc){
   double x0=35,w=ActualWidth-48,y0=24,h=ActualHeight-y0-22;
   if(w<10||h<10)return;
   Func<double,double> X=v=>x0+w*Math.Max(0,Math.Min(1,(v+60)/60));
   Func<double,double> Y=v=>y0+h*Math.Max(0,Math.Min(1,-v/60));
   int threshold=D.V[Gate?0:4];double mark=X(threshold);
   dc.DrawRectangle(Ink.B("#14"+Tint.Substring(1)),null,new Rect(Gate?x0:mark,y0,Gate?mark-x0:x0+w-mark,h));
   for(int db=-60;db<=0;db+=10){
     dc.DrawLine(Line("#303946",1),new Point(X(db),y0),new Point(X(db),y0+h));
     Caption(dc,db.ToString(),X(db),y0+h+4,.5,Ink.Sub);
     if(db%20==0){
       dc.DrawLine(Line("#303946",1),new Point(x0,Y(db)),new Point(x0+w,Y(db)));
       Caption(dc,db.ToString(),x0-9,Y(db)-7,1,Ink.Dim);
     }
   }
   var dash=Line("#758292",1.2);dash.DashStyle=DashStyles.Dash;
   dc.DrawLine(dash,new Point(x0,y0+h),new Point(x0+w,y0));
   var path=new StreamGeometry();
   Func<double,double> output=db=>Gate?(db<threshold?db-.6*D.V[1]:db):D.Compressed(db);
   using(var part=path.Open()){
     for(int i=0;i<=240;i++){double db=-60+i/4.0;var pt=new Point(X(db),Y(output(db)));if(i==0)part.BeginFigure(pt,false,false);else part.LineTo(pt,true,true);}
   }
   dc.DrawGeometry(null,Line("#22"+Tint.Substring(1),7),path);
   dc.DrawGeometry(null,Line(Tint,2.6),path);
   dc.DrawLine(Line(Ink.Warm,1.3),new Point(mark,y0-2),new Point(mark,y0+h));
   string label="Threshold   "+threshold+" dB";
   Caption(dc,label,Math.Min(x0+w-53,Math.Max(x0+56,mark)),0,.5,Ink.Warm);
   if(D.Measured)foreach(double v in new[]{D.Soft,D.Strong}){
     if(v>=-60&&v<0)dc.DrawEllipse(Ink.B(Ink.Bg),Line(Tint,2),new Point(X(v),Y(output(v))),4,4);
   }
   this.ToolTip="الأفقي مستوى الدخول والرأسي مستوى الخروج بالديسيبل. النقطتان تمثّلان الكلام الهادئ والقوي عند توفر القياس. الرسم تقريبي.";
 }
}
}
