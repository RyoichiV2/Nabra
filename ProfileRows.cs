using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Linq;

namespace Nabra {
// Only the official GoXLR window is inspected. Never capture the desktop.
// Retain just the previous profile's binary glyph mask for the session's undo.
sealed class RowKey {
 internal int Y,Width,Height,End,Ink;
 internal bool Tick;
 internal bool[] Mask;
 internal int Diff(RowKey b,int columns){
   if(b.Width!=Width||b.Height!=Height)return Int32.MaxValue;
   int best=Int32.MaxValue;
   for(int dy=-1;dy<=1;dy++){
     int changes=0;
     for(int x=0;x<Math.Min(columns,Width);x++)
       for(int z=1;z<Height-1;z++){
         int index=x*Height+z;
         if(Mask[index]!=b.Mask[index+dy])changes++;
       }
     best=Math.Min(best,changes);
   }
   return best;
 }
 internal bool Matches(RowKey b){
   return b!=null&&Math.Abs(End-b.End)<=1&&Diff(b,Width)<=Math.Max(1,Ink/24);
 }
 internal bool ShortenedTo(RowKey b){
   // The only permitted change is the disappearance of a short suffix
   // after the existing prefix. A sort, a highlight or a new row is not enough.
   if(b==null||Math.Abs(Y-b.Y)>2||b.End<Width*.47||b.End>Width*.84||
      End-b.End<Width*.085||End-b.End>Width*.27||Ink-b.Ink<20)return false;
   return Diff(b,b.End+1)<=Math.Max(3,b.Ink/18);
 }
}
sealed class RowSet:List<RowKey> {
 internal int Locate(RowKey key){
   var m=this.Where(r=>r.Matches(key)).ToArray();return m.Length==1?m[0].Y:-1;
 }
 internal RowKey Difference(RowSet prior){
   if(Count==0||Count!=prior.Count)return null;
   RowKey result=null;
   for(int n=0;n<Count;n++){
     var a=prior[n];var b=this[n];
     if(Math.Abs(a.Y-b.Y)>2)return null;
     if(a.Matches(b))continue;
     if(result!=null||!a.ShortenedTo(b))return null;
     result=b;
   }
   return result;
 }
}
sealed class MicLayout {
 internal int Left,Top,Right,Bottom;
 internal double Scale;
 internal int D(double n){return (int)Math.Round(n*Scale);}
 internal bool Same(MicLayout b){
   return b!=null&&Left==b.Left&&Top==b.Top&&Right==b.Right&&Bottom==b.Bottom;
 }
}
sealed class MixerImage {
 readonly int w,h;
 readonly byte[] pixels;
 internal MixerImage(Bitmap bitmap){
   w=bitmap.Width;h=bitmap.Height;
   var data=bitmap.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
   try{pixels=new byte[w*h*4];Marshal.Copy(data.Scan0,pixels,0,pixels.Length);}
   finally{bitmap.UnlockBits(data);}
 }
 bool Edge(int x,int y){
   int i=(y*w+x)*4;
   int b=pixels[i],g=pixels[i+1],r=pixels[i+2];
   return b>=88&&g>=88&&b-r>23&&g-r>23&&Math.Abs(g-b)<42;
 }
 bool Letter(int x,int y){
   int i=(y*w+x)*4;return pixels[i]>99&&pixels[i+1]>99&&pixels[i+2]>99;
 }
 int Run(int x,int y){
   int pos=x;while(pos<w&&Edge(pos,y))pos++;return pos-x;
 }
 bool Trim(int x,int y){
   int i=(y*w+x)*4;
   int b=pixels[i],g=pixels[i+1],r=pixels[i+2];
   return b>=69&&g>=69&&b-r>15&&g-r>15&&Math.Abs(g-b)<45;
 }
 internal Point MicTab(){
   // Detect a tab's top edge, two vertical sides and the wide divider
   // extending to the left and right of it. The first tab is MIC.
   for(int y=h/4;y<h*4/5;y++){
     for(int x=90;x<w-140;x++){
       if(!Trim(x,y)||Trim(x-1,y))continue;
       int r=x;while(r+1<w&&Trim(r+1,y))r++;
       int len=r-x+1;
       if(len<90||len>390||r>w-90){x=r;continue;}
       double index=(x-8.0)/(len+4);
       if(index<.82||index>5.6||Math.Abs(index-Math.Round(index))>.34)continue;
       int mid=x+len/2;
       for(int rise=Math.Max(27,len/4);rise<Math.Min(h-y,len/3+7);rise++){
         if(Trim(mid,y+rise)||!Trim(x/2,y+rise)||!Trim((r+w)/2,y+rise))continue;
         int both=0,total=0;
         for(int a=15;a<w-15;a+=9){
           if(a>=x-10&&a<=r+10)continue;
           total++;if(Trim(a,y+rise))both++;
         }
         if(both<total*.87)continue;
         int sides=0;
         for(int b=y+6;b<y+rise-6;b++){
           bool left=false,right=false;
           for(int a=-12;a<=12;a++){left|=Trim(x+a,b);right|=Trim(r+a,b);}
           if(left&&right)sides++;
         }
         if(sides>(rise-12)*.72)return new Point((int)(len*.54),y+rise/2);
       }
     }
   }
   return Point.Empty;
 }
 internal MicLayout Panel(){
   for(int y=h/3;y<h-145;y++){
     for(int x=16;x<Math.Min(113,w/5);x++){
       if(!Edge(x,y)||Edge(x-1,y))continue;
       int width=Run(x,y)-1;if(width<169||width>730)continue;
       double scale=width/239.0;
       if(Math.Abs(x-34*scale)>6||y<150*scale)continue;
       int max=Math.Min(h-1,y+(int)(600*scale));
       int bottom=y;
       while(bottom<max&&Edge(x,bottom+1)&&Edge(x+width,bottom+1))bottom++;
       if(bottom-y<142*scale||Run(x,bottom)<width-2)continue;
       var m=new MicLayout{Left=x,Right=x+width,Top=y,Bottom=bottom,Scale=scale};
       int title=0;
       for(int a=x+m.D(58);a<x+m.D(181);a++)
         for(int b=y+m.D(12);b<y+m.D(33);b++)if(Letter(a,b))title++;
       if(title>50*scale&&title<950*scale*scale)return m;
     }
   }
   return null;
 }
 internal RowSet Read(MicLayout m){
   var list=new RowSet();
   int left=m.Left+m.D(48),right=m.Right-m.D(17);
   int start=m.Top+m.D(43),end=m.Bottom-m.D(37);
   int first=-1,last=-1,gap=m.D(5);
   for(int y=start;y<=end+gap;y++){
     bool ink=false;
     if(y<end)for(int x=left;x<right;x++)if(Letter(x,y)){ink=true;break;}
     if(ink){if(first<0)first=y;last=y;}
     if(first<0||y-last<gap)continue;
     int cy=(first+last)/2,len=last-first+1;first=-1;
     if(len<m.D(4)||len>m.D(20)||cy<start+m.D(5)||cy>end-m.D(4))continue;
     int radius=m.D(10);
     var row=new RowKey{Y=cy,Width=right-left,Height=2*radius+1};
     row.Mask=new bool[row.Width*row.Height];int marks=0;
     for(int a=m.Left+m.D(19);a<right;a++)
       for(int b=cy-radius;b<=cy+radius;b++){
         if(a<left){if(a<m.Left+m.D(39)&&Edge(a,b))marks++;continue;}
         if(!Letter(a,b))continue;
         row.Mask[(a-left)*row.Height+b-cy+radius]=true;
         row.Ink++;row.End=a-left;
       }
     row.Tick=marks>=m.D(4);list.Add(row);
   }
   return list;
 }
}
}
