using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

internal static class DeltaFrameBenchmark {
    const int Width=1280,Height=800,Frames=100;
    static int Main() {
        Benchmark("static",false,false);
        Benchmark("local_160x100",true,false);
        Benchmark("full_change",false,true);
        return 0;
    }
    static void Benchmark(string name,bool local,bool full) {
        byte[] previous=null;
        using(var image=new Bitmap(Width,Height))
        using(var wire=new MemoryStream()) {
            var random=new Random(12345);
            // Deterministic textured background rather than a solid-color compression best case.
            for(int y=0;y<Height;y++)for(int x=0;x<Width;x++) {
                int v=random.Next(256);image.SetPixel(x,y,Color.FromArgb(v,(v*73)&255,(v*151)&255));
            }
            DeltaFrame.Send(wire,image,ref previous);
            long first=wire.Length;
            wire.SetLength(0); wire.Position=0;
            var watch=Stopwatch.StartNew();int sent=0;
            for(int frame=0;frame<Frames;frame++) {
                if(local || full) {
                    using(var g=Graphics.FromImage(image)) {
                        if(local) {
                            int x=(frame*37)%(Width-160),y=(frame*23)%(Height-100);
                            g.FillRectangle(frame%2==0?Brushes.Yellow:Brushes.Blue,x,y,160,100);
                        } else g.Clear(frame%2==0?Color.Blue:Color.Yellow);
                    }
                }
                if(DeltaFrame.Send(wire,image,ref previous))sent++;
            }
            watch.Stop();
            Console.WriteLine(name+" frames="+Frames+" sent="+sent+" bytes="+wire.Length+
                " first_bytes="+first+" elapsed_ms="+watch.Elapsed.TotalMilliseconds.ToString("F1")+
                " processed_fps="+(Frames/watch.Elapsed.TotalSeconds).ToString("F2")+
                " payload_Mbps="+(wire.Length*8.0/watch.Elapsed.TotalSeconds/1000000).ToString("F3"));
        }
    }
}
