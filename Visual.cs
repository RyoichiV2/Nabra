using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Globalization;
namespace Nabra {
static class Ink {
 public const string Bg="#10131A",Card="#191E27",Edge="#2B323E",Ink1="#F4F6FA",Sub="#A3B0C2",Accent="#75E6C2",Dark="#0C2621",Dim="#8796AC",Warm="#FFC17D",Red="#FF9996";
 public static readonly string[] Accents={"#FFB578","#75E6C2","#B19CFF","#FF969F","#7DCCFF","#EBD787"};
 public static SolidColorBrush B(string color){
   var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));b.Freeze();return b;
 }
 public static LinearGradientBrush Fade(string top,string bottom){
   return new LinearGradientBrush(B(top).Color,B(bottom).Color,90);
 }
}
class Plot:FrameworkElement {
 public int[] Values;
 public double[] Bars;
 public string Color=Ink.Accent;
 public bool Mini=false,Signal=false,Thin=false;
 public double Peak=-100;
 static Pen Line(string s,double w){return new Pen(Ink.B(s),w){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};}
 static FormattedText Text(string s,string c,double size){
   return new FormattedText(s,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,Ink.B(c),1);
 }
 void Label(DrawingContext dc,string s,double x,double y,string color,double align){
   var ft=Text(s,color,11.5);
   dc.DrawText(ft,new Point(x-ft.Width*align,y));
 }
 protected override void OnRender(DrawingContext dc){
   double w=ActualWidth,h=ActualHeight;
   if(w<5||h<5)return;
   if(Signal){
     int n=Bars.Length;double step=w/n;
     var dim=Ink.B("#343D49");var green=Ink.B(Ink.Accent);var warn=Ink.B(Ink.Warm);var red=Ink.B(Ink.Red);
     for(int i=0;i<n;i++){
       double v=Bars[i],z=Math.Max(3,(h-4)*Math.Min(1,Math.Max(0,(65+v)/65)));
       dc.DrawRoundedRectangle(v<-60?dim:v>-2?red:v>-10?warn:green,null,new Rect(i*step,(h-z)/2,step*.63,z),step*.3,step*.3);
     }
     return;
   }
   if(Mini){
     double step=w/6;
     for(int i=0;i<6;i++){
       double len=(h-5)*(.24+(Values[i]+5)*.065);
       dc.DrawRoundedRectangle(Ink.B(Color),null,new Rect(i*step+1,(h-len)*.5,step*.63,len),2,2);
     }
     return;
   }
   double x1=31,x2=w-10,y1=9,y2=h-24,mid=(y1+y2)/2;
   var grid=Line("#303744",1);
   double range=Thin?10:7;
   for(int k=-2;k<=2;k++){
     double y=mid-(y2-y1)*k/4;
     dc.DrawLine(k==0?Line("#566170",1):grid,new Point(x1,y),new Point(x2,y));
     if(k%2==0)Label(dc,(k==0?"0":(k>0?"+":"−")+range),x1-9,y-8,Ink.Dim,1);
   }
   Func<double,double> pos=f=>x1+(x2-x1)*Math.Log(f/40)/Math.Log(400);
   for(int j=0;j<6;j++){
     double x=pos(Tone.Hz[j]);
     dc.DrawLine(grid,new Point(x,y1),new Point(x,y2));
     Label(dc,Tone.Labels[j],x,y2+4,Ink.Sub,.5);
   }
   var filters=Filter.Bank(Values,48000);
   Func<double,double> vertical=f=>Math.Max(y1,Math.Min(y2,mid-filters.Sum(b=>b.Db(f,48000))*(y2-y1)/(2*range)));
   var path=new StreamGeometry();var area=new StreamGeometry();
   const int steps=260;
   using(var g=path.Open())using(var a=area.Open()){
     a.BeginFigure(new Point(x1,y2),true,true);
     for(int j=0;j<=steps;j++){
       double f=40*Math.Pow(400,j/(double)steps);
       Point pt=new Point(pos(f),vertical(f));
       if(j==0)g.BeginFigure(pt,false,false);else g.LineTo(pt,true,true);
       a.LineTo(pt,false,true);
     }
     a.LineTo(new Point(x2,y2),false,false);
   }
   var brush=Ink.Fade("#48"+Color.Substring(1),"#00"+Color.Substring(1));
   dc.DrawGeometry(brush,null,area);
   dc.DrawGeometry(null,Line("#1D"+Color.Substring(1),7),path);
   dc.DrawGeometry(null,Line(Color,2.6),path);
   foreach(double f in Tone.Hz)dc.DrawEllipse(Ink.B(Ink.Bg),Line(Color,2),new Point(pos(f),vertical(f)),3.6,3.6);
 }
}
class Logo:FrameworkElement {
 public string Color=Ink.Accent;
 protected override void OnRender(DrawingContext dc){
   double w=ActualWidth,h=ActualHeight;
   double[] size={.24,.57,.96,.48,.76,.32};
   for(int i=0;i<6;i++)dc.DrawRoundedRectangle(Ink.B(Color),null,new Rect(i*w/6,h*(1-size[i])/2,w*.108,h*size[i]),3,3);
 }
}
}
