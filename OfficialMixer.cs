using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;

namespace Nabra {
// User-initiated integration for the TC-Helicon GoXLR App only. No global input,
// cursor movement, clipboard, USB messages, settings writes or process restarts.
sealed class OfficialMixer {
 readonly IntPtr h;
 readonly int pid;
 bool alternate;
 [StructLayout(LayoutKind.Sequential)]struct Area{public int L,T,R,B;}
 [DllImport("user32.dll")]static extern bool IsWindowEnabled(IntPtr h);
 [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
 [DllImport("user32.dll")]static extern bool ShowWindowAsync(IntPtr h,int what);
 [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out int id);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,StringBuilder b,int max);
 [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr h,out Area a);
 [DllImport("user32.dll")]static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
 [DllImport("user32.dll",SetLastError=true)]static extern bool PostMessage(IntPtr h,int msg,IntPtr wp,IntPtr lp);
 OfficialMixer(IntPtr handle,int id){h=handle;pid=id;}
 static bool IsOfficial(string path){
   foreach(var special in new[]{Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.ProgramFiles}){
     string root=Environment.GetFolderPath(special);
     if(root.Length>0&&MixerState.Eq(path,Path.Combine(root,"TC-Helicon","GOXLR","GoXLR App.exe")))return true;
   }
   return false;
 }
 internal static OfficialMixer Open(){
   string hint="افتح تطبيق GoXLR App الرسمي على صفحة MIC، ثم ارجع إلى نبرة واضغط تطبيق.";
   var candidates=Process.GetProcessesByName("GoXLR App");
   try{
     if(candidates.Length!=1)throw new LinkException(hint);
     var p=candidates[0];
     string path=p.MainModule.FileName;
     if(!IsOfficial(path)||FileVersionInfo.GetVersionInfo(path).FileMajorPart!=1)
       throw new LinkException("هذا الإصدار أو مسار تثبيت GoXLR غير مدعوم للتطبيق المباشر.");
     if(p.MainWindowHandle==IntPtr.Zero){
       // Reopening the already-running single-instance app surfaces it from the tray.
       using(var instance=Process.Start(new ProcessStartInfo(path){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)})){}
       for(int i=0;i<35&&p.MainWindowHandle==IntPtr.Zero;i++){Thread.Sleep(135);p.Refresh();}
     }
     if(p.MainWindowHandle==IntPtr.Zero||p.MainWindowTitle!="GoXLR App")throw new LinkException(hint);
     var o=new OfficialMixer(p.MainWindowHandle,p.Id);
     if(IsIconic(o.h)){ShowWindowAsync(o.h,9);Thread.Sleep(360);}
     SetForegroundWindow(o.h);
     Thread.Sleep(410);o.Require();return o;
   }finally{foreach(var p in candidates)p.Dispose();}
 }
 internal void Require(){
   int actual;var name=new StringBuilder(200);
   GetWindowThreadProcessId(h,out actual);GetWindowText(h,name,name.Capacity);
   if(actual!=pid||name.ToString()!="GoXLR App"||!IsWindowEnabled(h)||!IsWindowVisible(h)||IsIconic(h)||GetForegroundWindow()!=h)
     throw new LinkException("يلزم بقاء GoXLR App في المقدمة. أغلق نوافذه الفرعية، ثم أعد المحاولة دون تبديل النوافذ.");
 }
 MixerImage Image(){
   Require();Area a;
   if(!GetClientRect(h,out a)||a.R<720||a.B<575||a.R>8192||a.B>4608||(long)a.R*a.B>18000000)
     throw new LinkException("حجم نافذة GoXLR غير مدعوم. أعدها إلى حجمها العادي.");
   using(var b=new Bitmap(a.R,a.B,PixelFormat.Format32bppRgb)){
     using(var g=Graphics.FromImage(b)){
       var dc=g.GetHdc();
       try{PrintWindow(h,dc,alternate?1u:3u);}
       finally{g.ReleaseHdc(dc);}
     }
     Require();return new MixerImage(b);
   }
 }
 void Choose(Point item,int count){
   Require();var at=new IntPtr((item.Y<<16)|(item.X&65535));
   for(int i=0;i<count;i++){
     if(i!=0){Thread.Sleep(62);Require();}
     if(!PostMessage(h,0x0201,new IntPtr(1),at)||!PostMessage(h,0x0202,IntPtr.Zero,at))
       throw new LinkException("تعذّر تحديد الملف. شغّل نبرة وGoXLR بالصلاحيات العادية نفسها.");
   }
 }
 internal MicLayout MicPanel(){
   for(int pass=0;pass<2;pass++){
     alternate=pass==1;
     var snap=Image();var m=snap.Panel();
     if(m!=null)return m;
     Point tab=snap.MicTab();
     if(tab.IsEmpty)continue;
     Choose(tab,1);
     for(int j=0;j<6;j++){Thread.Sleep(150);m=Image().Panel();if(m!=null)return m;}
     throw new LinkException("لم تظهر قائمة المايك بعد تحديد التبويب. افتح MIC ثم أعد المحاولة.");
   }
   throw new LinkException("تعذّر تمييز قائمة MIC PROFILES. افتح تبويب MIC بحجم النافذة العادي ثم أعد المحاولة.");
 }
 internal RowSet Rows(MicLayout m){
   var im=Image();
   if(!m.Same(im.Panel()))throw new LinkException("تغيّر عرض صفحة المايك في GoXLR. أعد المحاولة.");
   return im.Read(m);
 }
 internal RowKey Selected(MicLayout m){
   var rows=Rows(m);
   if(rows.Count==0)throw new LinkException("قائمة المايك غير ظاهرة. اعرض بداية القائمة في تبويب MIC.");
   var selected=rows.Where(r=>r.Tick).ToArray();
   return selected.Length==1&&selected[0].End<selected[0].Width-m.D(12)?selected[0]:null;
 }
 internal int Find(MicLayout m,RowKey key){return Rows(m).Locate(key);}
 internal RowKey ChangedRow(MicLayout m,RowSet previous){
   for(int pass=0;pass<20;pass++){
     Thread.Sleep(165);
     RowSet current=Rows(m);
     RowKey candidate=current.Difference(previous);
     if(candidate!=null&&current.Locate(candidate)==candidate.Y)return candidate;
   }
   throw new LinkException("تعذّر تمييز النسخة الجديدة بأمان. اعرض أول قائمة MIC PROFILES ثم حاول مجددًا.");
 }
 internal void Load(MicLayout m,int y){
   if(y<m.Top+m.D(47)||y>m.Bottom-m.D(38))throw new LinkException("اسم المايك خارج حدود القائمة.");
   Choose(new Point(m.Left+m.D(86),y),2);
 }
}
}
