using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
internal static class CaptureBenchmark {
 const int N=100;
 static void Main(string[] args){
  if(args.Length!=1)throw new ArgumentException("expected screen index");int index=int.Parse(args[0]);
  if(index<0||index>=Screen.AllScreens.Length||Screen.AllScreens[index].Primary)throw new ArgumentException("not a secondary screen");
  var b=Screen.AllScreens[index].Bounds;
  if(b.Width!=1280||b.Height!=800)throw new ArgumentException("expected 1280x800");
  Console.WriteLine("capture="+Screen.AllScreens[index].DeviceName+" "+b);
  Run("static",0,b);Run("local_160x100",1,b);Run("full_change",2,b);
 }
 static void Run(string name,int scenario,Rectangle bounds){
  var overlay=new Form();overlay.StartPosition=FormStartPosition.Manual;overlay.FormBorderStyle=FormBorderStyle.None;
  overlay.Location=bounds.Location;overlay.Size=bounds.Size;overlay.BackColor=Color.Black;
  overlay.ShowInTaskbar=false;overlay.TopMost=true;
  overlay.Paint+=(sender,e)=>{
   var r=new Random(12345);
   using(var brush=new SolidBrush(Color.Black))e.Graphics.FillRectangle(brush,0,0,bounds.Width,bounds.Height);
   for(int y=0;y<bounds.Height;y+=10)for(int x=0;x<bounds.Width;x+=10){int v=r.Next(256);using(var br=new SolidBrush(Color.FromArgb(v,(v*73)&255,(v*151)&255)))e.Graphics.FillRectangle(br,x,y,10,10);}
  };
  overlay.Show();Application.DoEvents();Thread.Sleep(100);
  byte[] prev=null;var pace=new AdaptivePacing();long bytes=0;int sent=0;double captureMs=0,encodeMs=0;
  using(var bmp=new Bitmap(bounds.Width,bounds.Height))using(var stream=new MemoryStream()){
   using(var g=Graphics.FromImage(bmp))g.CopyFromScreen(bounds.Left,bounds.Top,0,0,bounds.Size);
   DeltaFrame.Send(stream,bmp,ref prev);long initial=stream.Length;
   var total=Stopwatch.StartNew();
   for(int f=0;f<N;f++){
    var cycle=Stopwatch.StartNew();
    if(scenario>0){
     using(var g=overlay.CreateGraphics()){
      if(scenario==1){int x=(f*37)%(bounds.Width-160),y=(f*23)%(bounds.Height-100);
       g.FillRectangle(f%2==0?Brushes.Yellow:Brushes.Blue,x,y,160,100);}
      else g.FillRectangle(f%2==0?Brushes.Yellow:Brushes.Blue,0,0,bounds.Width,bounds.Height);
     }
    }
    var c=Stopwatch.StartNew();using(var g=Graphics.FromImage(bmp))g.CopyFromScreen(bounds.Left,bounds.Top,0,0,bounds.Size);
    c.Stop();captureMs+=c.Elapsed.TotalMilliseconds;
    stream.SetLength(0);stream.Position=0;var e=Stopwatch.StartNew();bool changed=DeltaFrame.Send(stream,bmp,ref prev);e.Stop();encodeMs+=e.Elapsed.TotalMilliseconds;
    if(changed){sent++;bytes+=stream.Length;}
    cycle.Stop();int delay=pace.NextDelay(changed,cycle.Elapsed.TotalMilliseconds);if(delay>0)Thread.Sleep(delay);
   }
   total.Stop();double seconds=total.Elapsed.TotalSeconds;
   Console.WriteLine(name+" attempts="+N+" sent="+sent+" bytes="+bytes+" initial_bytes="+initial+
    " capture_ms="+captureMs.ToString("F1")+" encode_ms="+encodeMs.ToString("F1")+
    " total_ms="+total.Elapsed.TotalMilliseconds.ToString("F1")+
    " attempted_fps="+(N/seconds).ToString("F2")+" sent_fps="+(sent/seconds).ToString("F2")+
    " payload_Mbps="+(bytes*8.0/seconds/1000000).ToString("F3"));
  }
  overlay.Close();overlay.Dispose();
 }
}
