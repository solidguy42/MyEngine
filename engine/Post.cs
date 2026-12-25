using System;

// The scene is drawn off screen (smooth edges, very bright colors allowed), then finished by a shader
class Post
{
    uint smooth, colorBuffer, depthBuffer, plain, picture;
    int width, height, frame;
    float exposure = 1, wanted = 1;
    float[] average = new float[4];
    uint copy, copyColor, copyDepth;
    Shader shader = new Shader("shaders/post.vert", "shaders/post.frag");

    void Resize(int w, int h)
    {
        width = w; height = h;
        if (smooth == 0)
        {
            Gl.GenFramebuffers(1, out smooth); Gl.GenFramebuffers(1, out plain);
            Gl.GenRenderbuffers(1, out colorBuffer); Gl.GenRenderbuffers(1, out depthBuffer);
            Gl.glGenTextures(1, out picture);
            Gl.GenFramebuffers(1, out copy);
            Gl.glGenTextures(1, out copyColor); Gl.glGenTextures(1, out copyDepth);
        }
        Gl.BindRenderbuffer(0x8D41, colorBuffer);
        Gl.RenderbufferStorage(0x8D41, 8, 0x881A, w, h);
        Gl.BindRenderbuffer(0x8D41, depthBuffer);
        Gl.RenderbufferStorage(0x8D41, 8, 0x81A6, w, h);
        Gl.BindFramebuffer(0x8D40, smooth);
        Gl.FramebufferRenderbuffer(0x8D40, 0x8CE0, 0x8D41, colorBuffer);
        Gl.FramebufferRenderbuffer(0x8D40, 0x8D00, 0x8D41, depthBuffer);
        Gl.glBindTexture(0x0DE1, picture);
        Gl.glTexImage2D(0x0DE1, 0, 0x881A, w, h, 0, 0x1908, 0x1406, IntPtr.Zero);
        Gl.glTexParameteri(0x0DE1, 0x2801, 0x2701);
        Gl.glTexParameteri(0x0DE1, 0x2802, 0x812F);
        Gl.glTexParameteri(0x0DE1, 0x2803, 0x812F);
        Target(copyColor, 0x881A, 0x1908, 0x2601, w, h);
        Target(copyDepth, 0x81A6, 0x1902, 0x2600, w, h);
        Gl.BindFramebuffer(0x8D40, copy);
        Gl.FramebufferTexture(0x8D40, 0x8CE0, 0x0DE1, copyColor, 0);
        Gl.FramebufferTexture(0x8D40, 0x8D00, 0x0DE1, copyDepth, 0);
        Gl.BindFramebuffer(0x8D40, plain);
        Gl.FramebufferTexture(0x8D40, 0x8CE0, 0x0DE1, picture, 0);
    }

    void Target(uint texture, int inner, uint format, int filter, int w, int h)
    {
        Gl.glBindTexture(0x0DE1, texture);
        Gl.glTexImage2D(0x0DE1, 0, inner, w, h, 0, format, 0x1406, IntPtr.Zero);
        Gl.glTexParameteri(0x0DE1, 0x2801, filter);
        Gl.glTexParameteri(0x0DE1, 0x2800, filter);
        Gl.glTexParameteri(0x0DE1, 0x2802, 0x812F);
        Gl.glTexParameteri(0x0DE1, 0x2803, 0x812F);
    }

    // A picture of what is drawn so far, for reflections (unit 9, depth on unit 10)
    public void Copy()
    {
        Gl.BindFramebuffer(0x8CA8, smooth);
        Gl.BindFramebuffer(0x8CA9, copy);
        Gl.BlitFramebuffer(0, 0, width, height, 0, 0, width, height, 0x4100, 0x2600);
        Gl.BindFramebuffer(0x8D40, smooth);
        Gl.ActiveTexture(0x84C9); Gl.glBindTexture(0x0DE1, copyColor);
        Gl.ActiveTexture(0x84CA); Gl.glBindTexture(0x0DE1, copyDepth);
        Gl.ActiveTexture(0x84C0);
    }

    int camHeight, camYaw, camPitch, clock;
    public static bool Blur = true;
    public static bool Cinema = true; // F2
    float lastX, lastY, lastZ, lastTime, step, measured;
    int prevYaw, prevPitch, moveX, moveY, moveZ, blur;
    public void View(float x, float y, float z, float yaw, float pitch, float time)
    {
        step = Math.Max(0, Math.Min(0.1f, time - lastTime));
        prevYaw = camYaw; prevPitch = camPitch;
        moveX = (int)((x - lastX) * 10000); moveY = (int)((y - lastY) * 10000); moveZ = (int)((z - lastZ) * 10000);
        bool jumped = Math.Abs(x - lastX) + Math.Abs(y - lastY) + Math.Abs(z - lastZ) > 3;
        // same blur length at any frame rate (a 1/110 s shutter)
        blur = Blur && !jumped && step > 0 ? (int)(Math.Min(3f, 1f / 110 / step) * 1000) : 0;
        lastX = x; lastY = y; lastZ = z; lastTime = time;
        camHeight = (int)(y * 100);
        camYaw = (int)(yaw * Math.PI / 180 * 1000);
        camPitch = (int)(pitch * Math.PI / 180 * 1000);
        clock = (int)(time % 1000 * 1000);
    }

    public void Begin(int w, int h)
    {
        uint shadowTexture = Gl.BoundTexture();
        if (w != width || h != height) Resize(w, h);
        Gl.glBindTexture(0x0DE1, shadowTexture);
        Gl.BindFramebuffer(0x8D40, smooth);
        Gl.glClear(0x4100);
    }

    public void End()
    {
        // depth again, now with the water in it, for the effects below
        Gl.BindFramebuffer(0x8CA8, smooth);
        Gl.BindFramebuffer(0x8CA9, copy);
        Gl.BlitFramebuffer(0, 0, width, height, 0, 0, width, height, 0x0100, 0x2600);

        Gl.BindFramebuffer(0x8CA8, smooth);
        Gl.BindFramebuffer(0x8CA9, plain);
        Gl.BlitFramebuffer(0, 0, width, height, 0, 0, width, height, 0x4000, 0x2600);
        Gl.BindFramebuffer(0x8D40, 0);
        Gl.glBindTexture(0x0DE1, picture);
        Gl.GenerateMipmap(0x0DE1);
        shader.Use();
        shader.Set("picture", 0);
        shader.Set("depth", 10);
        shader.Set("shadowNear", 12);
        shader.Set("shadowFar", 11);
        shader.Set("cinema", Cinema ? 1 : 0);
        shader.Set("camHeight", camHeight);
        shader.Set("camYaw", camYaw);
        shader.Set("camPitch", camPitch);
        shader.Set("clock", clock);
        shader.Set("prevYaw", prevYaw);
        shader.Set("prevPitch", prevPitch);
        shader.Set("moveX", moveX);
        shader.Set("moveY", moveY);
        shader.Set("moveZ", moveZ);
        shader.Set("blur", blur);
        // the smallest copy of the picture is one pixel: the average of everything on screen
        measured += step;
        if (measured > 0.1f || frame++ == 0)
        {
            measured = 0;
            int last = (int)Math.Floor(Math.Log(Math.Max(width, height), 2));
            Gl.glGetTexImage(0x0DE1, last, 0x1908, 0x1406, average);
            float light = average[0] * 0.21f + average[1] * 0.72f + average[2] * 0.07f;
            if (light >= 0 && light < 1000) wanted = (float)Math.Max(0.8, Math.Min(1.15, Math.Sqrt(0.28 / (light + 0.01))));
        }
        exposure += (wanted - exposure) * Math.Min(1, 1.5f * step); // eyes adjust over a second or two
        shader.Set("exposure", (int)(exposure * 1000));
        shader.Set("width", width);
        shader.Set("height", height);
        Gl.glDisable(0x0B71);
        Gl.glBegin(0x0007);
        Gl.glVertex3f(-1, -1, 0); Gl.glVertex3f(1, -1, 0); Gl.glVertex3f(1, 1, 0); Gl.glVertex3f(-1, 1, 0);
        Gl.glEnd();
        Gl.glEnable(0x0B71);
    }
}
