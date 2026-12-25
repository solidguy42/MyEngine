using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

// Up to eight players anywhere, joined by a room code. A free public MQTT server passes the messages on.
// Everything is locked (AES) with a key made from the code, so the server cannot read or hear it.
// One shared topic: everybody hears everybody. The one who opened the room is the referee.
class Online
{
    public static string[] Servers = { "broker.hivemq.com", "broker.emqx.io", "test.mosquitto.org" };
    public static int Port = 1883;
    public const int MaxPlayers = 8;
    const string Letters = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    const byte Hello = 200, Welcome = 201, Bye = 202, Ping = 203, Full = 204;
    public const byte Joined = 210, Left = 211; // host only, made here for the game
    const byte Pose = 1, Talk = 7; // these may be dropped when the line is slow

    public volatile bool Connected, Failed, Ready;
    public string Error = "", Code = "";
    public readonly bool Host;
    public readonly ConcurrentQueue<(uint from, byte type, byte[] data)> Inbox = new ConcurrentQueue<(uint, byte, byte[])>();
    readonly BlockingCollection<byte[]> outbox = new BlockingCollection<byte[]>(300);
    // host only: who is in the room, and when each one was last heard
    readonly ConcurrentDictionary<uint, DateTime> guests = new ConcurrentDictionary<uint, DateTime>();
    TcpClient client;
    Stream stream;
    AesGcm aes;
    readonly object cipher = new object(); // AesGcm must not be used by two threads at once
    string topic;
    public readonly uint Me = (uint)RandomNumberGenerator.GetInt32(1, int.MaxValue);
    public uint HostId { get; private set; }
    DateTime heard = DateTime.UtcNow; // guest only: the host
    volatile bool closed;

    public Online(string code) // null = open a room
    {
        Host = code == null;
        if (Host) HostId = Me;
        new Thread(() => Work(code)) { IsBackground = true }.Start();
    }

    void Work(string code)
    {
        try
        {
            int server = 0;
            if (Host)
            {
                // the first letter of the code says which server the room is on
                for (; ; server++)
                    try { Open(Servers[server]); break; }
                    catch (Exception) when (server < Servers.Length - 1) { client?.Close(); }
                var c = new StringBuilder().Append(Letters[server]);
                for (int i = 0; i < 9; i++) c.Append(Letters[RandomNumberGenerator.GetInt32(Letters.Length)]);
                code = c.ToString();
            }
            else
            {
                code = code.Trim().ToUpperInvariant();
                server = code.Length == 10 ? Letters.IndexOf(code[0]) : -1;
                if (server < 0 || server >= Servers.Length) throw new Exception("That is not a room code");
                Open(Servers[server]);
            }
            using (var slow = new Rfc2898DeriveBytes(code, Encoding.ASCII.GetBytes("myengine-rulet"), 100000, HashAlgorithmName.SHA256))
            {
                byte[] k = slow.GetBytes(44);
                aes = new AesGcm(k.AsSpan(0, 32), 16);
                topic = "myengine/rulet2/" + Convert.ToHexString(k, 32, 12);
            }
            var sub = new MemoryStream();
            sub.WriteByte(0); sub.WriteByte(1); Text(sub, topic); sub.WriteByte(0);
            Packet(0x82, sub.ToArray());
            if (Read().kind != 9) throw new Exception("The server refused the room");
            Code = code; Ready = true;
            if (Host) Connected = true; // the host is in its own room at once
            client.ReceiveTimeout = 0;
            new Thread(Writer) { IsBackground = true }.Start();
            while (!closed)
            {
                var (kind, body) = Read();
                if (kind == 3) Receive(body);
            }
        }
        catch (Exception e) { if (!closed) Error = e.Message; }
        Failed = true; Connected = false;
    }

    void Open(string name)
    {
        client = new TcpClient();
        if (!client.ConnectAsync(name, Port).Wait(5000)) throw new Exception("No internet or server down");
        client.NoDelay = true;
        client.ReceiveTimeout = 8000;
        client.SendTimeout = 5000;
        stream = client.GetStream();
        var c = new MemoryStream();
        Text(c, "MQTT"); c.WriteByte(4); c.WriteByte(2); c.WriteByte(0); c.WriteByte(30);
        Text(c, "rr" + Me.ToString("x8") + RandomNumberGenerator.GetInt32(100000));
        Packet(0x10, c.ToArray());
        var (kind, body) = Read();
        if (kind != 2 || body.Length < 2 || body[1] != 0) throw new Exception("The server said no");
    }

    static void Text(Stream s, string t)
    {
        byte[] b = Encoding.UTF8.GetBytes(t);
        s.WriteByte((byte)(b.Length >> 8)); s.WriteByte((byte)b.Length); s.Write(b, 0, b.Length);
    }

    void Packet(byte first, byte[] body)
    {
        var m = new MemoryStream();
        m.WriteByte(first);
        int n = body.Length;
        do { int d = n % 128; n /= 128; m.WriteByte((byte)(n > 0 ? d | 128 : d)); } while (n > 0);
        m.Write(body, 0, body.Length);
        byte[] all = m.ToArray();
        lock (this) stream.Write(all, 0, all.Length);
    }

    int One() { int b = stream.ReadByte(); if (b < 0) throw new Exception("The server closed the line"); return b; }

    (int kind, byte[] body) Read()
    {
        int first = One(), n = 0, d;
        int shift = 0;
        do { d = One(); n |= (d & 127) << shift; shift += 7; } while ((d & 128) != 0 && shift < 28);
        if (n > 200000) throw new Exception("Bad data");
        var body = new byte[n];
        for (int got = 0; got < n;)
        {
            int more = stream.Read(body, got, n - got);
            if (more <= 0) throw new Exception("The server closed the line");
            got += more;
        }
        return (first >> 4, body);
    }

    // inside the lock: who sent it, the type, the data
    void Receive(byte[] body)
    {
        if (body.Length < 2) return;
        int at = 2 + (body[0] << 8 | body[1]), length = body.Length - at - 28;
        if (length < 5) return;
        var plain = new byte[length];
        try { lock (cipher) aes.Decrypt(body.AsSpan(at, 12), body.AsSpan(at + 12, length), body.AsSpan(at + 12 + length, 16), plain); }
        catch (CryptographicException) { return; } // not from someone who has the code
        uint from = BitConverter.ToUInt32(plain, 0);
        byte type = plain[4];
        if (from == Me) return; // the server sends our own messages back
        if (Host)
        {
            if (type == Hello)
            {
                if (!guests.ContainsKey(from))
                {
                    if (guests.Count >= MaxPlayers - 1) { Send(Full, w => w.Write(from)); return; }
                    guests[from] = DateTime.UtcNow;
                    Inbox.Enqueue((from, Joined, new byte[0]));
                }
                guests[from] = DateTime.UtcNow;
                Send(Welcome, w => w.Write(from));
                return;
            }
            if (!guests.ContainsKey(from)) return;
            guests[from] = DateTime.UtcNow;
            if (type == Bye) { Drop(from); return; }
        }
        else
        {
            bool forMe = (type == Welcome || type == Full) && plain.Length >= 9 && BitConverter.ToUInt32(plain, 5) == Me;
            if (!Connected)
            {
                if (forMe && type == Welcome) { HostId = from; heard = DateTime.UtcNow; Connected = true; }
                if (forMe && type == Full) { closed = true; Error = "The room is full"; Failed = true; client.Close(); }
                return;
            }
            if (from == HostId)
            {
                heard = DateTime.UtcNow;
                if (type == Bye) { closed = true; Error = "The host closed the room"; Failed = true; Connected = false; client.Close(); return; }
            }
        }
        if (type >= Hello) return; // room business, not for the game
        if ((type == Pose || type == Talk) && Inbox.Count > 600) return;
        Inbox.Enqueue((from, type, plain.AsSpan(5).ToArray()));
    }

    void Drop(uint who)
    {
        if (guests.TryRemove(who, out _)) Inbox.Enqueue((who, Left, new byte[0]));
    }

    byte[] Lock(byte type, Action<BinaryWriter> write)
    {
        var m = new MemoryStream();
        var w = new BinaryWriter(m);
        w.Write(Me); w.Write(type);
        write(w);
        byte[] plain = m.ToArray(), name = Encoding.UTF8.GetBytes(topic);
        var body = new byte[2 + name.Length + 12 + plain.Length + 16];
        body[1] = (byte)name.Length;
        name.CopyTo(body, 2);
        int at = 2 + name.Length;
        RandomNumberGenerator.Fill(body.AsSpan(at, 12));
        lock (cipher) aes.Encrypt(body.AsSpan(at, 12), plain, body.AsSpan(at + 12, plain.Length), body.AsSpan(at + 12 + plain.Length, 16));
        return body;
    }

    // never makes the game wait: if the line is slow the message is dropped
    public void Send(byte type, Action<BinaryWriter> write)
    {
        if (!Ready || closed) return;
        bool small = type == Pose || type == Talk; // movement and voice can be skipped
        if (small && outbox.Count > 30) return;
        outbox.TryAdd(Lock(type, write));
    }

    void Writer()
    {
        var began = DateTime.UtcNow;
        var ping = began;
        var hello = DateTime.MinValue;
        var alive = DateTime.MinValue;
        try
        {
            while (!closed)
            {
                if (outbox.TryTake(out byte[] body, 100)) Packet(0x30, body);
                var now = DateTime.UtcNow;
                if (!Host && !Connected && (now - hello).TotalSeconds > 1) { hello = now; Packet(0x30, Lock(Hello, w => { })); }
                if ((now - ping).TotalSeconds > 10) { ping = now; Packet(0xC0, new byte[0]); }
                if (!Host && !Connected && (now - began).TotalSeconds > 15) throw new Exception("Room not found");
                if (!Host && Connected && (now - heard).TotalSeconds > 15) throw new Exception("The host stopped answering");
                if (Connected && (now - alive).TotalSeconds > 2) { alive = now; Packet(0x30, Lock(Ping, w => { })); }
                if (Host)
                    foreach (var g in guests)
                        if ((now - g.Value).TotalSeconds > 15) Drop(g.Key);
            }
        }
        catch (Exception e) { if (!closed) Error = e.Message; Failed = true; Connected = false; closed = true; client.Close(); }
    }

    public void Close()
    {
        try { if (Connected && !closed) Packet(0x30, Lock(Bye, w => { })); }
        catch (Exception) { } // the line is already gone
        closed = true; Connected = false;
        client?.Close();
    }
}

// The microphone: 16 kHz pieces of 40 ms
static class Mic
{
    [StructLayout(LayoutKind.Sequential)] struct Format { public short tag, channels; public int rate, bytes; public short align, bits, extra; }
    [StructLayout(LayoutKind.Sequential)] struct Header { public IntPtr data; public int length, recorded; public IntPtr user; public int flags, loops; public IntPtr next, reserved; }
    [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr h, int device, ref Format f, IntPtr call, IntPtr user, int flags);
    [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr h, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr h, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveInStart(IntPtr h);

    const int Samples = 640;
    public static Action<short[]> Heard;
    public static volatile bool Missing;
    static bool started;

    public static void Start()
    {
        if (started) return;
        started = true;
        new Thread(Listen) { IsBackground = true }.Start();
    }

    static void Listen()
    {
        var f = new Format { tag = 1, channels = 1, rate = 16000, bytes = 32000, align = 2, bits = 16 };
        if (waveInOpen(out IntPtr device, -1, ref f, IntPtr.Zero, IntPtr.Zero, 0) != 0) { Missing = true; return; }
        int size = Marshal.SizeOf<Header>(), flagsAt = (int)Marshal.OffsetOf<Header>("flags");
        var headers = new IntPtr[6];
        for (int i = 0; i < headers.Length; i++)
        {
            headers[i] = Marshal.AllocHGlobal(size);
            Marshal.StructureToPtr(new Header { data = Marshal.AllocHGlobal(Samples * 2), length = Samples * 2 }, headers[i], false);
            waveInPrepareHeader(device, headers[i], size);
            waveInAddBuffer(device, headers[i], size);
        }
        waveInStart(device);
        for (int next = 0; ; )
        {
            if ((Marshal.ReadInt32(headers[next], flagsAt) & 1) == 0) { Thread.Sleep(5); continue; }
            var sound = new short[Samples];
            Marshal.Copy(Marshal.ReadIntPtr(headers[next]), sound, 0, Samples);
            Heard?.Invoke(sound);
            waveInAddBuffer(device, headers[next], size);
            next = (next + 1) % headers.Length;
        }
    }
}
