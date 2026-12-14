#if LAB
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Xml.Linq;
namespace Nabra {
sealed class FakeAir:IAir {
 internal AirUnit Identity;
 internal Dictionary<string,double> Values=new Dictionary<string,double>();
 internal int Writes,FailOnce;
 internal bool Reject;
 internal FakeAir(AirUnit info,int channel,List<AirParam> plan){
   Identity=info;Values[AirTransaction.Pair(channel)]=0;
   string path=AirTransaction.Channel(channel);
   Values[path+"gate/mode"]=0;Values[path+"gate/keysrc"]=0;Values[path+"dyn/keysrc"]=0;
   foreach(var p in plan)Values[p.Path]=p.Tag=='i'?0:.25;
 }
 public AirUnit Info(){return Identity;}
 public double Read(string path,char tag){return Values[path];}
 public void Write(string path,char tag,double value){
   if(!Values.ContainsKey(path))throw new Exception("Unexpected field");
   Writes++;if(Writes==FailOnce)throw new IOException();
   if(!Reject)Values[path]=value;
 }
}
partial class Studio {
 static bool Stopped(Action run){
   try{run();return false;}catch(LinkException){return true;}
 }
 static Mic Port(string name,string pid){
   return new Mic{Id=pid,Name=name,Parent=@"USB\VID_1220&PID_"+pid+@"\UNIT1"};
 }
 void TargetChecks(string[] args){
   var connected=mics.Where(m=>Destination.Detect(m).Go).FirstOrDefault();
   if(connected!=null&&!mics.Any(m=>Destination.Detect(m).Go&&!MixerState.Eq(m.Parent,connected.Parent))){
     var local=Destination.Detect(connected);
     local.Validate(mics);
     Assert(local.Go,"Selected local device and input identity consistent");
     Console.WriteLine("Adapter "+connected.Adapter);
   }
   var mini=Port("My microphone","8FE4");var full=Port("GoXLR Mini","8FE0");
   var usb=Port("USB Mic (Scarlett 2i2)","9999");
   var regular=Destination.Detect(mini);var ten=Destination.Detect(full);
   Assert(regular.Kind==Family.Mini&&ten.Kind==Family.Full,"USB identity wins over display name");
   Assert(!Destination.Detect(new Mic{Name="GoXLR Mini",Id="u"}).Direct&&!Destination.Detect(usb).Direct,"Unsupported input has no implied hardware access");
   Assert(Stopped(()=>regular.Validate(new[]{usb})),"No write on disconnect");
   Assert(Stopped(()=>regular.Match(new MixerState{Kind=Family.Full})),"Block wrong official mixer");
   Assert(Stopped(()=>regular.Validate(new[]{mini,full})),"Block ambiguous simultaneous GoXLR units");
   regular.Validate(new[]{mini,new Mic{Id="sample",Name="Sample",Parent=mini.Parent}});
   Assert(BandFit.Map(new int[6],BandFit.Full).All(n=>n==0),"Flat ten-band profile");
   var eq=new[]{-4,3,-2,2,1,-1};
   foreach(var centers in new[]{BandFit.Full,BandFit.AirCenters(eq)}){
     var fit=BandFit.Map(eq,centers);
     var old=Filter.Bank(eq,48000);
     var converted=fit.Select((val,idx)=>new Filter(centers[idx],val,48000)).ToArray();
     double raw=0,error=0;
     for(int j=0;j<120;j++){
       double hz=40*Math.Pow(2,j/14.0),original=old.Sum(f=>f.Db(hz,48000));
       raw+=original*original;error+=Math.Pow(original-converted.Sum(f=>f.Db(hz,48000)),2);
     }
     Console.WriteLine("Mapped "+centers.Length+" bands: "+String.Join(",",fit)+" relative squared error "+(error/raw).ToString("0.00"));
     Assert(error<raw&&fit.All(n=>Math.Abs(n)<=9),"Bounded EQ approximation "+centers.Length);
   }
   var dsp=new Dynamics{GateOn=true,CompOn=true,V=new[]{-39,100,0,23,-20,8,3,11,9}};
   if(args.Length>1){
     var xml=MixerState.Read(args[1]);var converted=Export.Profile(args[1],eq,dsp,Family.Full);
     MixerState.SameInput(xml,converted);
     var live=converted.Root.Element("dspTreeMicProfile");var prev=xml.Root.Element("dspTreeMicProfile");
     var tenLevels=live.Attributes().Where(a=>a.Name.LocalName.StartsWith("MIC_EQ_")&&a.Name.LocalName.EndsWith("_GAIN")).ToArray();
     Assert(tenLevels.Length==10&&tenLevels.Select(a=>Int32.Parse(a.Value)).SequenceEqual(BandFit.Map(eq,BandFit.Full)),"Full profile writes ten hardware EQ bands");
     Assert(live.Attributes().Where(a=>a.Name.LocalName.StartsWith("MIC_MINI_EQ_")).All(a=>a.Value==prev.Attribute(a.Name).Value),"Full keeps Mini fields intact");
     Assert((int)live.Attribute("MIC_COMP_RATIO")==8&&(int)live.Attribute("MIC_GATE_THRESOLD")==-39,"Full gate and compressor mapping");
     Assert(Export.Calibration(args[1],Family.Full).Root.Element("dspTreeMicProfile").Attributes().Where(a=>a.Name.LocalName.StartsWith("MIC_EQ_")&&a.Name.LocalName.EndsWith("_GAIN")).All(a=>a.Value=="0"),"Full calibration neutral");
   }
   var id=IPAddress.Parse("192.168.20.34");var mask=IPAddress.Parse("255.255.255.0");
   Assert(AirWire.Peer(id,mask,IPAddress.Parse("192.168.20.2"))&&!AirWire.Peer(id,mask,IPAddress.Parse("192.168.20.255"))&&!AirWire.Peer(id,mask,IPAddress.Parse("10.2.1.1"))&&!AirWire.Local(IPAddress.Parse("8.8.8.8")),"Local-only subnet and unicast guards");
   Assert(Osc.Decode(new byte[8])==null&&Osc.Decode(Osc.Packet("/test",'f',Double.NaN))==null&&Osc.Decode(new byte[9])==null,"Malformed OSC blocked");
   var bytes=Osc.Packet("/t",'f',.5);
   Assert(bytes.Length==12&&bytes[8]==0x3f&&bytes[9]==0&&Osc.Decode(bytes).Number==.5,"OSC float alignment and endian");
   foreach(string model in AirUnit.Models){
     var resp=Osc.Decode(Osc.Packet("/xinfo",'s',0,id.ToString(),"Desk",model,"1.2"));
     var unit=AirUnit.Parse(id,resp);
     Assert(unit!=null&&unit.Model==model&&AirUnit.Parse(IPAddress.Loopback,resp)==null,"Identity "+model);
   }
   Assert(AirUnit.Parse(id,Osc.Decode(Osc.Packet("/xinfo",'s',0,id.ToString(),"Desk","OTHER","1.2")))==null,"Refuse unknown replies");
   var air=new AirUnit{Address=id,Name="Desk",Model="XR18",Firmware="1.2"};
   var dest=Destination.Network(usb,air,4);
   var plan=AirTransaction.Plan(4,eq,dsp);
   Assert(plan.All(p=>p.Path.StartsWith("/ch/04/")&&p.Valid(p.Value))&&plan.Select(p=>p.Path).Distinct().Count()==plan.Count,"Only selected input channel addressed");
   Assert(plan.Count(x=>x.Path.Contains("/eq/"))==17&&plan.Any(x=>x.Path.EndsWith("/gate/thr"))&&plan.Any(x=>x.Path.EndsWith("/dyn/ratio")&&x.Value==5),"Four PEQ bands and calibrated dynamics");
   Assert(AirTransaction.Plan(4,eq,new Dynamics()).All(p=>p.Path.Contains("/eq/")),"Excluded sections untouched");
   Assert(Stopped(()=>Destination.Network(usb,air,0))&&Stopped(()=>Destination.Network(usb,air,17)),"Require valid channel");
   var op=new MixerLink{Target=dest,Report=s=>{}};
   var fake=new FakeAir(air,4,plan);
   var initial=fake.Values.ToArray();
   var snap=AirTransaction.Apply(fake,dest,eq,dsp,null,op);
   Assert(op.Requested&&snap.After.All(p=>p.Near(fake.Values[p.Path])),"Confirmed simulated channel apply");
   fake.Values[plan[0].Path]=1;int before=fake.Writes;
   Assert(Stopped(()=>AirTransaction.Apply(fake,dest,eq,dsp,snap,op))&&fake.Writes==before,"No undo over another operator's change");
   fake.Values[plan[0].Path]=snap.After[0].Value;
   AirTransaction.Apply(fake,dest,eq,dsp,snap,op);
   Assert(initial.All(entry=>fake.Values[entry.Key]==entry.Value),"Restore snapshot by channel");
   fake=new FakeAir(air,4,plan);fake.Values[AirTransaction.Pair(4)]=1;
   Assert(Stopped(()=>AirTransaction.Apply(fake,dest,eq,dsp,null,op))&&fake.Writes==0,"Block linked stereo pairs");
   fake=new FakeAir(air,4,plan);fake.Identity=new AirUnit{Model="MR18",Address=id,Name="Other"};
   Assert(Stopped(()=>AirTransaction.Apply(fake,dest,eq,dsp,null,op))&&fake.Writes==0,"Refuse replacement mixer");
   fake=new FakeAir(air,4,plan){FailOnce=4};
   Assert(Stopped(()=>AirTransaction.Apply(fake,dest,eq,dsp,null,op))&&initial.All(entry=>fake.Values[entry.Key]==entry.Value),"Rollback interrupted channel write");
   fake=new FakeAir(air,4,plan){Reject=true};
   Assert(Stopped(()=>AirTransaction.Apply(fake,dest,eq,dsp,null,op)),"No success on mismatched readback");
   CheckDatagrams(usb,eq,dsp,plan);
   var cableIn=new Mic{Name="CABLE Input (VB-Audio Virtual Cable)",Adapter="VB-Audio Virtual Cable",Id="i",Parent="ROOT-MEDIA"};
   var cableOut=new Mic{Name="CABLE Output (VB-Audio Virtual Cable)",Adapter="VB-Audio Virtual Cable",Id="o",Parent="ROOT-MEDIA"};
   var pair=CablePair.Match(usb,new[]{cableOut},new[]{cableIn});
   Assert(pair!=null&&pair.Render==cableIn&&pair.Return==cableOut,"Detect matching virtual cable playback/capture pair");
   Assert(CablePair.Match(usb,new[]{cableOut},new[]{mini})==null&&CablePair.Match(cableOut,new[]{cableOut},new[]{cableIn})==null,"No speaker fallback or self-loop");
   Assert(CablePair.Match(usb,new[]{cableOut},new[]{cableIn,cableIn})==null,"Reject ambiguous cable route");
   var liveProc=new LiveFilter(eq,dsp,48000);
   float mx=0;for(int k=0;k<48000;k++)mx=Math.Max(mx,Math.Abs(liveProc.Run((float)Math.Sin(2*Math.PI*k*150/48000))));
   Assert(mx>.2&&mx<.98&&!Single.IsNaN(liveProc.Run(Single.NaN)),"Live DSP active with soft output ceiling");
   ShowCable(usb,pair);Shot("cable");Dismiss();ShowCable(usb,null);Shot("no-cable");Dismiss();
   var saved=mics;string prior=device;
   mics=new List<Mic>{usb};device=usb.Id;Results();Shot("unsupported");DeviceOptions();Shot("device");Dismiss();
   AirDialog();Shot("network");Dismiss();
   linked=dest;Results();Shot("netresult");DeviceOptions();Shot("netdevice");Dismiss();
   LinkSuccess(new Recall{Air=snap,Target=dest},false,dsp);Shot("applied-air");Dismiss();
   linked=null;mics=saved;device=prior;Results();
 }
 static void CheckDatagrams(Mic source,int[] eq,Dynamics d,List<AirParam> plan){
   var unit=new AirUnit{Address=IPAddress.Loopback,Model="MR18",Name="Test",Firmware="1.0"};
   var target=Destination.Network(source,unit,4);
   using(var server=new UdpClient(new IPEndPoint(IPAddress.Loopback,0))){
     var fake=new FakeAir(unit,4,plan);var start=fake.Values.ToArray();
     var worker=new Thread(delegate(){
       try{
         for(;;){
           var remote=new IPEndPoint(IPAddress.Any,0);
           var query=Osc.Decode(server.Receive(ref remote));if(query==null)continue;
           if(query.Tag!=' '){fake.Write(query.Path,query.Tag,query.Number);continue;}
           byte[] reply;
           if(query.Path=="/xinfo")reply=Osc.Packet(query.Path,'s',0,"127.0.0.1","Test","MR18","1.0");
           else{var p=plan.FirstOrDefault(v=>v.Path==query.Path);reply=Osc.Packet(query.Path,p==null?'i':p.Tag,fake.Values[query.Path]);}
           server.Send(reply,reply.Length,remote);
         }
       }catch(ObjectDisposedException){}catch(SocketException){}
     });
     worker.IsBackground=true;worker.Start();
     using(var local=new AirWire(((IPEndPoint)server.Client.LocalEndPoint).Port)){
       var op=new MixerLink{Target=target,Report=x=>{}};
       var snap=AirTransaction.Apply(local,target,eq,d,null,op);
       AirTransaction.Apply(local,target,eq,d,snap,op);
       Assert(fake.Writes>0&&start.All(p=>fake.Values[p.Key]==p.Value),"OSC UDP loopback apply, readback, undo");
     }
     server.Close();worker.Join(500);
   }
 }
}
}
#endif
