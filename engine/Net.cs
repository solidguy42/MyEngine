using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Net.Sockets;
using System.Threading;

// Multiplayer: the host passes everyone's position on to everyone else
static class Net
{
    // A free public relay (MQTT): both sides connect out to it, so no VPN or router settings
    const string Relay = "broker.hivemq.com";
    public class Other { public float X, Y, Z, Yaw; public DateTime Seen; }
    static Dictionary<string, Other> others = new Dictionary<string, Other>();
    static NetworkStream stream;
    static string topic, myId = Guid.NewGuid().ToString("N").Substring(0, 8);
    static float timer;

    public static string Host()
    {
        string code = Guid.NewGuid().ToString("N").Substring(0, 6);
        Join(code);
        return code;
    }

    public static void Join(string code)
    {
        code = code.Trim().ToLowerInvariant();
        if (code.Length != 6) throw new Exception("The room code has 6 characters.");
        topic = "myengine-game/" + code;
        TcpClient client = new TcpClient(Relay, 1883);
        client.NoDelay = true;
        client.SendTimeout = 200;
        client.ReceiveTimeout = 5000;
        stream = client.GetStream();
        Packet(0x10, Join2(Text("MQTT"), new byte[] { 4, 2, 0, 0 }, Text("me" + myId)));
        byte[] answer;
        if (Read(out answer) != 0x20 || answer[1] != 0) throw new Exception("The relay refused the connection.");
        Packet(0x82, Join2(new byte[] { 0, 1 }, Text(topic), new byte[] { 0 }));
        client.ReceiveTimeout = 0;
        Thread t = new Thread(Listen);
        t.IsBackground = true;
        t.Start();
    }

    static byte[] Text(string s) { return Join2(new byte[] { (byte)(s.Length >> 8), (byte)s.Length }, Encoding.ASCII.GetBytes(s)); }

    static byte[] Join2(params byte[][] parts)
    {
        List<byte> all = new List<byte>();
        foreach (byte[] p in parts) all.AddRange(p);
        return all.ToArray();
    }

    static void Packet(byte type, byte[] body)
    {
        List<byte> p = new List<byte>();
        p.Add(type);
        int n = body.Length;
        do { p.Add((byte)(n % 128 | (n > 127 ? 128 : 0))); n /= 128; } while (n > 0);
        p.AddRange(body);
        stream.Write(p.ToArray(), 0, p.Count);
    }

    static int Next()
    {
        int b = stream.ReadByte();
        if (b < 0) throw new Exception("Connection closed.");
        return b;
    }

    static int Read(out byte[] body)
    {
        int type = Next(), n = 0, scale = 1, b;
        do { b = Next(); n += (b & 127) * scale; scale *= 128; } while (b > 127 && scale <= 16384);
        if (n > 65536) throw new Exception("Bad packet.");
        body = new byte[n];
        for (int i = 0; i < n; i++) body[i] = (byte)Next();
        return type;
    }

    static void Listen()
    {
        CultureInfo c = CultureInfo.InvariantCulture;
        try
        {
            while (true)
            {
                byte[] body;
                if ((Read(out body) & 0xF0) != 0x30) continue;
                int skip = 2 + body[0] * 256 + body[1];
                string[] p = Encoding.ASCII.GetString(body, skip, body.Length - skip).Split(' ');
                if (p.Length != 5 || p[0] == myId) continue;
                Other o = new Other { Seen = DateTime.UtcNow };
                if (float.TryParse(p[1], NumberStyles.Float, c, out o.X) && float.TryParse(p[2], NumberStyles.Float, c, out o.Y)
                    && float.TryParse(p[3], NumberStyles.Float, c, out o.Z) && float.TryParse(p[4], NumberStyles.Float, c, out o.Yaw))
                    lock (others) others[p[0]] = o;
            }
        }
        catch (Exception) { } // ends when the connection closes
    }

    // 20 times a second: tell the others where we are
    public static void Step(float seconds, float x, float y, float z, float yaw)
    {
        timer += seconds;
        if (timer < 0.066f) return;
        timer = 0;
        if (stream == null) return;
        string line = string.Format(CultureInfo.InvariantCulture, "{0} {1} {2} {3} {4}", myId, x, y, z, yaw);
        try { Packet(0x30, Join2(Text(topic), Encoding.ASCII.GetBytes(line))); }
        catch (Exception) { stream = null; }
    }

    public static List<Other> Others()
    {
        List<Other> list = new List<Other>();
        lock (others)
            foreach (Other o in others.Values)
                if ((DateTime.UtcNow - o.Seen).TotalSeconds < 3) list.Add(o);
        return list;
    }

    // Other players look like a simple figure: body and head
    public static void Draw()
    {
        Textures.Use(0);
        foreach (Other o in Others())
        {
            Part(o, 0.7f, 0.6f, 1.4f, 0.35f, 0.9f, 0.25f, 0.15f);
            Part(o, 1.6f, 0.4f, 0.4f, 0.4f, 0.9f, 0.7f, 0.5f);
        }
    }

    static void Part(Other o, float up, float sx, float sy, float sz, float r, float g, float b)
    {
        Gl.glPushMatrix();
        Gl.glTranslatef(o.X, o.Y + up, o.Z);
        Gl.glRotatef(-o.Yaw, 0, 1, 0);
        Gl.glScalef(sx, sy, sz);
        Gl.glColor4f(r, g, b, 0);
        Shapes.Cube();
        Gl.glPopMatrix();
    }
}
