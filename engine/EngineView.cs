using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

// The heart of the engine: 3D view + loop. Editors and games build on top of this.
abstract class EngineView : Control
{
    IntPtr dc;
    Stopwatch clock = Stopwatch.StartNew();
    double last;
    bool ready;
    Timer timer = new Timer();

    protected EngineView()
    {
        SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Selectable, true);
    }

    protected override CreateParams CreateParams
    {
        get { CreateParams p = base.CreateParams; p.ClassStyle |= 0x20; return p; }
    }

    protected abstract void Start();
    protected abstract void Step(float seconds);
    protected abstract void Render();

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            dc = Gl.GetDC(Handle);
            Gl.PixelFormat f = new Gl.PixelFormat();
            f.size = 40; f.version = 1; f.flags = 0x25; f.colorBits = 32; f.depthBits = 24;
            Gl.SetPixelFormat(dc, Gl.ChoosePixelFormat(dc, ref f), ref f);
            Gl.wglMakeCurrent(dc, Gl.wglCreateContext(dc));
            Gl.LoadShaderFunctions();
            Gl.glEnable(0x0B71); // near things hide far things
            Start();
            ready = true;
            timer.Interval = 15;
            timer.Tick += (s, a) => { if (clock.Elapsed.TotalSeconds - last > 0.1) Invalidate(); }; // only if the loop stalls
            timer.Start();
            Gl.VSyncOff();
            timeBeginPeriod(1);
            Application.Idle += Run;
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Engine error");
            Application.Exit();
        }
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct Message { public IntPtr window; public uint id; public IntPtr w, l; public uint time; public int x, y; }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool PeekMessage(out Message m, IntPtr window, uint min, uint max, uint remove);

    // draw frame after frame for as long as Windows has nothing else for us to do
    public static int FpsLimit = 144; // 0 = no limit
    [System.Runtime.InteropServices.DllImport("winmm.dll")]
    static extern uint timeBeginPeriod(uint milliseconds); // makes short sleeps accurate
    double next;

    void Run(object sender, EventArgs e)
    {
        Message m;
        while (ready && !IsDisposed && Visible && FindForm() != null
            && FindForm().WindowState != FormWindowState.Minimized && !PeekMessage(out m, IntPtr.Zero, 0, 0, 0))
        {
            if (FpsLimit > 0)
            {
                double wait = next - clock.Elapsed.TotalSeconds;
                if (wait > 0) { if (wait > 0.002) System.Threading.Thread.Sleep(1); continue; }
                next = Math.Max(next + 1.0 / FpsLimit, clock.Elapsed.TotalSeconds);
            }
            Invalidate();
            Update();
        }
    }

    string title;
    int frames;
    double counted;

    void CountFrames(double now)
    {
        frames++;
        Form form = FindForm();
        if (form == null || now - counted < 0.5) return;
        if (title == null) title = form.Text;
        form.Text = title + "  |  " + PhysicsCheck.Status + "  |  FPS: " + (int)(frames / (now - counted));
        frames = 0;
        counted = now;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (!ready || ClientSize.Height == 0) return;
        double now = clock.Elapsed.TotalSeconds;
        Step((float)Math.Min(now - last, 0.1));
        last = now;
        CountFrames(now);

        Gl.glViewport(0, 0, ClientSize.Width, ClientSize.Height);
        Gl.glClearColor(0.45f, 0.65f, 0.9f, 1);
        Gl.glClear(0x4100);

        double aspect = (double)ClientSize.Width / ClientSize.Height, h = 0.06;
        Gl.glMatrixMode(0x1701);
        Gl.glLoadIdentity();
        Gl.glFrustum(-h * aspect, h * aspect, -h, h, 0.1, 500);
        Gl.glMatrixMode(0x1700);
        Gl.glLoadIdentity();

        Render();
        Gl.SwapBuffers(dc);
    }
}
