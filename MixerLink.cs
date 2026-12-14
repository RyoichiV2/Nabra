using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Xml;
using System.Xml.Linq;

namespace Nabra {
sealed class LinkException:Exception{internal LinkException(string why):base(why){}}

// Read-only view of the official app's settings. Never edit GoXLR.settings or an existing preset.
sealed class MixerState {
 internal string Folder,Source,Digest;
 internal Family Kind;
 internal const string Ext=".goxlrMicProfile";
 internal static string Hash(string path){
   using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
   using(var sha=SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(stream));
 }
 internal static XDocument Read(string path){
   using(var r=XmlReader.Create(path,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1024*1024}))
     return XDocument.Load(r,LoadOptions.PreserveWhitespace);
 }
 internal static string SettingFile {
   get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"TC-Helicon","GOXLR","GoXLR.settings");}
 }
 internal static bool Eq(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
 internal static MixerState Parse(string file){
   var s=Read(file);
   if(s.Root==null||s.Root.Name!="PROPERTIES")throw new LinkException("ملف إعدادات GoXLR غير متوافق.");
   Func<string,string> get=k=>s.Root.Elements("VALUE").Where(x=>(string)x.Attribute("name")==k).Select(x=>(string)x.Attribute("val")).FirstOrDefault();
   var kind=Destination.Product(get("connectedProdID"));
   if(kind==Family.Other)throw new LinkException("ما تأكدنا من اتصال GoXLR. وصّل الجهاز وافتح تطبيق TC-Helicon.");
   if(get("isMicProfileDirty")!="0")throw new LinkException("عندك تغييرات غير محفوظة في GoXLR. احفظها أولًا، ثم أعد المحاولة.");
   string baseDir=get("micProfilesPath"),name=get("LastLoadedMicProfile"),full=get("LastLoadedMicProfileFullPath");
   if(String.IsNullOrEmpty(baseDir)||String.IsNullOrEmpty(name)||!Path.IsPathRooted(baseDir)||Path.GetFileName(name)!=name||!Eq(Path.GetExtension(name),Ext))
     throw new LinkException("حمّل ملف مايك محفوظًا في GoXLR قبل التطبيق المباشر.");
   if(baseDir.Length<3||!Char.IsLetter(baseDir[0])||baseDir[1]!=':'||baseDir[2]!='\\'||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||
      new DriveInfo(baseDir.Substring(0,3)).DriveType!=DriveType.Fixed)
     throw new LinkException("يحتاج التطبيق المباشر إلى مجلد ملفات مايك على قرص محلي.");
   string folder=Path.GetFullPath(baseDir).TrimEnd('\\'),source=Path.GetFullPath(Path.Combine(folder,name));
   if(!String.IsNullOrEmpty(full)&&!Eq(source,Path.GetFullPath(full)))throw new LinkException("مسار الملف النشط غير متطابق. أعد اختيار ملفك داخل GoXLR.");
   if(!File.Exists(source)||!Eq(Path.GetDirectoryName(source),folder)||new FileInfo(source).Length>524288)
     throw new LinkException("ما لقينا ملف المايك النشط في مجلد GoXLR.");
   return new MixerState{Kind=kind,Folder=folder,Source=source,Digest=Hash(source)};
 }
 internal static MixerState Current(){
   if(!File.Exists(SettingFile))throw new LinkException("التطبيق المباشر يحتاج برنامج GoXLR App الرسمي على ويندوز. ما زال التصدير متاحًا.");
   return Parse(SettingFile);
 }
 internal bool Same(MixerState other){return Kind==other.Kind&&Eq(Source,other.Source)&&Digest==other.Digest;}
 internal void Guard(){
   if(!Same(Current()))throw new LinkException("تغيّر ملف المايك أثناء العملية. أوقفنا التبديل لتجنّب تعارض الإعدادات.");
 }
 internal static void SameInput(XDocument a,XDocument b){
   var x=a.Root.Element("setupTreeMicProfile");var y=b.Root.Element("setupTreeMicProfile");
   if(x==null||y==null||x.Attribute("MIC_TYPE")==null||!XNode.DeepEquals(x,y))
      throw new LinkException("نوع مدخل المايك أو الكسب مختلف. أوقفنا التبديل.");
 }
}
sealed class Recall {
 internal MixerState Before,After;
 internal RowKey OldRow;
 internal Destination Target;
 internal AirSnapshot Air;
}
sealed class MixerLink {
 internal Destination Target;
 internal string Created;
 internal bool Requested;
 internal Action<string> Report;
 internal volatile bool Cancel;
 internal void Check(){
   if(Cancel)throw new LinkException("أُلغي التطبيق قبل تحميل الملف.");
 }
 // Sort a new preset ahead of older Nabra presets without overwriting any of them.
 internal static string UniqueName(string dir){
   long value=(new DateTime(2100,1,1,0,0,0,DateTimeKind.Utc)-DateTime.UtcNow).Ticks/TimeSpan.TicksPerSecond;
   for(int i=0;i<200;i++){
     long n=value-i;string code="";
     for(int j=0;j<7;j++){code=(char)('A'+(int)(n%26))+code;n/=26;}
     string p=Path.Combine(dir,"0 Nabra "+code);
     if(!File.Exists(p+MixerState.Ext)&&!File.Exists(p+" WW"+MixerState.Ext))return p;
   }
   throw new LinkException("تعذّر اختيار اسم جديد للملف.");
 }
 internal static void WriteNew(string path,XDocument x){
   using(var stream=File.Open(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
   using(var wr=XmlWriter.Create(stream,new XmlWriterSettings{Encoding=new System.Text.UTF8Encoding(false),Indent=false}))x.Save(wr);
 }
 internal MixerState WaitLoaded(string goal,string digest){
   var until=Stopwatch.StartNew();
   while(until.ElapsedMilliseconds<5600){
     Thread.Sleep(140);
     try{
       var s=MixerState.Current();
       if(MixerState.Eq(s.Source,goal)&&s.Digest==digest){
         Thread.Sleep(250);s.Guard();Target.Match(s);Target.Check();return s;
       }
     }catch(IOException){}catch(XmlException){}catch(LinkException){}
   }
   throw new LinkException("لم يؤكد GoXLR تحميل الملف. راجع علامة الصح في صفحة MIC ولا تُعد المحاولة أثناء ظهور نافذة أخرى.");
 }
 internal Recall Apply(int[] gains,Dynamics dsp,Recall restore){
   Check();Report("التحقق من اتصال المكسر وملف المايك…");
   Target.Check();
   if(Target.Kind==Family.Air){
     Report("قراءة قناة المايك والاحتفاظ بقيمها السابقة…");
     using(var wire=new AirWire(Target.Unit)){
       var data=AirTransaction.Apply(wire,Target,gains,dsp,restore==null?null:restore.Air,this);
       return new Recall{Target=Target,Air=data};
     }
   }
   var app=OfficialMixer.Open();
   var state=MixerState.Current();Target.Match(state);
   if(restore!=null&&(!state.Same(restore.After)||!File.Exists(restore.Before.Source)||MixerState.Hash(restore.Before.Source)!=restore.Before.Digest))
      throw new LinkException("الملف السابق أو النشط تغيّر خارج نبرة. تركنا اختيارك الحالي كما هو.");
   XDocument source=MixerState.Read(state.Source);
   XDocument desired=restore==null?Export.Profile(state.Source,gains,dsp,Target.Kind):MixerState.Read(restore.Before.Source);
   MixerState.SameInput(source,desired);state.Guard();Check();
   Report("فتح قسم المايك والتحقق من القائمة…");
   var layout=app.MicPanel();
   var original=app.Selected(layout);
   Check();state.Guard();
   string goal,hash;int y;RowKey target;
   int oldY=restore==null||restore.OldRow==null?-1:app.Find(layout,restore.OldRow);
   if(restore!=null&&oldY>=0){
     goal=restore.Before.Source;hash=restore.Before.Digest;y=oldY;target=restore.OldRow;
   }else{
     var before=app.Rows(layout);
     string stem=UniqueName(state.Folder);
     goal=stem+MixerState.Ext;string probe=stem+" WW"+MixerState.Ext;
     Report("تجهيز نسخة جديدة دون تغيير الملف الأصلي…");
     WriteNew(probe,desired);hash=MixerState.Hash(probe);
     try{
       MixerState.SameInput(source,MixerState.Read(probe));
       Thread.Sleep(1100);app.Require();Check();state.Guard();
       var longRows=app.Rows(layout);
       if(MixerState.Hash(probe)!=hash)throw new LinkException("تغيّرت النسخة الجديدة قبل التحميل.");
       File.Move(probe,goal);Created=goal;
       Report("تحديد سطر النسخة الجديدة في GoXLR…");
       target=app.ChangedRow(layout,longRows);y=target.Y;
       if(before.Any(r=>r.Matches(target)))throw new LinkException("اسم النسخة الجديدة غير مميّز في القائمة. لم نطلب تحميله.");
     }finally{
       if(Created==null&&File.Exists(probe)&&!File.Exists(goal)&&MixerState.Hash(probe)==hash){
         File.Move(probe,goal);Created=goal;
       }
     }
   }
   Check();app.Require();state.Guard();Target.Check();
   if(target==null||MixerState.Hash(goal)!=hash)throw new LinkException("تغيّرت القائمة قبل التحميل. لم نفعّل الملف.");
   Report("تحميل الملف والتحقق من تأكيد GoXLR…");
   Thread.Sleep(170);Check();
   if(app.Find(layout,target)!=y)throw new LinkException("تغيّر ترتيب الملفات. لم نحمّل أي ملف.");
   state.Guard();app.Require();Check();
   if(MixerState.Hash(goal)!=hash)throw new LinkException("تغيّرت النسخة المطلوبة أثناء التحقق.");
   Requested=true;app.Load(layout,y);
   var active=WaitLoaded(goal,hash);
   return new Recall{Target=Target,Before=state,After=active,OldRow=original};
 }
}
}
