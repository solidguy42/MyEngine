using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Everything the player can change, kept in rulet.cfg
static class Options
{
    public static int Mouse = 10, Volume = 8, Quality = 2, Fps = 3;
    public static int Gun; // 0 revolver, 1 shotgun
    public static int ReloadKind; // 0 the minigame, 1 by hand from the table
    public static int Voice = 1, VoiceVolume = 6, MicLevel = 6;
    public static bool Gore = true, Fullscreen = false, Blur = true;
    public static readonly int[] FpsSteps = { 30, 60, 75, 144, 240, 0 };
    public static readonly string[] Actions = { "Move hand", "Turn wrist", "Gun under your chin", "Little finger", "Ring finger",
        "Middle finger", "Trigger finger", "Thumb", "Spin cylinder", "Twirl gun", "Reload (range)", "Switch hand" };
    static readonly Keys[] Standard = { Keys.LButton, Keys.RButton, Keys.MButton, Keys.Q, Keys.W, Keys.E, Keys.R, Keys.Space, Keys.F, Keys.G, Keys.T, Keys.Tab };
    public static Keys[] Bind = (Keys[])Standard.Clone();

    public static void DefaultKeys() { Bind = (Keys[])Standard.Clone(); }

    public static string Name(int action)
    {
        Keys k = Bind[action];
        if (k == Keys.LButton) return "Left Mouse";
        if (k == Keys.RButton) return "Right Mouse";
        if (k == Keys.MButton) return "Wheel Click";
        if (k >= Keys.D0 && k <= Keys.D9) return ((int)(k - Keys.D0)).ToString();
        return k.ToString();
    }

    public static void Load()
    {
        try
        {
            foreach (string line in File.ReadAllLines("rulet.cfg"))
            {
                string[] p = line.Split('=');
                if (p.Length != 2 || !int.TryParse(p[1], out int v)) continue;
                if (p[0] == "mouse") Mouse = Math.Clamp(v, 3, 30);
                else if (p[0] == "volume") Volume = Math.Clamp(v, 0, 10);
                else if (p[0] == "quality") Quality = Math.Clamp(v, 0, 2);
                else if (p[0] == "fps") Fps = Math.Clamp(v, 0, FpsSteps.Length - 1);
                else if (p[0] == "gun") Gun = Math.Clamp(v, 0, 1);
                else if (p[0] == "reload") ReloadKind = Math.Clamp(v, 0, 1);
                else if (p[0] == "voice") Voice = Math.Clamp(v, 0, 2);
                else if (p[0] == "vvol") VoiceVolume = Math.Clamp(v, 0, 10);
                else if (p[0] == "mic") MicLevel = Math.Clamp(v, 1, 10);
                else if (p[0] == "gore") Gore = v == 1;
                else if (p[0] == "blur") Blur = v == 1;
                else if (p[0] == "fullscreen") Fullscreen = v == 1;
                else if (p[0].StartsWith("key") && int.TryParse(p[0].Substring(3), out int a) && a >= 0 && a < Bind.Length) Bind[a] = (Keys)v;
            }
        }
        catch (Exception) { } // first start: keep the defaults
    }

    public static void Save()
    {
        var lines = new List<string> { "mouse=" + Mouse, "volume=" + Volume, "quality=" + Quality, "fps=" + Fps,
            "gun=" + Gun, "reload=" + ReloadKind, "voice=" + Voice, "vvol=" + VoiceVolume, "mic=" + MicLevel, "gore=" + (Gore ? 1 : 0), "blur=" + (Blur ? 1 : 0), "fullscreen=" + (Fullscreen ? 1 : 0) };
        for (int i = 0; i < Bind.Length; i++) lines.Add("key" + i + "=" + (int)Bind[i]);
        try { File.WriteAllLines("rulet.cfg", lines); }
        catch (Exception) { } // a read-only folder only means settings are not remembered
    }
}

// Sounds: our own small mixer, so sounds can be muffled and echo in a room.
// A .wav in sounds/rulet with the right name wins. An .mp3 is played by Windows without effects.
static class RuletSound
{
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern int mciSendString(string command, System.Text.StringBuilder answer, int size, IntPtr window);
    [StructLayout(LayoutKind.Sequential)] struct Format { public short tag, channels; public int rate, bytes; public short align, bits, extra; }
    [StructLayout(LayoutKind.Sequential)] struct Header { public IntPtr data; public int length, recorded; public IntPtr user; public int flags, loops; public IntPtr next, reserved; }
    [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr h, int device, ref Format f, IntPtr call, IntPtr user, int flags);
    [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr h, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr h, IntPtr header, int size);

    const int Rate = 44100, Block = 1024;
    class Voice { public float[] Data; public double At, Step; public float Loud; public bool Loop; public string Name; }
    static List<Voice> voices = new List<Voice>();
    static Dictionary<string, (float[] data, int rate)> sounds = new Dictionary<string, (float[], int)>();
    static HashSet<string> mp3 = new HashSet<string>();
    static readonly object gate = new object();
    static bool started;

    public static volatile float Muffle, Echo = 0.2f; // 0..1
    // one line of sound for each player, so two talking at once do not get chopped together
    class Speaker { public Queue<float> Talk = new Queue<float>(); public bool Running; public float Left = 1, Right = 1; }
    static Dictionary<uint, Speaker> speakers = new Dictionary<uint, Speaker>(); // locked by itself

    // a piece of somebody's voice, 16000 samples a second
    public static void Hear(uint who, short[] sound)
    {
        Start();
        lock (speakers)
        {
            if (!speakers.TryGetValue(who, out var s)) speakers[who] = s = new Speaker();
            foreach (short v in sound) s.Talk.Enqueue(v / 32768f);
            while (s.Talk.Count > 6400) s.Talk.Dequeue(); // never fall far behind
        }
    }

    // how loud that voice is in each ear
    public static void Aim(uint who, float left, float right)
    {
        lock (speakers) if (speakers.TryGetValue(who, out var s)) { s.Left = left; s.Right = right; }
    }

    public static void Forget(uint who) { lock (speakers) speakers.Remove(who); }
    public static void Forget() { lock (speakers) speakers.Clear(); }

    public static void Play(string name, float loud = 1) { Add(name, loud, false); }

    public static void Loop(string name, float loud)
    {
        lock (gate)
            foreach (Voice v in voices)
                if (v.Loop && v.Name == name) { v.Loud = loud; return; }
        Add(name, loud, true);
    }

    static void Add(string name, float loud, bool loop)
    {
        Start();
        string own = Path.Combine("sounds", "rulet", name + ".mp3");
        if (!File.Exists(Path.Combine("sounds", "rulet", name + ".wav")) && File.Exists(own))
        {
            if (mp3.Add(name)) mciSendString("open \"" + Path.GetFullPath(own) + "\" type mpegvideo alias " + name, null, 0, IntPtr.Zero);
            mciSendString("setaudio " + name + " volume to " + (int)(Options.Volume * 100 * loud), null, 0, IntPtr.Zero);
            mciSendString("play " + name + " from 0" + (loop ? " repeat" : ""), null, 0, IntPtr.Zero);
            return;
        }
        if (!sounds.TryGetValue(name, out var s)) sounds[name] = s = Read(name);
        lock (gate)
        {
            if (voices.Count > 24) voices.RemoveAt(voices.FindIndex(v => !v.Loop) is int i && i >= 0 ? i : 0);
            voices.Add(new Voice { Data = s.data, Step = (double)s.rate / Rate, Loud = loud, Loop = loop, Name = name });
        }
    }

    static (float[], int) Read(string name)
    {
        string file = Path.Combine("sounds", "rulet", name + ".wav");
        if (File.Exists(file))
            try { return Wave(File.ReadAllBytes(file)); }
            catch (Exception) { } // a strange file: use the built-in sound instead
        return (Make(name), Rate);
    }

    // PCM 8, 16, 24 bit or float wave files, mixed down to one channel
    static (float[], int) Wave(byte[] b)
    {
        int kind = 1, channels = 1, rate = Rate, bits = 16;
        for (int i = 12; i + 8 <= b.Length;)
        {
            string id = System.Text.Encoding.ASCII.GetString(b, i, 4);
            int size = BitConverter.ToInt32(b, i + 4);
            if (id == "fmt ")
            {
                kind = BitConverter.ToUInt16(b, i + 8); channels = BitConverter.ToInt16(b, i + 10);
                rate = BitConverter.ToInt32(b, i + 12); bits = BitConverter.ToInt16(b, i + 22);
                if (kind == 0xFFFE) kind = BitConverter.ToUInt16(b, i + 32);
            }
            else if (id == "data")
            {
                int step = bits / 8, count = Math.Min(size, b.Length - i - 8) / (step * channels);
                var d = new float[count];
                for (int n = 0; n < count; n++)
                    for (int c = 0; c < channels; c++)
                    {
                        int o = i + 8 + (n * channels + c) * step;
                        d[n] += (kind == 3 ? BitConverter.ToSingle(b, o) : bits == 8 ? (b[o] - 128) / 128f : bits == 16 ? BitConverter.ToInt16(b, o) / 32768f
                            : ((b[o] << 8 | b[o + 1] << 16 | b[o + 2] << 24) >> 8) / 8388608f) / channels;
                    }
                return (d, rate);
            }
            i += 8 + size + (size & 1);
        }
        throw new Exception("no sound data");
    }

    static void Start()
    {
        if (started) return;
        started = true;
        new System.Threading.Thread(Mix) { IsBackground = true, Priority = System.Threading.ThreadPriority.AboveNormal }.Start();
    }

    static void Mix()
    {
        var f = new Format { tag = 1, channels = 2, rate = Rate, bytes = Rate * 4, align = 4, bits = 16 };
        if (waveOutOpen(out IntPtr device, -1, ref f, IntPtr.Zero, IntPtr.Zero, 0) != 0) return; // no sound card
        int size = Marshal.SizeOf<Header>(), flagsAt = (int)Marshal.OffsetOf<Header>("flags");
        var headers = new IntPtr[4];
        for (int i = 0; i < headers.Length; i++)
        {
            headers[i] = Marshal.AllocHGlobal(size);
            Marshal.StructureToPtr(new Header { data = Marshal.AllocHGlobal(Block * 4), length = Block * 4 }, headers[i], false);
            waveOutPrepareHeader(device, headers[i], size);
        }
        var output = new short[Block * 2];
        double talkAt = 0;
        float said = 0, saidLeft = 0, saidRight = 0;
        var mix = new float[Block];
        // the room echo: four repeating delays, then two that smear them
        var comb = new[] { new float[1557], new float[1617], new float[1873], new float[2011] };
        var smear = new[] { new float[556], new float[225] };
        var soft = new float[4];
        float low1 = 0, low2 = 0, muffle = 0;
        long t = 0;
        var queued = new bool[headers.Length];
        while (true)
        {
            bool wrote = false;
            for (int h = 0; h < headers.Length; h++)
            {
                if (queued[h] && (Marshal.ReadInt32(headers[h], flagsAt) & 1) == 0) continue;
                Array.Clear(mix, 0, Block);
                lock (gate)
                    for (int v = voices.Count - 1; v >= 0; v--)
                    {
                        Voice s = voices[v];
                        for (int n = 0; n < Block; n++)
                        {
                            if (s.At >= s.Data.Length) { if (s.Loop && s.Data.Length > 0) s.At %= s.Data.Length; else break; }
                            mix[n] += s.Data[(int)s.At] * s.Loud;
                            s.At += s.Step;
                        }
                        if (!s.Loop && s.At >= s.Data.Length) voices.RemoveAt(v);
                    }
                float echo = Echo, want = Muffle, volume = Options.Volume / 10f;
                for (int n = 0; n < Block; n++, t++)
                {
                    // wait for a little to arrive first, so the voice does not stutter
                    talkAt += 16000.0 / Rate;
                    if (talkAt >= 1)
                    {
                        talkAt -= 1;
                        lock (speakers)
                        {
                            said = saidLeft = saidRight = 0;
                            foreach (Speaker p in speakers.Values)
                            {
                                if (p.Talk.Count > 1280) p.Running = true;
                                if (p.Talk.Count == 0) p.Running = false;
                                if (!p.Running) continue;
                                float one = p.Talk.Dequeue();
                                said += one; saidLeft += one * p.Left; saidRight += one * p.Right;
                            }
                        }
                    }
                    float dry = mix[n] * 0.8f + said * 0.12f, wet = 0;
                    for (int c = 0; c < 4; c++)
                    {
                        int at = (int)(t % comb[c].Length);
                        float old = comb[c][at];
                        soft[c] += (old - soft[c]) * 0.45f;
                        comb[c][at] = dry + soft[c] * 0.8f;
                        wet += old * 0.25f;
                    }
                    foreach (float[] line in smear)
                    {
                        int at = (int)(t % line.Length);
                        float old = line[at], into = wet + old * 0.5f;
                        line[at] = into;
                        wet = old - into * 0.5f;
                    }
                    float sound = dry + wet * echo;
                    muffle += (want - muffle) * 0.0002f;
                    // muffled: cut the high notes away
                    float k = 1 - muffle * 0.94f;
                    low1 += (sound - low1) * k;
                    low2 += (low1 - low2) * k;
                    float all = low2 * volume;
                    output[n * 2] = (short)(Math.Clamp(all + saidLeft, -1, 1) * 32000);
                    output[n * 2 + 1] = (short)(Math.Clamp(all + saidRight, -1, 1) * 32000);
                }
                Marshal.Copy(output, 0, Marshal.ReadIntPtr(headers[h]), Block * 2);
                waveOutWrite(device, headers[h], size);
                queued[h] = wrote = true;
            }
            if (!wrote) System.Threading.Thread.Sleep(4);
        }
    }

    static float[] Make(string name)
    {
        float seconds = name == "boom" ? 1.8f : name == "pump" ? 0.4f : name == "bang" ? 1.4f : name == "ring" || name == "ambient" ? 4 : name == "heart" ? 0.85f : name == "ding" || name == "splat" ? 0.5f : 0.08f;
        var s = new float[(int)(Rate * seconds)];
        var random = new Random(name.Length);
        float soft = 0;
        for (int i = 0; i < s.Length; i++)
        {
            float t = (float)i / Rate, noise = (float)random.NextDouble() * 2 - 1;
            soft += (noise - soft) * (name == "ambient" ? 0.01f : 0.12f);
            float Tone(float hz) { return MathF.Sin(MathF.Tau * hz * t); }
            float Thump(float from) { float u = t - from; return u < 0 ? 0 : MathF.Sin(MathF.Tau * 55 * u) * MathF.Exp(-u * 22); }
            s[i] = name switch
            {
                "bang" => noise * MathF.Exp(-t * 30) + soft * 1.8f * MathF.Exp(-t * 4) + Tone(60) * MathF.Exp(-t * 8),
                "boom" => noise * MathF.Exp(-t * 18) + soft * 2.6f * MathF.Exp(-t * 3) + Tone(42) * 1.3f * MathF.Exp(-t * 6),
                // two metal clacks: back, then forward
                "pump" => (noise * 0.7f + Tone(520) * 0.5f) * (MathF.Exp(-t * 45) + (t > 0.2f ? MathF.Exp(-(t - 0.2f) * 55) * 1.2f : 0)),
                "ring" => Tone(6200) * 0.18f * MathF.Exp(-t * 0.9f) * Math.Min(1, t * 3),
                "ambient" => soft * 0.5f + Tone(50) * 0.05f + Tone(100) * 0.02f,
                "heart" => Thump(0) * 1.4f + Thump(0.22f),
                "ding" => (Tone(1250) + Tone(2870) * 0.6f) * 0.5f * MathF.Exp(-t * 9),
                "splat" => soft * 2.5f * MathF.Exp(-t * 9),
                "hover" => Tone(620) * 0.25f * MathF.Exp(-t * 60),
                "select" => Tone(340) * 0.6f * MathF.Exp(-t * 35) + noise * 0.2f * MathF.Exp(-t * 90),
                "type" => noise * 0.3f * MathF.Exp(-t * 320),
                _ => (noise * 0.6f + Tone(name == "click" ? 1700 : name == "load" ? 900 : 3200)) * MathF.Exp(-t * 130) * (name == "tick" ? 0.35f : 0.8f),
            };
        }
        return s;
    }
}
