using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// Plays the MP3 files with Windows itself; every play gets a slightly different pitch and volume
static class Sound
{
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern int mciSendString(string command, StringBuilder answer, int size, IntPtr window);

    static Random random = new Random();
    static bool ready;
    static int nextSplash, stepLength;
    static DateTime lastSplash;

    static void Do(string command) { mciSendString(command, null, 0, IntPtr.Zero); }

    static void Open(string file, string name)
    {
        Do("open \"" + Path.Combine(Application.StartupPath, "sounds", file) + "\" type mpegvideo alias " + name);
    }

    static void Load()
    {
        if (ready) return;
        ready = true;
        for (int i = 0; i < 4; i++) Open("splash.mp3", "splash" + i);
        Open("step.mp3", "step");
        Do("set step time format milliseconds");
        StringBuilder answer = new StringBuilder(32);
        mciSendString("status step length", answer, 32, IntPtr.Zero);
        int.TryParse(answer.ToString(), out stepLength);
        // two copies of the sea at different speeds, so the loop is hard to notice
        foreach (string name in new string[] { "sea1", "sea2", "fire" })
        {
            Open(name == "fire" ? "fire.mp3" : "waves.mp3", name);
            Do("setaudio " + name + " volume to 0");
            if (name == "sea2") Do("set sea2 speed 870");
            Do("play " + name + " repeat");
        }
    }

    static int Volume(float v) { return (int)(Math.Max(0, Math.Min(1, v)) * 1000); }

    public static void Loops(float sea, float fire)
    {
        Load();
        Do("setaudio sea1 volume to " + Volume(sea * 0.6f));
        Do("setaudio sea2 volume to " + Volume(sea * 0.35f));
        Do("setaudio fire volume to " + Volume(fire));
    }

    public static void Quiet() { if (ready) Loops(0, 0); }

    public static void Splash(float strength)
    {
        if ((DateTime.UtcNow - lastSplash).TotalSeconds < 0.15) return;
        lastSplash = DateTime.UtcNow;
        Load();
        string name = "splash" + (nextSplash++ % 4);
        // big hits sound deeper and louder
        Do("set " + name + " speed " + (int)(1250 - 450 * Math.Min(1, strength) + random.Next(-120, 121)));
        Do("setaudio " + name + " volume to " + Volume(0.25f + strength * 0.7f + random.Next(-10, 11) / 100f));
        Do("play " + name + " from 0");
    }

    // a different short piece of the walking recording each time
    public static void Step()
    {
        Load();
        int start = random.Next(Math.Max(1, stepLength - 400));
        Do("set step speed " + random.Next(880, 1121));
        Do("setaudio step volume to " + random.Next(250, 401));
        Do("play step from " + start + " to " + Math.Min(stepLength, start + 350));
    }
}
