using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;

namespace Popbeat {
 // Only a handful of scalar measurements cross this loopback connection.
 internal sealed class TabReceiver : IDisposable {
  internal string Url { get; private set; }
  internal string Error { get; private set; }
  internal volatile int Sensitivity = 56;
  internal event Action<long,double,double,double,bool> Sample;

  readonly string path = "/" + Guid.NewGuid().ToString("N") + "/";
  readonly Dictionary<string,byte[]> assets = new Dictionary<string,byte[]>();
  readonly HashSet<TcpClient> clients = new HashSet<TcpClient>();
  readonly object ordering = new object();
  readonly TcpListener server = new TcpListener(IPAddress.Loopback,0);
  readonly string origin,host;
  readonly Thread listener;
  volatile bool stopped;
  long lastStamp = -1, lastSeq = -1;

  internal TabReceiver() {
   Error = Url = "";
   try {
    foreach(string name in new[]{"tab.html","tab.js","meter.js","pulse.js"}) {
     using(var resource=Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) {
      if(resource==null) throw new FileNotFoundException(name);
      using(var ms=new MemoryStream()) {
       resource.CopyTo(ms);
       assets.Add(path+(name=="tab.html"?"":name),ms.ToArray());
      }
     }
    }
    server.ExclusiveAddressUse=true;
    server.Start(12);
    host=server.LocalEndpoint.ToString();
    origin="http://"+host;
    Url=origin+path;
    listener=new Thread(Accept){IsBackground=true,Name="Popbeat.TabReceiver"};
    listener.Start();
   } catch(Exception e) {
    Error=e is FileNotFoundException ? "缺少标签页连接文件" : "本机标签页服务未启动";
    Url="";
    Dispose();
   }
  }

  void Accept() {
   while(!stopped) {
    try {
     var client=server.AcceptTcpClient();
     lock(clients) {
      if(stopped||clients.Count>=12) { client.Close(); continue; }
      clients.Add(client);
     }
     ThreadPool.QueueUserWorkItem(Serve,client);
    } catch(SocketException) { if(!stopped)Thread.Sleep(60); }
      catch(ObjectDisposedException) { return; }
      catch(InvalidOperationException) { return; }
   }
  }

  internal static long NowMilliseconds() {
   return (DateTime.UtcNow.Ticks-621355968000000000L)/TimeSpan.TicksPerMillisecond;
  }

  // A status update may overtake an older fetch on a different connection.
  // Page reloads reset the counter, so sort by wall time before sequence.
  bool Submit(string body) {
   string[] parts=body.Split(',');
   if((parts.Length!=6 && parts.Length!=7) || (parts[5]!="0"&&parts[5]!="1"))return false;
   const NumberStyles integer=NumberStyles.None;
   var inv=CultureInfo.InvariantCulture;
   long seq,stamp;
   int queued=0;
   if(parts.Length==7 && (!int.TryParse(parts[6],integer,inv,out queued)||queued>180))return false;
   double force,level,bpm;
   if(!long.TryParse(parts[0],integer,inv,out seq)||
      !long.TryParse(parts[1],integer,inv,out stamp)||
      !double.TryParse(parts[2],NumberStyles.Float,inv,out force)||!(force>=0&&force<=1)||
      !double.TryParse(parts[3],NumberStyles.Float,inv,out level)||!(level>=0&&level<=1)||
      !double.TryParse(parts[4],NumberStyles.Float,inv,out bpm)||!(bpm>=0&&bpm<=260))return false;
   long now=NowMilliseconds();
   if(stamp<now-2000||stamp>now+500)return false;
   bool active=parts[5]=="1";
   lock(ordering) {
    if(stopped)return false;
    if(lastStamp>now+500)lastStamp=-1;
    if(stamp<lastStamp || (stamp==lastStamp && seq<=lastSeq))return true;
    lastStamp=stamp;
    lastSeq=seq;
    var handler=Sample;
    // Keep ordering on the send clock. Only beat timing includes time spent
    // waiting for Edge to deliver an AudioWorklet message to the page.
    if(handler!=null)handler(stamp-queued,active?force:0,active?level:0,active?bpm:0,active);
   }
   return true;
  }

  static string Line(Stream reader,ref int remaining) {
   var text=new StringBuilder();
   while(--remaining>0) {
    int c=reader.ReadByte();
    if(c==13) {
     if(reader.ReadByte()!=10)throw new IOException();
     return text.ToString();
    }
    if(c<32 && c!=9)throw new IOException();
    text.Append((char)c);
   }
   throw new IOException();
  }

  static void Respond(NetworkStream net,string status,string type,byte[] body,bool keep) {
   string reply="HTTP/1.1 "+status+"\r\nContent-Type: "+type+"; charset=utf-8\r\n"+
    "Content-Length: "+body.Length.ToString(CultureInfo.InvariantCulture)+"\r\n"+
    "Cache-Control: no-store\r\nReferrer-Policy: same-origin\r\nX-Content-Type-Options: nosniff\r\n"+
    "Cross-Origin-Resource-Policy: same-origin\r\nX-Frame-Options: DENY\r\n"+
    "Permissions-Policy: camera=(), microphone=(), display-capture=(self)\r\n"+
    "Content-Security-Policy: default-src 'none'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'; "+
    "script-src 'self'; worker-src 'self'; connect-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:\r\n"+
    "Connection: "+(keep?"keep-alive":"close")+"\r\n\r\n";
   byte[] h=Encoding.ASCII.GetBytes(reply);
   net.Write(h,0,h.Length);
   if(body.Length>0)net.Write(body,0,body.Length);
  }

  static bool Fail(NetworkStream net,string status) {
   Respond(net,status,"text/plain",new byte[0],false);
   return false;
  }
  bool Request(Stream reader,NetworkStream net) {
   int remaining=16384;
   var req=Line(reader,ref remaining).Split(' ');
   if(req.Length!=3||req[2]!="HTTP/1.1")return Fail(net,"400 Bad Request");
   var fields=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   while(true) {
    var line=Line(reader,ref remaining);
    if(line.Length==0)break;
    int sep=line.IndexOf(':');
    if(sep<=0 || fields.Count>=96)return Fail(net,"400 Bad Request");
    var key=line.Substring(0,sep);
    if(fields.ContainsKey(key)||key.Trim()!=key)return Fail(net,"400 Bad Request");
    fields.Add(key,line.Substring(sep+1).Trim());
   }
   string value;
   if(!fields.TryGetValue("Host",out value)||value!=host)return Fail(net,"403 Forbidden");
   if(fields.ContainsKey("Transfer-Encoding")||fields.ContainsKey("Expect"))return Fail(net,"400 Bad Request");
   int length=0;
   if(fields.TryGetValue("Content-Length",out value) &&
      (!int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out length)||length>256))
    return Fail(net,"400 Bad Request");
   bool keep=!fields.TryGetValue("Connection",out value)||!string.Equals(value,"close",StringComparison.OrdinalIgnoreCase);
   byte[] payload;
   if(req[0]=="GET"&&length==0&&assets.TryGetValue(req[1],out payload)) {
    Respond(net,"200 OK",req[1]==path?"text/html":"text/javascript",payload,keep);
    return keep;
   }
   if(req[0]!="POST"||req[1]!=path+"event")return Fail(net,"404 Not Found");
   if(!fields.TryGetValue("Origin",out value)||value!=origin)return Fail(net,"403 Forbidden");
   if(fields.TryGetValue("Sec-Fetch-Site",out value)&&value!="same-origin")return Fail(net,"403 Forbidden");
   if(!fields.TryGetValue("Content-Type",out value)||
      !string.Equals(value.Split(';')[0].Trim(),"text/plain",StringComparison.OrdinalIgnoreCase))
    return Fail(net,"415 Unsupported Media Type");
   payload=new byte[length];
   for(int i=0;i<length;) {
    int count=reader.Read(payload,i,length-i);
    if(count<=0)throw new IOException();
    i+=count;
   }
   if(!Submit(Encoding.UTF8.GetString(payload)))return Fail(net,"400 Bad Request");
   string sensitivity=Math.Max(0,Math.Min(100,Sensitivity)).ToString(CultureInfo.InvariantCulture);
   Respond(net,"200 OK","text/plain",Encoding.ASCII.GetBytes(sensitivity),keep);
   return keep;
  }

  void Serve(object state) {
   var client=(TcpClient)state;
   try {
    client.NoDelay=true;
    client.ReceiveTimeout=5500;
    client.SendTimeout=2000;
    using(var net=client.GetStream())
    using(var reader=new BufferedStream(net,4096)) {
     while(!stopped && Request(reader,net)) {}
    }
   } catch(Exception) { /* Request cancelled or disconnected. */ }
   finally { lock(clients)clients.Remove(client); client.Close(); }
  }

  public void Dispose() {
   if(stopped)return;
   stopped=true;
   server.Stop();
   lock(clients)foreach(var c in clients)c.Close();
   if(listener!=null&&listener.IsAlive)listener.Join(250);
  }
 }
}
