using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
internal static class AdaptivePacingBenchmark {
 const int W=1280,H=800,N=100;
 static void Main(){Run("static",0);Run("local_160x100",1);Run("full_change",2);}
 static void Run(string name,int scenario){
  byte[] prev=null;var pacing=new AdaptivePacing();int sent=0;long bytes=0;
  using(var bitmap=new Bitmap(W,H))using(var wire=new MemoryStream()){
   var rand=new Random(12345);
   for(int y=0;y<H;y++)for(int x=0;x<W;x++){int v=rand.Next(256);bitmap.SetPixel(x,y,Color.FromArgb(v,(v*73)&255,(v*151)&255));}
   DeltaFrame.Send(wire,bitmap,ref prev);long initial=wire.Length;wire.SetLength(0);wire.Position=0;
   var elapsed=Stopwatch.StartNew();
   for(int f=0;f<N;f++){
    var cycle=Stopwatch.StartNew();
    if(scenario!=0)using(var g=Graphics.FromImage(bitmap)){
     if(scenario==1){int x=(f*37)%(W-160),y=(f*23)%(H-100);g.FillRectangle(f%2==0?Brushes.Yellow:Brushes.Blue,x,y,160,100);}
     else g.Clear(f%2==0?Color.Blue:Color.Yellow);
    }
    wire.SetLength(0);wire.Position=0;
    bool changed=DeltaFrame.Send(wire,bitmap,ref prev);if(changed){sent++;bytes+=wire.Length;}
    cycle.Stop();int delay=pacing.NextDelay(changed,cycle.Elapsed.TotalMilliseconds);if(delay>0)Thread.Sleep(delay);
   }
   elapsed.Stop();double seconds=elapsed.Elapsed.TotalSeconds;
   Console.WriteLine(name+" attempts="+N+" sent="+sent+" bytes="+bytes+" initial_bytes="+initial+
    " elapsed_ms="+elapsed.Elapsed.TotalMilliseconds.ToString("F1")+
    " attempted_fps="+(N/seconds).ToString("F2")+" sent_fps="+(sent/seconds).ToString("F2")+
    " payload_Mbps="+(bytes*8.0/seconds/1000000).ToString("F3"));
  }
 }
}
