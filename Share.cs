using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using Microsoft.Win32;
namespace Nabra {
partial class Studio {
 void DrawCard(Stream output){
   const int w=740,h=635;
   var p=new Canvas{Width=w,Height=h,Background=Ink.B(Ink.Bg)};
   string accent=Ink.Accents[tone];
   Put(p,new Logo{Color=accent},664,33,42,42);
   Txt(p,Tone.All[tone].Name,320,19,324,57,31,Ink.Ink1,true);
   Txt(p,"إعدادات الميكروفون",310,72,334,31,15,Ink.Sub);
   Txt(p,"N A B R A",34,33,240,37,19,Ink.Accent,true,false);
   Txt(p,"EQ    /    GATE    /    COMP",35,69,260,30,12,Ink.Sub,true,false);
   Box(p,33,123,674,178,Ink.Card,Ink.Edge,14);
   Put(p,new Plot{Values=(int[])gains.Clone(),Color=accent,Thin=true},49,134,640,154);
   for(int i=0;i<6;i++){
     double x=33+114*i;
     Box(p,x,319,104,81,Ink.Card,Ink.Edge,10);
     Txt(p,Tone.Hz[i]+" Hz",x,329,104,27,14,Ink.Sub,false,false,true);
     Txt(p,Tone.Signed(gains[i])+" dB",x,357,104,35,19,accent,true,false,true);
   }
   for(int k=0;k<2;k++){
     bool gate=k==0,on=gate?chain.GateOn:chain.CompOn;
     string color=gate?Ink.Accent:Ink.Accents[2];
     double y=417+k*88;
     Box(p,33,y,674,77,Ink.Card,Ink.Edge,11);
     Txt(p,gate?"GATE":"COMP",51,y+26,91,29,15,color,true,false);
     if(on){
       int n=gate?4:5;double dx=570.0/n;
       for(int i=0;i<n;i++){
         int j=i+(gate?0:4);
         Txt(p,Dynamics.Names[j],125+i*dx,y+11,dx,24,13,Ink.Sub,false,false,true);
         Txt(p,chain.Unit(j),125+i*dx,y+36,dx,30,16,color,true,false,true);
       }
     }else Txt(p,"دون تغيير",237,y+23,438,34,16,Ink.Sub,true);
   }
   Txt(p,"Peaking EQ   ·   Q ≈ 1.04",33,600,383,23,12,Ink.Sub,false,false);
   Txt(p,"نبرة    /    معايرة صوت الميكروفون",378,599,328,27,13,Ink.Sub);
   p.Measure(new Size(w,h));p.Arrange(new Rect(0,0,w,h));p.UpdateLayout();
   var bmp=new RenderTargetBitmap(w*2,h*2,192,192,PixelFormats.Pbgra32);
   bmp.Render(p);
   var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));png.Save(output);
 }
 void SavePicture(){
   var d=new SaveFileDialog{Title="حفظ صورة الإعدادات",FileName="Nabra - "+Tone.All[tone].Code+".png",Filter="PNG (*.png)|*.png",DefaultExt=".png",OverwritePrompt=true};
   if(d.ShowDialog(this)!=true)return;
   try{
     using(var stream=new MemoryStream()){DrawCard(stream);File.WriteAllBytes(d.FileName,stream.ToArray());}
     Info("الصورة جاهزة","الصورة فيها النبرة وإعدادات الأقسام المختارة فقط، بدون بيانات الميكروفون أو صوتك.");
   }catch{Info("تعذّر حفظ الصورة","جرّب الحفظ في مجلد آخر.");}
 }
}
}
