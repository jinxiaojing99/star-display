// Stardisplay discovery and capability negotiation prototype. No driver/device actions.
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

internal static class Stardisplay
{
    private const int DiscoveryPort = 48656, NegotiationPort = 48657, PicturePort = 48654;
    private const string Query = "STAR-DISCOVER/1";
    private const string Hello = "STAR-HELLO/1";
    private const string Reply = "STAR-SERVER/1 48657";
    private const string Capability = "STAR-CAPS/1;transport=tcp;discovery=udp:48656;video=tcp:48654;" +
        "modes=1280x800@60,800x1280@60;audio=false;compression=jpeg;usb=false";
    private static volatile bool running = true;
    public static int Main(string[] args)
    {
        if (args.Length != 1) { Console.Error.WriteLine("Usage: Stardisplay <private-ipv4>"); return 2; }
        IPAddress bind;
        if (!IPAddress.TryParse(args[0], out bind) || bind.AddressFamily != AddressFamily.InterNetwork || !IsPrivate(bind))
        { Console.Error.WriteLine("Bind to a private IPv4 address only"); return 2; }
        var discovery = new Thread(() => Discovery(bind));
        discovery.IsBackground = true;
        discovery.Start();
        var listener = new TcpListener(bind, NegotiationPort);
        listener.Start();
        Console.WriteLine("Stardisplay discovery UDP " + bind + ":" + DiscoveryPort +
            "; negotiation TCP " + bind + ":" + NegotiationPort);
        while (running)
        {
            using (var client = listener.AcceptTcpClient())
            {
                client.ReceiveTimeout = 3000; client.SendTimeout = 3000;
                using (var stream = client.GetStream())
                {
                    var input = new byte[128];
                    int count = stream.Read(input, 0, input.Length);
                    string request = Encoding.ASCII.GetString(input, 0, count).Trim();
                    string answer = request == Hello ? Capability : "STAR-ERROR/1 unsupported-request";
                    byte[] data = Encoding.ASCII.GetBytes(answer + "\n");
                    stream.Write(data, 0, data.Length);
                    Console.WriteLine("Negotiation " + client.Client.RemoteEndPoint + " => " + (request == Hello ? "caps" : "rejected"));
                }
            }
        }
        return 0;
    }
    private static void Discovery(IPAddress bind)
    {
        using (var udp = new UdpClient(new IPEndPoint(bind, DiscoveryPort)))
        {
            udp.Client.ReceiveTimeout = 1000;
            while (running)
            {
                try
                {
                    IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                    var packet = udp.Receive(ref remote);
                    if (packet.Length != Query.Length || Encoding.ASCII.GetString(packet) != Query) continue;
                    var response = Encoding.ASCII.GetBytes(Reply);
                    udp.Send(response, response.Length, remote);
                    Console.WriteLine("Discovery " + remote + " => " + Reply);
                }
                catch (SocketException e)
                {
                    if (e.SocketErrorCode != SocketError.TimedOut) Console.Error.WriteLine("UDP: " + e.SocketErrorCode);
                }
            }
        }
    }
    private static bool IsPrivate(IPAddress address)
    {
        var b = address.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ||
            (b[0] == 192 && b[1] == 168);
    }
}
