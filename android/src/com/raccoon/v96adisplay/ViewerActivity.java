package com.raccoon.v96adisplay;

import android.app.Activity;
import android.os.Bundle;
import android.view.View;
import android.view.WindowManager;
import android.graphics.Canvas;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.Rect;
import android.content.Context;
import android.content.res.Configuration;
import java.io.DataOutputStream;
import java.io.BufferedInputStream;
import java.io.DataInputStream;
import java.io.IOException;
import java.net.Socket;
import java.net.InetSocketAddress;
import java.net.NetworkInterface;
import java.net.InetAddress;
import java.net.Inet4Address;
import java.net.DatagramSocket;
import java.net.DatagramPacket;
import java.util.Enumeration;

/** Experimental LAN viewer with UDP discovery; no authentication or touch return channel. */
public final class ViewerActivity extends Activity {
    private Screen screen;
    private volatile boolean running;
    private Thread worker;
    private volatile Socket socket;
    private volatile DataOutputStream control;
    private volatile String host = "未发现 / not found";
    private static final int PORT = 48654;
    private static final int DISCOVERY_PORT = 48656;
    private static final String DISCOVER = "STAR-DISCOVER/1";
    private static final int MAX_FRAME = 2 * 1024 * 1024;
    private static final int RETRY_MS = 2500;
    private String discoverHost() throws IOException {
        DatagramSocket udp = new DatagramSocket();
        try {
            udp.setBroadcast(true);
            udp.setSoTimeout(1200);
            byte[] request = DISCOVER.getBytes("US-ASCII");
            DatagramPacket probe = new DatagramPacket(request, request.length,
                    InetAddress.getByName("255.255.255.255"), DISCOVERY_PORT);
            udp.send(probe);
            byte[] reply = new byte[64];
            DatagramPacket answer = new DatagramPacket(reply, reply.length);
            while (running) {
                udp.receive(answer);
                String payload = new String(answer.getData(), 0, answer.getLength(), "US-ASCII");
                if (payload.equals("STAR-SERVER/1 48657") &&
                    answer.getAddress() instanceof Inet4Address && !answer.getAddress().isLoopbackAddress()) {
                    String candidate=answer.getAddress().getHostAddress();
                    if (negotiate(candidate)) return candidate;
                }
                answer.setLength(reply.length);
            }
            throw new IOException("Stopped");
        } finally { udp.close(); }
    }

    private boolean negotiate(String candidate) {
        Socket s=new Socket();
        try {
            s.connect(new InetSocketAddress(candidate,48657),2000);
            s.setSoTimeout(2000);
            s.getOutputStream().write("STAR-HELLO/1\n".getBytes("US-ASCII"));
            byte[] reply=new byte[512];
            int n=s.getInputStream().read(reply);
            if (n<1) return false;
            String caps=new String(reply,0,n,"US-ASCII");
            return caps.startsWith("STAR-CAPS/1;") && caps.contains("video=tcp:48654;") &&
                   caps.contains("compression=jpeg;") && caps.contains("audio=false;");
        } catch (IOException ignored) { return false; }
        finally { try { s.close(); } catch (IOException ignored) { } }
    }
    private static String localAddress() {
        try {
            Enumeration<NetworkInterface> nets = NetworkInterface.getNetworkInterfaces();
            while (nets != null && nets.hasMoreElements()) {
                NetworkInterface net = nets.nextElement();
                Enumeration<InetAddress> addresses = net.getInetAddresses();
                while (addresses.hasMoreElements()) {
                    InetAddress address = addresses.nextElement();
                    if (address instanceof Inet4Address && !address.isLoopbackAddress())
                        return address.getHostAddress();
                }
            }
        } catch (Exception ignored) { }
        return "未获取 / unavailable";
    }
    private String waitingText() {
        return "待连接 / Waiting for connection\n\n平板 IP / Tablet IP: " + localAddress() +
               "\n平板监听端口 / Tablet listening port: 无 / none" +
               "\n电脑地址 / PC endpoint: " + host + ":" + PORT +
               "\n\n画面由平板主动连接电脑；平板不监听端口。\nThe tablet connects to the PC; it does not listen for connections.";
    }
    private void enterFullscreen() {
        getWindow().setFlags(WindowManager.LayoutParams.FLAG_FULLSCREEN,
                WindowManager.LayoutParams.FLAG_FULLSCREEN);
        getWindow().getDecorView().setSystemUiVisibility(
                View.SYSTEM_UI_FLAG_LOW_PROFILE | View.SYSTEM_UI_FLAG_HIDE_NAVIGATION |
                View.SYSTEM_UI_FLAG_FULLSCREEN | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION |
                View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN | View.SYSTEM_UI_FLAG_LAYOUT_STABLE);
    }
    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        enterFullscreen();
        screen = new Screen(this);
        screen.message(waitingText());
        setContentView(screen);
    }
    private void sendOrientation() {
        DataOutputStream out = control;
        if (out == null) return;
        int orientation = getResources().getConfiguration().orientation;
        try {
            synchronized (out) { out.writeByte(orientation == Configuration.ORIENTATION_PORTRAIT ? 'P' : 'L'); out.flush(); }
        } catch (IOException ignored) { }
    }
    @Override public void onConfigurationChanged(Configuration config) {
        super.onConfigurationChanged(config);
        enterFullscreen();
        sendOrientation();
    }
    @Override protected void onResume() {
        super.onResume();
        enterFullscreen();
        running = true;
        screen.message(waitingText());
        worker = new Thread(new Runnable() { public void run() { receive(); } }, "frame-receiver");
        worker.start();
    }
    @Override protected void onPause() {
        running = false;
        Socket s = socket;
        if (s != null) try { s.close(); } catch (IOException ignored) { }
        super.onPause();
    }
    private void receive() {
        while (running) {
        try {
            host = discoverHost();
            if (!running) break;
            screen.message(waitingText());
            Socket s = new Socket(); socket = s;
            s.connect(new InetSocketAddress(host, PORT), 5000);
            s.setSoTimeout(10000);
            control = new DataOutputStream(s.getOutputStream());
            sendOrientation();
            DataInputStream in = new DataInputStream(new BufferedInputStream(s.getInputStream()));
            while (running) {
                if (in.readInt() != 0x53444632) throw new IOException("Unsupported frame protocol");
                int canvasWidth=in.readInt(), canvasHeight=in.readInt();
                int x=in.readInt(), y=in.readInt(), width=in.readInt(), height=in.readInt();
                int length=in.readInt();
                if (canvasWidth<1 || canvasHeight<1 || canvasWidth>4096 || canvasHeight>4096 ||
                    x<0 || y<0 || width<1 || height<1 || x+width>canvasWidth || y+height>canvasHeight ||
                    length<1 || length>MAX_FRAME) throw new IOException("Invalid patch geometry");
                byte[] bytes = new byte[length];
                in.readFully(bytes);
                Bitmap patch = BitmapFactory.decodeByteArray(bytes, 0, length);
                if (patch==null || patch.getWidth()!=width || patch.getHeight()!=height)
                    throw new IOException("Invalid patch image");
                screen.patch(patch, canvasWidth, canvasHeight, x, y);
            }
        } catch (Exception e) {
            // The disconnected state is intentionally stable until the app is resumed again.
        } finally {
            Socket s = socket;
            if (s != null) try { s.close(); } catch (IOException ignored) { }
            control = null;
            socket = null;
            if (running) screen.message(waitingText());
        }
        if (running) try { Thread.sleep(RETRY_MS); } catch (InterruptedException ignored) { }
        }
    }
    @Override protected void onDestroy() {
        running = false;
        super.onDestroy();
    }
    private static final class Screen extends View {
        private Bitmap frame;
        private String status = "等待主机画面";
        private final Paint paint = new Paint(Paint.FILTER_BITMAP_FLAG);
        Screen(Context context) { super(context); }
        synchronized void patch(Bitmap next, int width, int height, int x, int y) {
            if (frame == null || frame.getWidth()!=width || frame.getHeight()!=height)
                frame=Bitmap.createBitmap(width,height,Bitmap.Config.ARGB_8888);
            Canvas target=new Canvas(frame);
            target.drawBitmap(next,x,y,null);
            next.recycle();
            status=null;
            postInvalidate();
        }
        synchronized void message(String text) { frame = null; status = text; postInvalidate(); }
        @Override protected synchronized void onDraw(Canvas canvas) {
            canvas.drawColor(Color.BLACK);
            if (frame != null && !frame.isRecycled()) {
                float scale = Math.min((float)getWidth() / frame.getWidth(), (float)getHeight() / frame.getHeight());
                int w = Math.round(frame.getWidth() * scale);
                int h = Math.round(frame.getHeight() * scale);
                int left = (getWidth() - w) / 2;
                int top = (getHeight() - h) / 2;
                canvas.drawBitmap(frame, null, new Rect(left, top, left + w, top + h), paint);
            } else {
                paint.setColor(Color.WHITE); paint.setTextSize(24);
                String[] lines = (status == null ? "待连接 / Waiting for connection" : status).split("\n");
                int y = 50;
                for (String line : lines) { canvas.drawText(line, 30, y, paint); y += 34; }
            }
        }
    }
}
