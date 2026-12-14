using System;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Diagnostics;

namespace Nabra {
[ComImport,Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface RenderPackets {
 void GetBuffer(uint count,out IntPtr data);
 void ReleaseBuffer(uint count,uint flags);
}
// This optional path goes exclusively to the installed standard VB-CABLE pair.
// Never select a default output or install a driver. No hardware settings change.
sealed class CablePair {
 internal Mic Render,Return;
 static bool IsCable(Mic m){
   return MixerState.Eq(m.Adapter,"VB-Audio Virtual Cable")&&!String.IsNullOrEmpty(m.Parent);
 }
 internal static CablePair Match(Mic mic,IEnumerable<Mic> capture,IEnumerable<Mic> playback){
   if(mic==null||String.IsNullOrEmpty(mic.Parent)||IsCable(mic))return null;
   var inputs=capture.Where(m=>IsCable(m)&&m.Name.StartsWith("CABLE Output",StringComparison.OrdinalIgnoreCase)).ToArray();
   var outputs=playback.Where(m=>IsCable(m)&&m.Name.StartsWith("CABLE Input",StringComparison.OrdinalIgnoreCase)).ToArray();
   if(inputs.Length!=1||outputs.Length!=1||!MixerState.Eq(inputs[0].Parent,outputs[0].Parent)||MixerState.Eq(mic.Parent,inputs[0].Parent))return null;
   return new CablePair{Render=outputs[0],Return=inputs[0]};
 }
 internal static CablePair Detect(Mic mic){
   try{
     if(mic==null)return null;
     var list=Mic.List();
     if(!list.Any(n=>n.Id==mic.Id&&MixerState.Eq(n.Parent,mic.Parent)))return null;
     return Match(mic,list,Mic.List(true));
   }catch{return null;}
 }
}
sealed class LiveFilter {
 readonly Filter[] bank;
 readonly DynamicsProcessor effects;
 internal LiveFilter(int[] bands,Dynamics d,int rate){bank=Filter.Bank(bands,rate);effects=new DynamicsProcessor(d,rate);}
 internal float Run(float sample){
   if(Single.IsNaN(sample)||Single.IsInfinity(sample))sample=0;
   double v=effects.Gate(Math.Max(-1f,Math.Min(1f,sample)));
   foreach(var f in bank)v=f.Run(v);
   v=effects.Compress(v);
   // A soft ceiling protects isolated peaks when make-up gain is enabled.
   if(Math.Abs(v)>.82)v=Math.Sign(v)*(.82+.15*Math.Tanh((Math.Abs(v)-.82)/.15));
   return (float)v;
 }
}
sealed class CableStream {
 internal volatile bool Cancel,Ready,Ended;
 internal volatile string Error;
 internal volatile float Peak;
 internal void Start(Mic source,CablePair pair,int[] eq,Dynamics d,int channel){
   var worker=new Thread(delegate(){Run(source,pair,eq,d,channel);});
   worker.SetApartmentState(ApartmentState.MTA);worker.IsBackground=true;worker.Start();
 }
 static AudioClient Open(string id){
   var en=(Enumerator)new DeviceEnum();Endpoint dev=null;
   try{
     en.GetDevice(id,out dev);Guid iid=typeof(AudioClient).GUID;object instance;
     dev.Activate(ref iid,23,IntPtr.Zero,out instance);return (AudioClient)instance;
   }finally{if(dev!=null)Marshal.ReleaseComObject(dev);Marshal.ReleaseComObject(en);}
 }
 static void Init(AudioClient c,int hz,short nch){
   // 32-bit float capture and stereo render, shared-mode Windows conversion.
   var fmt=Marshal.AllocCoTaskMem(18);
   try{
     Marshal.WriteInt16(fmt,0,3);Marshal.WriteInt16(fmt,2,nch);Marshal.WriteInt32(fmt,4,hz);
     Marshal.WriteInt32(fmt,8,hz*nch*4);Marshal.WriteInt16(fmt,12,(short)(nch*4));
     Marshal.WriteInt16(fmt,14,32);Marshal.WriteInt16(fmt,16,0);
     c.Initialize(0,0x88000000u,800000,0,fmt,IntPtr.Zero);
   }finally{Marshal.FreeCoTaskMem(fmt);}
 }
 static void Release(object o){if(o!=null)try{Marshal.ReleaseComObject(o);}catch{}}
 void Run(Mic mic,CablePair saved,int[] eq,Dynamics d,int channel){
   AudioClient capture=null,playback=null;PacketSource input=null;RenderPackets output=null;
   bool taking=false,sending=false;float[] samples=null,stereo=null;
   try{
     var pair=CablePair.Detect(mic);
     if(pair==null||pair.Render.Id!=saved.Render.Id||pair.Return.Id!=saved.Return.Id)throw new LinkException("تغيّر أحد المداخل. تأكد من توصيل المايك ووجود VB-CABLE.");
     if(Cancel)return;
     capture=Open(mic.Id);playback=Open(pair.Render.Id);
     IntPtr fmt;capture.GetMixFormat(out fmt);short channels;int rate;
     try{channels=Marshal.ReadInt16(fmt,2);rate=Marshal.ReadInt32(fmt,4);}
     finally{Marshal.FreeCoTaskMem(fmt);}
     if(rate<16000||rate>192000||channels<1||channels>2||channel<0||channel>=channels)
       throw new LinkException("اختر مدخلًا أحاديًا أو ثنائيًا. للمايك الأحادي استخدم القناة الأولى.");
     Init(capture,rate,channels);Init(playback,rate,2);
     Guid id=typeof(PacketSource).GUID;object svc;
     capture.GetService(ref id,out svc);input=(PacketSource)svc;
     id=typeof(RenderPackets).GUID;playback.GetService(ref id,out svc);output=(RenderPackets)svc;
     uint capacity,count;playback.GetBufferSize(out capacity);capture.GetBufferSize(out count);
     samples=new float[count*channels];stereo=new float[count*2];
     var fx=new LiveFilter(eq,d,rate);
     if(Cancel)return;
     capture.Start();taking=true;
     var clock=Stopwatch.StartNew();double peak=0;
     while(!Cancel){
       input.GetNextPacketSize(out count);
       if(count==0){
         if(clock.ElapsedMilliseconds>1800)throw new LinkException("انقطع صوت المدخل. أوقفنا المعالجة.");
         Thread.Sleep(3);continue;
       }
       IntPtr p;uint flags;input.GetBuffer(out p,out count,out flags,IntPtr.Zero,IntPtr.Zero);
       try{
         int size=checked((int)count*channels);
         if((flags&2)!=0)Array.Clear(samples,0,size);else Marshal.Copy(p,samples,0,size);
         peak*=.92;
         for(int n=0;n<count;n++){
           float v=fx.Run(samples[n*channels+channel]);
           stereo[n*2]=stereo[n*2+1]=v;peak=Math.Max(peak,Math.Abs(v));
         }
         Peak=(float)peak;
       }finally{input.ReleaseBuffer(count);}
       uint offset=0;
       while(offset<count&&!Cancel){
         uint pad;playback.GetCurrentPadding(out pad);
         if(pad>=capacity){
           if(clock.ElapsedMilliseconds>1250)throw new LinkException("توقّف مخرج الكابل. أوقفنا المعالجة.");
           Thread.Sleep(2);continue;
         }
         uint n=Math.Min(capacity-pad,count-offset);
         output.GetBuffer(n,out p);bool ok=false;
         try{Marshal.Copy(stereo,(int)offset*2,p,(int)n*2);ok=true;}
         finally{output.ReleaseBuffer(n,ok?0u:2u);}
         offset+=n;
         if(!sending){playback.Start();sending=Ready=true;}
       }
       clock.Restart();
     }
   }catch(LinkException ex){Error=ex.Message;}
   catch(Exception){Error="تعذّر تشغيل الصوت المشترك. تأكد من توفر المدخل والكابل، وجرّب تنسيق ٤٨ كيلوهرتز.";}
   finally{
     if(taking)try{capture.Stop();}catch{}
     if(sending)try{playback.Stop();}catch{}
     Release(output);Release(input);Release(playback);Release(capture);
     if(samples!=null)Array.Clear(samples,0,samples.Length);if(stereo!=null)Array.Clear(stereo,0,stereo.Length);
     Ended=true;
   }
 }
}
}
