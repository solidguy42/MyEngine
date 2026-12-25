using System;
using System.Runtime.InteropServices;
using System.Text;

// Everything that talks to Windows and OpenGL lives here
static class Gl
{
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    public struct PixelFormat
    {
        [FieldOffset(0)] public ushort size;
        [FieldOffset(2)] public ushort version;
        [FieldOffset(4)] public uint flags;
        [FieldOffset(9)] public byte colorBits;
        [FieldOffset(23)] public byte depthBits;
    }

    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr window);
    [DllImport("gdi32.dll")] public static extern int ChoosePixelFormat(IntPtr dc, ref PixelFormat f);
    [DllImport("gdi32.dll")] public static extern bool SetPixelFormat(IntPtr dc, int n, ref PixelFormat f);
    [DllImport("gdi32.dll")] public static extern bool SwapBuffers(IntPtr dc);
    const string GL = "opengl32.dll";
    [DllImport(GL)] public static extern IntPtr wglCreateContext(IntPtr dc);
    [DllImport(GL)] public static extern bool wglMakeCurrent(IntPtr dc, IntPtr context);
    [DllImport(GL)] static extern IntPtr wglGetProcAddress(string name);
    [DllImport(GL)] public static extern void glClear(uint mask);
    [DllImport(GL)] public static extern void glClearColor(float r, float g, float b, float a);
    [DllImport(GL)] public static extern void glEnable(uint cap);
    [DllImport(GL)] public static extern void glDisable(uint cap);
    [DllImport(GL)] public static extern void glDepthMask(byte write);
    [DllImport(GL)] public static extern void glBlendFunc(uint source, uint target);
    [DllImport(GL)] public static extern void glViewport(int x, int y, int w, int h);
    [DllImport(GL)] public static extern void glMatrixMode(uint mode);
    [DllImport(GL)] public static extern void glLoadIdentity();
    [DllImport(GL)] public static extern void glFrustum(double l, double r, double b, double t, double n, double f);
    [DllImport(GL)] public static extern void glTranslatef(float x, float y, float z);
    [DllImport(GL)] public static extern void glRotatef(float angle, float x, float y, float z);
    [DllImport(GL)] public static extern void glBegin(uint mode);
    [DllImport(GL)] public static extern void glEnd();
    [DllImport(GL)] public static extern void glColor3f(float r, float g, float b);
    [DllImport(GL)] public static extern void glColor4f(float r, float g, float b, float a);
    [DllImport(GL)] public static extern void glNormal3f(float x, float y, float z);
    [DllImport(GL)] public static extern void glVertex3f(float x, float y, float z);

    [DllImport(GL)] public static extern void glPushMatrix();
    [DllImport(GL)] public static extern void glPopMatrix();
    [DllImport(GL)] public static extern void glScalef(float x, float y, float z);
    [System.Runtime.InteropServices.DllImport("opengl32.dll")] public static extern void glMultMatrixf(float[] m);
    [DllImport(GL)] public static extern uint glGenLists(int count);
    [DllImport(GL)] public static extern void glNewList(uint list, uint mode);
    [DllImport(GL)] public static extern void glEndList();
    [DllImport(GL)] public static extern void glCallList(uint list);
    [DllImport(GL)] public static extern void glLightfv(uint light, uint name, float[] values);
    [DllImport(GL)] public static extern void glOrtho(double l, double r, double b, double t, double n, double f);
    [DllImport(GL)] public static extern void glGenTextures(int n, out uint id);
    [DllImport(GL)] public static extern void glBindTexture(uint target, uint id);
    [DllImport(GL)] public static extern void glTexImage2D(uint target, int level, int format, int w, int h, int border, uint dataFormat, uint type, IntPtr data);
    [DllImport(GL)] public static extern void glTexParameteri(uint target, uint name, int value);
    [DllImport(GL)] public static extern void glDrawBuffer(uint mode);
    [DllImport(GL)] public static extern void glAlphaFunc(uint test, float value);
    [DllImport(GL)] public static extern void glGetTexImage(uint target, int level, uint format, uint type, float[] pixels);
    [DllImport(GL)] public static extern void glReadBuffer(uint mode);

    public delegate void GenF(int n, out uint id);
    public delegate void Tex2DF(uint target, uint attachment, uint textureTarget, uint texture, int level);
    public delegate int FindF(uint program, string name);
    public delegate void SetF(int location, int value);
    public static FindF GetUniformLocation;
    public static SetF Uniform1i;
    public static OneF ActiveTexture, GenerateMipmap;

    public static void VSyncOff()
    {
        IntPtr p = wglGetProcAddress("wglSwapIntervalEXT");
        if (p != IntPtr.Zero) ((OneF)Marshal.GetDelegateForFunctionPointer(p, typeof(OneF)))(0); // the FPS limit in EngineView does the pacing
    }
    public delegate void StorageF(uint target, int samples, uint format, int w, int h);
    public delegate void AttachF(uint target, uint attachment, uint bufferTarget, uint buffer);
    public delegate void BlitF(int a, int b, int c, int d, int e, int f, int g, int h, uint mask, uint filter);
    public static GenF GenRenderbuffers;
    public static TwoF BindRenderbuffer;
    public static StorageF RenderbufferStorage;
    public static AttachF FramebufferRenderbuffer;
    public static BlitF BlitFramebuffer;
    [DllImport(GL)] static extern void glGetIntegerv(uint name, out int value);
    public static uint BoundTexture() { int id; glGetIntegerv(0x8069, out id); return (uint)id; }
    [DllImport(GL)] public static extern void glTexCoord2f(float u, float v);
    public static GenF GenFramebuffers;
    public static TwoF BindFramebuffer;
    public static Tex2DF FramebufferTexture;

    // Shader functions are newer, so we have to ask the graphics driver for them
    public delegate uint CreateShaderF(uint type);
    public delegate void ShaderSourceF(uint shader, int count, string[] source, int[] length);
    public delegate void OneF(uint id);
    public delegate void TwoF(uint a, uint b);
    public delegate uint CreateProgramF();
    public delegate void GetivF(uint id, uint name, out int value);
    public delegate void LogF(uint id, int max, IntPtr length, StringBuilder log);

    public static CreateShaderF CreateShader;
    public static ShaderSourceF ShaderSource;
    public static OneF CompileShader, LinkProgram, UseProgram;
    public static TwoF AttachShader;
    public static CreateProgramF CreateProgram;
    public static GetivF GetShaderiv, GetProgramiv;
    public static LogF GetShaderLog, GetProgramLog;

    static T Load<T>(string name) where T : class
    {
        IntPtr p = wglGetProcAddress(name);
        if (p == IntPtr.Zero) throw new Exception("Graphics driver is missing: " + name);
        return Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
    }

    public static void LoadShaderFunctions()
    {
        GetUniformLocation = Load<FindF>("glGetUniformLocation");
        Uniform1i = Load<SetF>("glUniform1i");
        ActiveTexture = Load<OneF>("glActiveTexture");
        GenerateMipmap = Load<OneF>("glGenerateMipmap");
        GenRenderbuffers = Load<GenF>("glGenRenderbuffers");
        BindRenderbuffer = Load<TwoF>("glBindRenderbuffer");
        RenderbufferStorage = Load<StorageF>("glRenderbufferStorageMultisample");
        FramebufferRenderbuffer = Load<AttachF>("glFramebufferRenderbuffer");
        BlitFramebuffer = Load<BlitF>("glBlitFramebuffer");
        GenFramebuffers = Load<GenF>("glGenFramebuffers");
        BindFramebuffer = Load<TwoF>("glBindFramebuffer");
        FramebufferTexture = Load<Tex2DF>("glFramebufferTexture2D");
        CreateShader = Load<CreateShaderF>("glCreateShader");
        ShaderSource = Load<ShaderSourceF>("glShaderSource");
        CompileShader = Load<OneF>("glCompileShader");
        LinkProgram = Load<OneF>("glLinkProgram");
        UseProgram = Load<OneF>("glUseProgram");
        AttachShader = Load<TwoF>("glAttachShader");
        CreateProgram = Load<CreateProgramF>("glCreateProgram");
        GetShaderiv = Load<GetivF>("glGetShaderiv");
        GetProgramiv = Load<GetivF>("glGetProgramiv");
        GetShaderLog = Load<LogF>("glGetShaderInfoLog");
        GetProgramLog = Load<LogF>("glGetProgramInfoLog");
    }
}
