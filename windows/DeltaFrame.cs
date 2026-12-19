using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

// Protocol v2: 'SDF2' (4 bytes), canvas width/height, x/y/w/h, JPEG length (all big endian), JPEG bytes.
// A changed bounding rectangle is sent; unchanged frames send nothing. A new connection starts with a full frame.
internal static class DeltaFrame
{
    private static void WriteInt(Stream s, int n) {
        s.WriteByte((byte)(n >> 24)); s.WriteByte((byte)(n >> 16)); s.WriteByte((byte)(n >> 8)); s.WriteByte((byte)n);
    }
    public static byte[] Pixels(Bitmap frame) {
        var r = new Rectangle(0, 0, frame.Width, frame.Height);
        var bits = frame.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try {
            var output = new byte[frame.Width * frame.Height * 4];
            for (int y = 0; y < frame.Height; y++)
                Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), output, y * frame.Width * 4, frame.Width * 4);
            return output;
        } finally { frame.UnlockBits(bits); }
    }
    public static Rectangle Difference(byte[] previous, byte[] current, int width, int height) {
        if (current.Length != checked(width * height * 4)) throw new ArgumentException("frame size");
        if (previous == null || previous.Length != current.Length) return new Rectangle(0, 0, width, height);
        int minX=width,minY=height,maxX=-1,maxY=-1;
        for (int y=0; y<height; y++) for (int x=0; x<width; x++) {
            int i=(y*width+x)*4;
            if (previous[i]!=current[i] || previous[i+1]!=current[i+1] || previous[i+2]!=current[i+2]) {
                if(x<minX)minX=x; if(x>maxX)maxX=x;
                if(y<minY)minY=y; if(y>maxY)maxY=y;
            }
        }
        return maxX<0 ? Rectangle.Empty : Rectangle.FromLTRB(minX,minY,maxX+1,maxY+1);
    }
    public static bool Send(Stream stream, Bitmap frame, ref byte[] previous) {
        byte[] current=Pixels(frame);
        Rectangle change=Difference(previous,current,frame.Width,frame.Height);
        if (change.IsEmpty) return false;
        using(var patch=frame.Clone(change,PixelFormat.Format32bppArgb))
        using(var data=new MemoryStream()) {
            patch.Save(data,ImageFormat.Jpeg);
            if(data.Length>2*1024*1024) throw new IOException("patch too large");
            byte[] magic={ (byte)'S',(byte)'D',(byte)'F',(byte)'2' }; stream.Write(magic,0,4);
            WriteInt(stream,frame.Width);WriteInt(stream,frame.Height);
            WriteInt(stream,change.X);WriteInt(stream,change.Y);
            WriteInt(stream,change.Width);WriteInt(stream,change.Height);
            WriteInt(stream,(int)data.Length);
            data.Position=0;data.CopyTo(stream);
        }
        previous=current;
        return true;
    }
}
