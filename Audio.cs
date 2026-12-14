using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading;

namespace Nabra {
[ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceEnum {}
[ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Enumerator {
 void EnumEndpoints(int f,uint m,out Devices col);
 void DefaultEndpoint(int f,int role,out Endpoint device);
 void GetDevice([MarshalAs(UnmanagedType.LPWStr)]string id,out Endpoint device);
}
[ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Devices { void GetCount(out uint n); void Item(uint i,out Endpoint ep); }
[ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Endpoint {
 void Activate(ref Guid iid,uint ctx,IntPtr p,[MarshalAs(UnmanagedType.IUnknown)]out object obj);
 void OpenPropertyStore(uint mode,out Props store);
 void GetId([MarshalAs(UnmanagedType.LPWStr)]out string id);
}
[StructLayout(LayoutKind.Sequential)] struct PropertyKey { public Guid guid;public uint id; }
[StructLayout(LayoutKind.Explicit,Size=24)] struct Variant { [FieldOffset(0)]public ushort vt;[FieldOffset(8)]public IntPtr ptr; }
[ComImport,Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Props {void GetCount(out uint n); void GetAt(uint i,out PropertyKey k);void GetValue(ref PropertyKey k,out Variant value);}
[ComImport,Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface AudioClient {
 void Initialize(int mode,uint flags,long duration,long period,IntPtr format,IntPtr session);
 void GetBufferSize(out uint num);
 void GetStreamLatency(out long latency);
 void GetCurrentPadding(out uint num);
 void IsFormatSupported(int mode,IntPtr format,IntPtr closest);
 void GetMixFormat(out IntPtr format);
 void GetDevicePeriod(out long defPeriod,out long minPeriod);
 void Start();
 void Stop();
 void Reset();
 void SetEventHandle(IntPtr evt);
 void GetService(ref Guid iid,[MarshalAs(UnmanagedType.IUnknown)]out object obj);
}
[ComImport,Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface PacketSource {
 void GetBuffer(out IntPtr ptr,out uint size,out uint flags,IntPtr position,IntPtr time);
 void ReleaseBuffer(uint size);
 void GetNextPacketSize(out uint size);
}
class Mic {
 public string Name,Id,Parent,Adapter;
 public override string ToString(){return Name;}
 [DllImport("ole32.dll")] static extern int PropVariantClear(ref Variant p);
 public static List<Mic> List(bool playback=false){
   var m=new List<Mic>();
   var en=(Enumerator)new DeviceEnum();
   Devices devices;en.EnumEndpoints(playback?0:1,1,out devices);
   string def="";
   try{Endpoint d;en.DefaultEndpoint(playback?0:1,0,out d);d.GetId(out def);}catch(COMException){}
   uint count;devices.GetCount(out count);
   for(uint i=0;i<count;i++){
     try{
       Endpoint ep;devices.Item(i,out ep);string id;ep.GetId(out id);
       Props store;ep.OpenPropertyStore(0,out store);
       PropertyKey k=new PropertyKey{guid=new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"),id=14};
       Variant v;store.GetValue(ref k,out v);
       string name;
       try{name=v.vt==31?Marshal.PtrToStringUni(v.ptr):"Microphone "+(i+1);}
       finally{PropVariantClear(ref v);}
       string adapter="";
       try{
         var key=new PropertyKey{guid=new Guid("026e516e-b814-414b-83cd-856d6fef4822"),id=2};Variant value;
         store.GetValue(ref key,out value);
         try{if(value.vt==31)adapter=Marshal.PtrToStringUni(value.ptr)??"";}
         finally{PropVariantClear(ref value);}
       }catch(COMException){}
       m.Insert(id==def?0:m.Count,new Mic{Id=id,Name=name,Parent=SoundHardware.Identify(id),Adapter=adapter});
     }catch(COMException){}
   }
   return m;
 }
}
class Capture {
 public volatile bool Cancel,Ended;
 public volatile int Stage=-1,Left,Elapsed;
 public volatile float Level=-96;
 public volatile string Error;
 public Measure[] Results;
 public int Rate;
 public static readonly int[] Seconds={4,5,8,9,6,5};
 public static readonly int[] Prep={2,2,2,4,3,2};
 public int Total;
 public int[] Plan;
 public bool Retain;
 public void Start(string id,int[] plan,bool retain) {
   Retain=retain;Plan=plan;Total=0;
   foreach(int i in plan)Total+=Prep[i]+Seconds[i];
   var thread=new Thread(delegate(){Worker(id);});
   thread.SetApartmentState(ApartmentState.MTA);thread.IsBackground=true;thread.Start();
 }
 void Worker(string id){
   AudioClient client=null;PacketSource input=null;bool started=false;
   try{
     var en=(Enumerator)new DeviceEnum();Endpoint dev;en.GetDevice(id,out dev);
     Guid iid=typeof(AudioClient).GUID;object o;dev.Activate(ref iid,23,IntPtr.Zero,out o);
     client=(AudioClient)o;
     IntPtr fmt;client.GetMixFormat(out fmt);
     int ch,align,bits,format;
     try{
       Rate=Marshal.ReadInt32(fmt,4);ch=Marshal.ReadInt16(fmt,2);align=Marshal.ReadInt16(fmt,12);bits=Marshal.ReadInt16(fmt,14);
       format=(ushort)Marshal.ReadInt16(fmt,0);if(format==65534)format=Marshal.ReadInt32(fmt,24);
       if(!((format==3&&bits==32)||(format==1&&(bits==16||bits==24||bits==32))) || align!=(ch*bits)/8 || Rate<16000 || Rate>192000 || ch<1)
         throw new InvalidOperationException("اختر تنسيق ٤٤٫١ أو ٤٨ كيلوهرتز من خصائص الميكروفون في ويندوز.");
       client.Initialize(0,0,1500000,0,fmt,IntPtr.Zero);
     }finally{Marshal.FreeCoTaskMem(fmt);}
     iid=typeof(PacketSource).GUID;object svc;client.GetService(ref iid,out svc);input=(PacketSource)svc;
     Results=new Measure[Seconds.Length];
     foreach(int k in Plan)Results[k]=new Measure(Rate,Retain&&k>=2?Seconds[k]+1:0);
     if(Cancel)return;
     client.Start();started=true;
     var clock=Stopwatch.StartNew();int packetTime=0;
     var floats=new float[0];int channel=0;double[] score=new double[ch];long ticks=0;
     while(!Cancel){
       int ms=(int)clock.ElapsedMilliseconds;Elapsed=ms;
       if(ms>=Total*1000)break;
       int t=ms,idx=0;
       foreach(int k in Plan){idx=k;int duration=1000*(Seconds[k]+Prep[k]);if(t<duration)break;t-=duration;}
       bool prep=t<1000*Prep[idx];Stage=idx;
       Left=prep?-(Prep[idx]-t/1000):Seconds[idx]+Prep[idx]-t/1000;
       uint pending;input.GetNextPacketSize(out pending);
       if(pending==0){
         if(ms-packetTime>2500)throw new InvalidOperationException("توقف وصول الإشارة. أعد توصيل الميكروفون ثم حاول مرة أخرى.");
         Thread.Sleep(4);continue;
       }
       packetTime=ms;
       IntPtr p;uint count,flags;input.GetBuffer(out p,out count,out flags,IntPtr.Zero,IntPtr.Zero);
       try{
         int size=(int)count*ch;
         if(floats.Length<size)floats=new float[size];
         if((flags&2)!=0)Array.Clear(floats,0,size);
         else if(format==3)Marshal.Copy(p,floats,0,size);
         else for(int j=0;j<size;j++){
           int a=j*(bits/8);
           if(bits==16)floats[j]=Marshal.ReadInt16(p,a)/32768f;
           else if(bits==32)floats[j]=Marshal.ReadInt32(p,a)/2147483648f;
           else floats[j]=((Marshal.ReadByte(p,a)<<8)|(Marshal.ReadByte(p,a+1)<<16)|(Marshal.ReadByte(p,a+2)<<24))/2147483648f;
         }
         // Pick the strongest channel, including interfaces with only the right socket in use.
         if(ch>1){
           for(int c=0;c<ch;c++){
             double e=0;for(int n=c;n<size;n+=ch)e+=floats[n]*floats[n];
             score[c]=score[c]*0.98+e;
             if(score[c]>score[channel]*2.0+1e-10)channel=c;
           }
         }
         double pk=0;
         for(int j=channel;j<size;j+=ch){
           float f=floats[j];if(float.IsNaN(f)||float.IsInfinity(f))f=0;
           pk=Math.Max(pk,Math.Abs(f));
           if(!prep)Results[idx].Push(f);
         }
         double db=20*Math.Log10(Math.Max(0.000016,pk));
         Level=(float)Math.Max(db,Level-0.036*(ms-ticks));ticks=ms;
         Array.Clear(floats,0,size);
       }finally{input.ReleaseBuffer(count);}
     }
   }catch(InvalidOperationException ex){Error=ex.Message;}
    catch(Exception ex){Error="تعذر فتح المدخل. تأكد من توصيله والسماح باستخدامه في ويندوز وأغلق البرامج التي تحتكره.  "+ex.HResult.ToString("X8");}
   finally{
     try{if(started)client.Stop();}catch{}
     try{if(input!=null)Marshal.ReleaseComObject(input);if(client!=null)Marshal.ReleaseComObject(client);}catch{}
     if(Cancel||Error!=null){if(Results!=null)foreach(var r in Results)if(r!=null)r.Forget();}
     Ended=true;
   }
 }
}
}
