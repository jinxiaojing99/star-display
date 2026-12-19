// Experimental sender for an EXISTING Windows display. Does not create a virtual monitor.
// Compile with a Windows .NET SDK (not installed in the checked environment).
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class FrameServer
{
    private const int Port = 48654;
    private const int DiscoveryPort = 48656;
    private static volatile bool serving = true;
    private static void Discover(IPAddress bind) {
        using (var udp = new UdpClient(new IPEndPoint(bind, DiscoveryPort))) {
            udp.Client.ReceiveTimeout = 1000;
            while (serving) {
                try {
                    IPEndPoint from = new IPEndPoint(IPAddress.Any, 0);
                    var bytes = udp.Receive(ref from);
                    if (Encoding.ASCII.GetString(bytes) != "V96A-DISCOVER/1") continue;
                    var reply = Encoding.ASCII.GetBytes("V96A-SERVER/1 " + Port);
                    udp.Send(reply, reply.Length, from);
                } catch (SocketException e) {
                    if (e.SocketErrorCode != SocketError.TimedOut) throw;
                }
            }
        }
    }
    private const int DmPelsWidth = 0x80000, DmPelsHeight = 0x100000;
    private const int CdsTest = 0x2;
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    private struct DevMode {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string DeviceName;
        public short SpecVersion, DriverVersion, Size, DriverExtra;
        public int Fields;
        public int PositionX, PositionY, DisplayOrientation, DisplayFixedOutput;
        public short Color, Duplex, YResolution, TTOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string FormName;
        public short LogPixels;
        public int BitsPerPel, PelsWidth, PelsHeight, DisplayFlags, DisplayFrequency;
        public int IcmMethod, IcmIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern bool EnumDisplaySettings(string name, int mode, ref DevMode dm);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int ChangeDisplaySettingsEx(string name, ref DevMode dm, IntPtr hwnd, int flags, IntPtr param);
    private static void SetMode(string device, bool portrait) {
        var dm = new DevMode(); dm.Size = (short)Marshal.SizeOf(typeof(DevMode));
        if (!EnumDisplaySettings(device, -1, ref dm)) throw new IOException("Cannot read display mode");
        dm.Fields = DmPelsWidth | DmPelsHeight;
        dm.PelsWidth = portrait ? 800 : 1280; dm.PelsHeight = portrait ? 1280 : 800;
        int test = ChangeDisplaySettingsEx(device, ref dm, IntPtr.Zero, CdsTest, IntPtr.Zero);
        if (test != 0) throw new IOException("Display mode test failed: " + test);
        int result = ChangeDisplaySettingsEx(device, ref dm, IntPtr.Zero, 0, IntPtr.Zero);
        if (result != 0) throw new IOException("Display mode change failed: " + result);
        Console.WriteLine("Mode " + device + " " + dm.PelsWidth + "x" + dm.PelsHeight);
    }
    public static void Main(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("Usage: FrameServer <bind-ip> <screen-index>");
        var address = IPAddress.Parse(args[0]);
        if (!IPAddress.IsLoopback(address) && !IsPrivate(address))
            throw new ArgumentException("Bind only to loopback or a private LAN address");
        int index = int.Parse(args[1]);
        if (index < 0 || index >= Screen.AllScreens.Length) throw new ArgumentOutOfRangeException("screen-index");
        if (Screen.AllScreens[index].Primary) throw new ArgumentException("Refusing to stream primary display");
        var initial = Screen.AllScreens[index].Bounds;
        if (!((initial.Width == 1280 && initial.Height == 800) ||
              (initial.Width == 800 && initial.Height == 1280)))
            throw new ArgumentException("Target must be 1280x800 or 800x1280");
        Console.WriteLine("Capture " + Screen.AllScreens[index].DeviceName + " " + Screen.AllScreens[index].Bounds);
        var listener = new TcpListener(address, Port);
        listener.Start();
        var discovery = new Thread(() => Discover(address));
        discovery.IsBackground = true;
        discovery.Start();
        Console.WriteLine("Listening on " + address + ":" + Port + ", UDP discovery " + DiscoveryPort + "; Ctrl+C to stop");
        while (true)
        {
            using (var client = listener.AcceptTcpClient())
            using (var stream = client.GetStream())
            {
                client.SendTimeout = 5000;
                client.ReceiveTimeout = 1000;
                var device = Screen.AllScreens[index].DeviceName;
                bool? requestedPortrait = null;
                byte[] previous = null;
                var pacing = new AdaptivePacing();
                int previousWidth = 0, previousHeight = 0;
                while (client.Connected)
                {
                    var cycle = Stopwatch.StartNew();
                    while (stream.DataAvailable) {
                        int signal = stream.ReadByte();
                        if (signal < 0) throw new IOException("Client disconnected");
                        if (signal != 'P' && signal != 'L') throw new IOException("Invalid orientation signal");
                        bool portrait = signal == 'P';
                        if (requestedPortrait != portrait) {
                            SetMode(device, portrait);
                            requestedPortrait = portrait;
                        }
                    }
                    if (index >= Screen.AllScreens.Length || Screen.AllScreens[index].Primary)
                        throw new IOException("Target display disappeared or became primary");
                    var bounds = Screen.AllScreens[index].Bounds;
                    if (bounds.Width != previousWidth || bounds.Height != previousHeight) {
                        previous = null; previousWidth = bounds.Width; previousHeight = bounds.Height;
                    }
                    if (!((bounds.Width == 1280 && bounds.Height == 800) ||
                          (bounds.Width == 800 && bounds.Height == 1280)))
                        throw new IOException("Unexpected display mode");
                    bool changed;
                    using (var bitmap = new Bitmap(bounds.Width, bounds.Height))
                    using (var graphics = Graphics.FromImage(bitmap))
                    {
                        graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size);
                        var cursor = Cursor.Current;
                        var position = Control.MousePosition;
                        if (cursor != null && bounds.Contains(position))
                            cursor.Draw(graphics, new Rectangle(position.X - bounds.Left - cursor.HotSpot.X,
                                position.Y - bounds.Top - cursor.HotSpot.Y, cursor.Size.Width, cursor.Size.Height));
                        changed = DeltaFrame.Send(stream, bitmap, ref previous);
                    }
                    cycle.Stop();
                    int delay = pacing.NextDelay(changed, cycle.Elapsed.TotalMilliseconds);
                    if (delay > 0) Thread.Sleep(delay);
                }
            }
        }
    }
    private static bool IsPrivate(IPAddress ip)
    {
        var b = ip.GetAddressBytes();
        return b.Length == 4 && (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ||
            (b[0] == 192 && b[1] == 168));
    }
}
