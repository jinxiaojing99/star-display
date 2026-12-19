using System;
using System.Drawing;
using System.IO;
internal static class DeltaFrameTests {
    static int ReadInt(byte[] b,int i) { return (b[i]<<24)|(b[i+1]<<16)|(b[i+2]<<8)|b[i+3]; }
    public static void Main() {
        byte[] previous=null;
        using(var image=new Bitmap(8,6)) using(var stream=new MemoryStream()) {
            using(var g=Graphics.FromImage(image)) g.Clear(Color.Black);
            if(!DeltaFrame.Send(stream,image,ref previous)) throw new Exception("first full frame missing");
            byte[] full=stream.ToArray();
            if(ReadInt(full,4)!=8 || ReadInt(full,8)!=6 || ReadInt(full,20)!=8 || ReadInt(full,24)!=6) throw new Exception("full geometry");
            stream.SetLength(0);
            if(DeltaFrame.Send(stream,image,ref previous) || stream.Length!=0) throw new Exception("unchanged frame sent");
            image.SetPixel(3,2,Color.White); stream.SetLength(0);
            if(!DeltaFrame.Send(stream,image,ref previous)) throw new Exception("patch missing");
            byte[] patch=stream.ToArray();
            if(ReadInt(patch,12)!=3 || ReadInt(patch,16)!=2 || ReadInt(patch,20)!=1 || ReadInt(patch,24)!=1) throw new Exception("patch geometry");
            Console.WriteLine("PASS full, unchanged, 1x1 changed region; bytes="+full.Length+"/0/"+patch.Length);
        }
    }
}
