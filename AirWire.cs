using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Diagnostics;

namespace Nabra {
// OSC subset used by the X AIR / M AIR channel controls.
sealed class AirUnit {
 internal string Model,Name,Firmware;
 internal IPAddress Address;
 internal static readonly string[] Models={"XR12","XR16","XR18","X18","MR12","MR18"};
 internal int Limit{get{return Model.EndsWith("12")?4:Model=="XR16"?8:16;}}
 internal bool Same(AirUnit b){return b!=null&&Model==b.Model&&Name==b.Name&&Firmware==b.Firmware&&Address.Equals(b.Address);}
 public override string ToString(){return Model+"   •   "+Address.ToString()+"   •   "+Name;}
 internal static AirUnit Parse(IPAddress src,Osc msg){
   if(msg==null||msg.Path!="/xinfo"||msg.Text==null||msg.Text.Length<4||msg.Text[0]!=src.ToString())return null;
   string model=msg.Text[2].Trim().ToUpperInvariant();
   if(!Models.Contains(model)||msg.Text[1].Length>64||msg.Text[1].Any(Char.IsControl)||String.IsNullOrWhiteSpace(msg.Text[3]))return null;
   return new AirUnit{Address=src,Name=msg.Text[1],Model=model,Firmware=msg.Text[3]};
 }
}
sealed class Osc {
 internal string Path;
 internal string[] Text;
 internal char Tag;
 internal double Number;
 static void Put(Stream w,string s){
   byte[] data=Encoding.UTF8.GetBytes(s);w.Write(data,0,data.Length);w.WriteByte(0);
   while(w.Position%4!=0)w.WriteByte(0);
 }
 static string Get(byte[] data,ref int pos){
   if(pos>=data.Length)throw new InvalidDataException();
   int end=Array.IndexOf(data,(byte)0,pos);
   if(end<0||end-pos>255)throw new InvalidDataException();
   string s=Encoding.UTF8.GetString(data,pos,end-pos);pos=(end+4)&~3;
   return s;
 }
 internal static byte[] Packet(string address,char tag=' ',double number=0,params string[] text){
   using(var mem=new MemoryStream()){
     Put(mem,address);
     if(tag=='s'){Put(mem,","+new String('s',text.Length));foreach(string s in text)Put(mem,s);}
     else if(tag==' ')Put(mem,",");
     else{
       Put(mem,","+tag);byte[] bits=tag=='i'?BitConverter.GetBytes((int)number):BitConverter.GetBytes((float)number);
       if(BitConverter.IsLittleEndian)Array.Reverse(bits);mem.Write(bits,0,4);
     }
     return mem.ToArray();
   }
 }
 internal static Osc Decode(byte[] data){
   if(data==null||data.Length<8||data.Length>4096||data.Length%4!=0)return null;
   try{
     int pos=0;var m=new Osc();m.Path=Get(data,ref pos);
     if(!m.Path.StartsWith("/"))return null;
     string tags=Get(data,ref pos);
     if(tags==","&&pos==data.Length){m.Tag=' ';return m;}
     if(tags==",i"||tags==",f"){
       if(pos+4!=data.Length)return null;
       var bits=new byte[4];Buffer.BlockCopy(data,pos,bits,0,4);if(BitConverter.IsLittleEndian)Array.Reverse(bits);
       m.Tag=tags[1];m.Number=m.Tag=='i'?(double)BitConverter.ToInt32(bits,0):BitConverter.ToSingle(bits,0);
       return Double.IsNaN(m.Number)||Double.IsInfinity(m.Number)?null:m;
     }
     if(tags.Length<=1||tags.Length>17||tags[0]!=','||tags.Skip(1).Any(c=>c!='s'))return null;
     m.Tag='s';m.Text=new string[tags.Length-1];
     for(int i=0;i<m.Text.Length;i++)m.Text[i]=Get(data,ref pos);
     return pos==data.Length?m:null;
   }catch(InvalidDataException){return null;}
 }
}
interface IAir {
 AirUnit Info();
 double Read(string path,char tag);
 void Write(string path,char tag,double value);
}
sealed class AirWire:IAir,IDisposable {
 const int Port=10024;
 readonly UdpClient socket;
 readonly IPAddress address;
 internal static bool Local(IPAddress ip){
   if(ip==null||ip.AddressFamily!=AddressFamily.InterNetwork)return false;
   byte[] b=ip.GetAddressBytes();
   return b[0]==10||b[0]==192&&b[1]==168||b[0]==172&&b[1]>=16&&b[1]<=31||b[0]==169&&b[1]==254;
 }
 internal static bool Peer(IPAddress own,IPAddress mask,IPAddress guest){
   if(!Local(own)||!Local(guest)||own.Equals(guest)||mask==null)return false;
   byte[] a=own.GetAddressBytes(),b=guest.GetAddressBytes(),n=mask.GetAddressBytes();
   bool host=false,notAll=false;
   for(int j=0;j<4;j++){
     if((a[j]&n[j])!=(b[j]&n[j]))return false;
     host|=(b[j]&~n[j])!=0;notAll|=(b[j]|n[j])!=255;
   }
   return host&&notAll;
 }
 static IEnumerable<UnicastIPAddressInformation> Interfaces(){
   foreach(var adapter in NetworkInterface.GetAllNetworkInterfaces()){
     if(adapter.OperationalStatus!=OperationalStatus.Up||
      (adapter.NetworkInterfaceType!=NetworkInterfaceType.Wireless80211&&adapter.NetworkInterfaceType!=NetworkInterfaceType.Ethernet))continue;
     foreach(var nic in adapter.GetIPProperties().UnicastAddresses)
       if(Local(nic.Address)&&nic.IPv4Mask!=null&&nic.IPv4Mask.GetAddressBytes()[0]==255)yield return nic;
   }
 }
 // Called only by the user's network discovery button. One read-only
 // /xinfo query per local interface, no address sweep or background discovery.
 internal static List<AirUnit> Discover(string specific){
   IPAddress requested=null;
   if(!String.IsNullOrEmpty(specific)&&(!IPAddress.TryParse(specific,out requested)||!Local(requested)||requested.ToString()!=specific))
     throw new LinkException("أدخل عنوان IPv4 محليًا مثل 192.168.1.20 أو اتركه فارغًا للبحث.");
   var results=new List<AirUnit>();var msg=Osc.Packet("/xinfo");var receivers=new List<UdpClient>();
   try{
     foreach(var nic in Interfaces()){
       if(requested!=null&&!Peer(nic.Address,nic.IPv4Mask,requested))continue;
       UdpClient sock=null;
       try{
         sock=new UdpClient(new IPEndPoint(nic.Address,0));sock.EnableBroadcast=true;
         byte[] dst=nic.Address.GetAddressBytes(),mask=nic.IPv4Mask.GetAddressBytes();
         for(int i=0;i<4;i++)dst[i]=(byte)(dst[i]|(255-mask[i]));
         sock.Send(msg,msg.Length,new IPEndPoint(requested??new IPAddress(dst),Port));
         receivers.Add(sock);
       }catch(SocketException){if(sock!=null)sock.Close();}
     }
     if(receivers.Count==0)throw new LinkException("تأكد من الاتصال بنفس شبكة المكسر ومن عنوانه المحلي.");
     var timer=Stopwatch.StartNew();
     while(timer.ElapsedMilliseconds<1500){
       foreach(var sock in receivers){
         if(sock.Available==0)continue;
         var src=new IPEndPoint(IPAddress.Any,0);
         try{
           var data=sock.Receive(ref src);
           if(src.Port!=Port||!Local(src.Address)||(requested!=null&&!requested.Equals(src.Address)))continue;
           if(!Interfaces().Any(n=>Peer(n.Address,n.IPv4Mask,src.Address)))continue;
           var found=AirUnit.Parse(src.Address,Osc.Decode(data));
           if(found!=null&&!results.Any(k=>k.Address.Equals(found.Address)))results.Add(found);
         }catch(SocketException){}
       }
       System.Threading.Thread.Sleep(12);
     }
     return results;
   }finally{foreach(var sock in receivers)sock.Close();}
 }
#if LAB
 internal AirWire(int loopbackPort){
   address=IPAddress.Loopback;socket=new UdpClient(new IPEndPoint(address,0));
   socket.Connect(address,loopbackPort);socket.Client.ReceiveTimeout=200;
 }
#endif
 internal AirWire(AirUnit unit){
   address=unit.Address;
   var nic=Interfaces().FirstOrDefault(n=>Peer(n.Address,n.IPv4Mask,address));
   if(nic==null)throw new LinkException("المكسر غير موجود على نفس الشبكة المحلية. أعد ربطه.");
   socket=new UdpClient(new IPEndPoint(nic.Address,0));
   try{socket.Connect(address,Port);socket.Client.ReceiveTimeout=240;socket.Client.SendTimeout=240;}
   catch{socket.Close();throw;}
 }
 void Send(byte[] data){socket.Send(data,data.Length);}
 Osc Query(string path,char expected){
   var bytes=Osc.Packet(path);
   for(int retry=0;retry<3;retry++){
     for(int old=0;old<12&&socket.Available>0;old++){var dest=new IPEndPoint(IPAddress.Any,0);socket.Receive(ref dest);}
     Send(bytes);var clock=Stopwatch.StartNew();
     while(clock.ElapsedMilliseconds<245){
       var remote=new IPEndPoint(IPAddress.Any,0);
       try{
         Osc val=Osc.Decode(socket.Receive(ref remote));
         if(val!=null&&val.Path==path&&val.Tag==expected)return val;
       }catch(SocketException){break;}
     }
   }
   throw new LinkException("لم يصل رد صحيح من المكسر. تأكد من الشبكة والقناة.");
 }
 public AirUnit Info(){return AirUnit.Parse(address,Query("/xinfo",'s'));}
 public double Read(string path,char tag){return Query(path,tag).Number;}
 public void Write(string path,char tag,double value){Send(Osc.Packet(path,tag,value));}
 public void Dispose(){socket.Close();}
}
}
