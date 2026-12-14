#if LAB
using System;
using System.Linq;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.IO;
using System.Collections.Generic;

namespace Nabra {
partial class Studio {
 void Shot(string file){
   root.Measure(new Size(W,H));root.Arrange(new Rect(0,0,W,H));root.UpdateLayout();
   var bmp=new RenderTargetBitmap(W,H,96,96,PixelFormats.Pbgra32);bmp.Render(root);
   var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
   using(var st=File.Create(file+".png"))enc.Save(st);
   foreach(TextBlock t in AllText(root)){
     if(t.IsVisible&&t.ActualHeight>0){
       double h=t.ActualHeight;t.Height=Double.NaN;t.Measure(new Size(t.Width,1000));
       if(t.DesiredSize.Height>h+2)Console.WriteLine("Overflow: "+t.Text+" "+t.DesiredSize.Height+"/"+h);
       t.Height=h;
     }
   }
 }
 IEnumerable<TextBlock> AllText(DependencyObject parent){
   for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
     var ch=VisualTreeHelper.GetChild(parent,i);if(ch is TextBlock)yield return (TextBlock)ch;
     foreach(var t in AllText(ch))yield return t;
   }
 }
 static void Assert(bool ok,string desc){if(!ok)throw new Exception(desc);Console.WriteLine("PASS "+desc);}
 static Measure Fake(int rate,double scale,int mode,bool clip){
   var m=new Measure(rate,clip?5:0);var random=new Random(44);
   for(int i=0;i<rate*4;i++){
     double t=(double)i/rate;double x=scale*(.02*(random.NextDouble()-.5));
     if(mode==1)x+=i%5303<121?.10*scale*(random.NextDouble()-.5):0;
     if(mode==2&&t>.25&&t<3.7&&t%1.15<.86){
       double a=t*2*Math.PI*(146+4*Math.Sin(t*3));
       x+=scale*(.68*Math.Sin(a)+.48*Math.Sin(a*3)+.15*Math.Sin(a*11)+.08*Math.Sin(a*22))*(.67+.23*Math.Cos(t*11));
     }
     m.Push((float)x);
   }
   return m;
 }
 void Check(string[] args){
   string path=Path.GetFullPath(args[0]);Directory.CreateDirectory(path);Directory.SetCurrentDirectory(path);
   try{
     var list=Mic.List();Console.WriteLine("Input endpoints: "+list.Count);
     foreach(var mic in list)Console.WriteLine(mic.Name+" => "+Destination.Detect(mic).Kind);
     Shot("home");PrepareMini();Shot("calibration");Dismiss();Help();Shot("help");Dismiss();
     tone=2;Home();Shot("games");tone=0;
     Assert(TestPlan().Sum(i=>Capture.Seconds[i]+Capture.Prep[i])==52,"Full plan 52 s");
     Header(1);TestUI(TestPlan());
     for(int i=0;i<135;i++)TestStep(2,6,-24+11*Math.Sin(i/6.4)+8*Math.Sin(i*2.1),18700,36);
     Shot("test");TestStep(4,6,-33,41000,52);Shot("soft");TestStep(5,5,-11,47500,52);Shot("loud");
     Manual();Shot("manual");page=1;Results();Shot("manual-gate");page=2;Results();Shot("manual-comp");
     foreach(int rate in new[]{16000,44100,48000,96000}){
       var silent=Fake(rate,0,0,false);var normal=Fake(rate,.16,2,true);var quiet=Fake(rate,.065,2,true);var keys=Fake(rate,.048,1,false);
       Assert(!silent.Valid(-100)&&!keys.Valid(-66),"Rejected silence and key pulses "+rate);
       Assert(normal.Valid(-65)&&quiet.Valid(-65),"Accepted speech-like controls "+rate);
       var set=new Reading{M=new[]{silent,keys,normal,quiet}};
       for(int k=0;k<6;k++)if(set.Recommend(k).Any(i=>i<-7||i>5))throw new Exception("Gain range");
       int[] geq=set.Recommend(0);
       Console.WriteLine("Preset: "+string.Join(",",geq));
       using(var ms=Filter.Wav(normal,geq,true))Assert(ms.Length==44+normal.Size*2,"Wave format "+rate);
       if(rate==48000){reading=set;}else{set.Clear();Assert(normal.Clip==null,"Clear samples");}
     }
     var pre= Dynamics.Fit(reading);
     Assert(!pre.RoomKnown&&pre.Conservative&&pre.V[0]<=pre.Soft-6,"Gated silence uses conservative speech estimate");
     reading.Clear();
     DynamicsChecks(args);
     NewMix();Shot("results");LinkChecks(path);TargetChecks(args);
     page=1;Results();Shot("gate");DynamicsHelp();Shot("gate-help");Dismiss();
     int before=chain.V[3];controls[3].Value=21;Assert(chain.V[3]==21&&units[3].Text=="300 ms","Gate UI index and release time");
     page=2;Results();Shot("comp");DynamicsHelp();Shot("comp-help");Dismiss();
     controls[5].Value=8;Assert(chain.Ratio==3.2&&chain.V[3]==21,"Compressor UI and tab persistence");
     chain.Restore(originalChain,1);Assert(chain.V[3]==before&&chain.V[5]==8,"Independent reset");
     page=0;Results();
     using(var im=File.Create("share.png"))DrawCard(im);
     var note=Export.Report(reading,gains,tone,chain);
     Assert(note.Contains("7800 Hz")&&!note.Contains("TC-HELICON"),"Anonymous text output");
     sliders[3].Value=5;Assert(gains[3]==5,"Slider binding");
     Details();Shot("details");Dismiss();SaveOptions();Shot("save");Dismiss();
     if(args.Length>1){
       string file=args[1];var original=System.Xml.Linq.XDocument.Load(file);
       var d=Export.Mini(file,gains);d.Save("check-profile.goxlrMicProfile");var target=System.Xml.Linq.XDocument.Load("check-profile.goxlrMicProfile");
       var old=original.Root.Element("dspTreeMicProfile");var now=target.Root.Element("dspTreeMicProfile");
       var prev=old.Attributes().Where(v=>!v.Name.LocalName.StartsWith("MIC_MINI_EQ_")).Select(v=>v.ToString());
       var curr=now.Attributes().Where(v=>!v.Name.LocalName.StartsWith("MIC_MINI_EQ_")).Select(v=>v.ToString());
       Assert(prev.SequenceEqual(curr)&&original.Root.Element("setupTreeMicProfile").ToString()==target.Root.Element("setupTreeMicProfile").ToString(),"Gain and non-EQ parameters preserved");
       Assert(now.Attribute("MIC_MINI_EQ_1KHZ_GAIN").Value=="5","EQ export");
     }
     reading.Clear();
     var speech1=Fake(48000,.16,2,false);
     var noKeys=new Reading{M=new[]{Fake(48000,0,0,false),null,speech1,null}};
     Assert(noKeys.Measured&&noKeys.Recommend(3).Length==6,"Single distance with keyboard excluded");
     var silent2=Fake(48000,0,0,false);
     var none=new Reading{M=new[]{silent2,null,silent2,silent2}};
     Assert(!none.Measured&&none.Recommend(3).SequenceEqual(Tone.All[3].Gains),"Silence fallback");
     var bad=Path.Combine(path,"wrong.xml");File.WriteAllText(bad,"<NotAProfile/>");
     bool failed=false;try{Export.Mini(bad,gains);}catch(InvalidDataException){failed=true;}
     Assert(failed,"Reject incompatible profiles");
     var center=new Filter(1600,6,48000);Assert(Math.Abs(center.Db(1600,48000)-6)<0.01,"Peak center gain");
     var dry=Filter.Wav(readingForTest(),gains,false);
     var fx=Filter.Wav(readingForTest(),gains,true);
     Assert(!dry.ToArray().SequenceEqual(fx.ToArray()),"A/B filters have distinct output");
     dry.Dispose();fx.Dispose();
     mics.Clear();Home();Shot("no-input");
     Console.WriteLine("DONE");
   }catch(Exception ex){Console.WriteLine(ex.ToString());Environment.ExitCode=1;}
 }
 static RowKey StubKey(int y,int end){
   var key=new RowKey{Width=170,Height=21,End=end,Y=y,Mask=new bool[170*21]};
   for(int k=2;k<=end;k++)
     for(int i=4;i<11;i++){key.Mask[k*21+i]=true;key.Ink++;}
   return key;
 }
 void LinkChecks(string path){
   var folder=Path.Combine(path,"fixture-"+Guid.NewGuid().ToString("N"));
   Directory.CreateDirectory(folder);
   string file=Path.Combine(folder,"Live"+MixerState.Ext);
   string cfg=Path.Combine(folder,"fixture.settings");
   var xml=XDocument.Parse("<MicProfileTree><setupTreeMicProfile MIC_TYPE='0' DYNAMIC_MIC_GAIN='1048576'/></MicProfileTree>");
   MixerLink.WriteNew(file,xml);
   string original=MixerState.Hash(file);
   Func<string,string,XElement> val=(k,v)=>new XElement("VALUE",new XAttribute("name",k),new XAttribute("val",v));
   var dirty=val("isMicProfileDirty","0");var deviceID=val("connectedProdID","36836");
   var full=val("LastLoadedMicProfileFullPath",file);var filename=val("LastLoadedMicProfile",Path.GetFileName(file));
   var settings=new XElement("PROPERTIES",val("micProfilesPath",folder),filename,full,dirty,deviceID);
   settings.Save(cfg);
   var state=MixerState.Parse(cfg);
   Assert(state.Digest==original&&state.Source==file,"Read active Mini from local fixture");
   Action<XElement,string,string> reject=(field,invalid,why)=>{
     var attr=field.Attribute("val");string saved=attr.Value;
     attr.Value=invalid;settings.Save(cfg);bool caught=false;
     try{MixerState.Parse(cfg);}catch(LinkException){caught=true;}
     attr.Value=saved;settings.Save(cfg);Assert(caught,why);
   };
   reject(dirty,"1","Do not replace unsaved work");
   reject(deviceID,"777","Reject unsupported hardware");
   deviceID.SetAttributeValue("val","36832");settings.Save(cfg);
   Assert(MixerState.Parse(cfg).Kind==Family.Full,"Recognize GoXLR Full product");
   deviceID.SetAttributeValue("val","36836");settings.Save(cfg);
   reject(full,Path.Combine(folder,"Wrong"+MixerState.Ext),"Detect active path mismatch");
   reject(filename,"..\\Live"+MixerState.Ext,"Reject profile traversal");
   bool blocked=false;
   try{MixerLink.WriteNew(file,xml);}catch(IOException){blocked=true;}
   Assert(blocked&&MixerState.Hash(file)==original,"Never overwrite a saved mic profile");
   string added=MixerLink.UniqueName(folder)+MixerState.Ext;
   MixerLink.WriteNew(added,xml);
   Assert(added!=MixerLink.UniqueName(folder)+MixerState.Ext,"Profile names avoid collisions");
   var alternate=new XDocument(xml);alternate.Root.Element("setupTreeMicProfile").SetAttributeValue("MIC_TYPE",2);
   blocked=false;try{MixerState.SameInput(xml,alternate);}catch(LinkException){blocked=true;}
   Assert(blocked,"Reject a mic input change");
   alternate=new XDocument(xml);alternate.Root.Element("setupTreeMicProfile").SetAttributeValue("DYNAMIC_MIC_GAIN",0);
   blocked=false;try{MixerState.SameInput(xml,alternate);}catch(LinkException){blocked=true;}
   Assert(blocked,"Reject a preamp change");
   xml.Root.SetAttributeValue("version",2);xml.Save(file);
   Assert(!state.Same(MixerState.Parse(cfg)),"Detect external changes to an existing profile");
   RowKey longer=StubKey(674,136),target=StubKey(674,110),other=StubKey(703,54);
   var first=new RowSet{longer,other};var second=new RowSet{target,other};
   Assert(second.Difference(first)==target,"Recognize a single changed suffix");
   Assert(first.Difference(first)==null&&second.Difference(new RowSet{longer})==null,"Reject stale and partial profile lists");
   Assert(second.Difference(new RowSet{other,longer})==null,"Reject reordering");
   Assert(new RowSet{target,StubKey(730,110)}.Locate(target)==-1,"Reject ambiguous names");
   var replaced=StubKey(674,110);
   for(int k=0;k<400;k++)replaced.Mask[k]=false;
   Assert(new RowSet{replaced,other}.Difference(first)==null,"Reject a different prefix");
   var mock=new Recall{Before=state,After=new MixerState{Source=added}};
   LinkSuccess(mock,false,chain);Shot("apply");Dismiss();
   LinkSuccess(mock,true,chain);Shot("undo");Dismiss();
 }
 void DynamicsChecks(string[] args){
   var normal=Fake(48000,.17,2,true);var distant=Fake(48000,.085,2,true);
   var soft=Fake(48000,.055,2,true);var loud=Fake(48000,.35,2,true);
   var room=Fake(48000,.055,0,false);var noisy=Fake(48000,.28,0,false);
   var keys=Fake(48000,.069,1,false);
   var baseline=new Reading{M=new[]{room,null,normal,distant,soft,loud}};
   var b=Dynamics.Fit(baseline);
   var n=Dynamics.Fit(new Reading{M=new[]{noisy,null,normal,distant,soft,loud}});
   var shortTest=Dynamics.Fit(new Reading{M=new[]{room,null,normal,null,null,null}});
   reading=new Reading{M=new[]{room,keys,normal,distant,soft,loud}};
   var d=Dynamics.Fit(reading);
   Console.WriteLine("Quiet "+b.Text()+"\nNoise "+n.Text()+"\nFull "+d.Text()+"\nReduced "+shortTest.Text());
   Assert(b.GateOn&&d.GateOn&&d.CompOn&&d.RoomKnown,"Enabled from valid tests");
   Assert(n.V[0]>b.V[0]&&d.V[0]>b.V[0],"Room and keyboard independently affect gate");
   Assert(d.V[0]<=d.Soft-6&&d.V[0]>d.Keys,"Protect quiet speech against measured keyboard");
   Assert(d.Ratio>shortTest.Ratio&&d.V[4]!=shortTest.V[4],"Compression reacts to dynamics");
   Assert(d.Compressed(d.Strong)-d.Compressed(d.Soft)<d.Spread,"Effective gain reduction");
   var overlap=Dynamics.Fit(new Reading{M=new[]{room,Fake(48000,1,1,false),normal,distant,soft,loud}});
   Assert(overlap.KeyOverlap&&overlap.V[0]<=overlap.Soft-6,"Loud keyboard does not force gate above speech");
   var hot=Dynamics.Fit(new Reading{M=new[]{room,null,normal,null,soft,Fake(48000,1.75,2,false)}});
   Assert(!hot.CompOn&&hot.Clipped,"Clipped input not auto-compressed");
   var failedSoft=Dynamics.Fit(new Reading{M=new[]{room,null,normal,null,Fake(48000,0,0,false),loud}});
   Assert(failedSoft.WeakMiss&&failedSoft.Conservative,"Missing soft stage handled");
   var missing=Dynamics.Fit(new Reading());
   Assert(!missing.GateOn&&!missing.CompOn,"No unrequested dynamics in manual mode");
   for(int i=0;i<9;i++)Assert(d.V[i]>=Dynamics.Min[i]&&d.V[i]<=Dynamics.Max[i],"Profile parameter "+i+" in range");
   var all=d.Duplicate();all.V=new[]{-39,100,0,23,-20,8,3,11,9};
   Assert(all.Unit(2)=="10 ms"&&all.Unit(3)=="400 ms"&&all.Unit(5)=="3.2:1"&&all.Unit(6)=="4 ms"&&all.Unit(7)=="140 ms","Known GoXLR profile mapping");
   var proc=new DynamicsProcessor(all,48000);
   double gated=0;for(int j=0;j<4800;j++)gated=proc.Gate(.0002);
   Assert(gated<1e-7,"Gate closes on noise");
   for(int j=0;j<4800;j++)gated=proc.Gate(.12);
   Assert(gated>.11,"Speech opens gate");
   for(int j=0;j<48000;j++)gated=proc.Gate(.0002);
   Assert(gated<1e-6,"Smooth gate release");
   double after=0;
   for(int j=0;j<48000;j++)after=proc.Compress(.5);
   Assert(Math.Abs(20*Math.Log10(after)-all.Compressed(20*Math.Log10(.5)))<.05,"Static curve matches settled preview");
   var eq0=new int[6];
   using(var dry=Filter.Wav(normal,eq0,false,d))
   using(var wet=Filter.Wav(normal,eq0,true,d))Assert(!dry.ToArray().SequenceEqual(wet.ToArray()),"Audible dynamics independent of equalizer");
   if(args.Length>1){
     var eq=reading.Recommend(0);
     var x=Export.Mini(args[1],eq,all);
     var from=System.Xml.Linq.XDocument.Load(args[1],System.Xml.Linq.LoadOptions.PreserveWhitespace);
     var clean=Export.Calibration(args[1]);var flat=clean.Root.Element("dspTreeMicProfile");
     Assert(flat.Attribute("MIC_GATE_ENABLE").Value=="0"&&flat.Attribute("MIC_GATE_ATTEN").Value=="0"&&flat.Attribute("MIC_COMP_RATIO").Value=="0"&&flat.Attribute("MIC_COMP_MAKEUPGAIN").Value=="0"&&flat.Attributes().Where(a=>a.Name.LocalName.StartsWith("MIC_MINI_EQ_")&&a.Name.LocalName.EndsWith("_GAIN")).All(a=>a.Value=="0"),"Neutral calibration profile");
     Assert(System.Xml.Linq.XNode.DeepEquals(clean.Root.Element("setupTreeMicProfile"),from.Root.Element("setupTreeMicProfile")),"Preserve calibration hardware setup");
     var setup=x.Root.Element("setupTreeMicProfile");
     Assert( System.Xml.Linq.XNode.DeepEquals(setup,from.Root.Element("setupTreeMicProfile")),"Mic input and preamp untouched in full export");
     var dsp=x.Root.Element("dspTreeMicProfile");
     Assert(dsp.Attribute("MIC_GATE_THRESOLD").Value=="-39"&&dsp.Attribute("MIC_GATE_RELEASE").Value=="23"&&dsp.Attribute("MIC_COMP_RATIO").Value=="8"&&dsp.Attribute("MIC_COMP_MAKEUPGAIN").Value=="9","Full GoXLR dynamics export");
     for(int mask=0;mask<4;mask++){
       var setting=all.Duplicate();setting.GateOn=(mask&1)!=0;setting.CompOn=(mask&2)!=0;
       var target=Export.Mini(args[1],eq,setting).Root.Element("dspTreeMicProfile");
       var prev=from.Root.Element("dspTreeMicProfile");
       foreach(var attr in target.Attributes()){
         string key=attr.Name.LocalName;
         bool changed=key.StartsWith("MIC_MINI_EQ_")||(key.StartsWith("MIC_GATE_")&&setting.GateOn)||(key.StartsWith("MIC_COMP_")&&setting.CompOn);
         if(!changed&&(prev.Attribute(key)==null||prev.Attribute(key).Value!=attr.Value))throw new Exception("Unexpected field: "+key);
       }
       string report=Export.Report(reading,eq,0,setting);
       Assert(report.Contains("Threshold -39 dB")==setting.GateOn&&report.Contains("Ratio 3.2:1")==setting.CompOn,"Export flags "+mask);
     }
   }
 }
 static Measure readingForTest(){return Fake(48000,.09,2,true);}
}
}
#endif
