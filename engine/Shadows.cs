using System;

// Shadow map: first look at the world from the sun and remember what it can see
class Shadows
{
    // Two maps around the camera: a very fine one for close shadows, a wide one for the rest
    const int Size = 4096, FarSize = 2048;
    const float Near = 22, Far = 80; // half width in meters
    uint texture, buffer, farTexture, farBuffer;

    public Shadows()
    {
        Make(Size, out texture, out buffer);
        Make(FarSize, out farTexture, out farBuffer);
    }

    static void Make(int size, out uint texture, out uint buffer)
    {
        Gl.glGenTextures(1, out texture);
        Gl.glBindTexture(0x0DE1, texture);
        Gl.glTexImage2D(0x0DE1, 0, 0x81A6, size, size, 0, 0x1902, 0x1406, IntPtr.Zero);
        Gl.glTexParameteri(0x0DE1, 0x2801, 0x2600);
        Gl.glTexParameteri(0x0DE1, 0x2800, 0x2600);
        Gl.glTexParameteri(0x0DE1, 0x2802, 0x812F);
        Gl.glTexParameteri(0x0DE1, 0x2803, 0x812F);
        Gl.GenFramebuffers(1, out buffer);
        Gl.BindFramebuffer(0x8D40, buffer);
        Gl.FramebufferTexture(0x8D40, 0x8D00, 0x0DE1, texture, 0);
        Gl.glDrawBuffer(0);
        Gl.glReadBuffer(0);
        Gl.BindFramebuffer(0x8D40, 0);
    }

    static void SunProjection(float half)
    {
        Gl.glOrtho(-half, half, -half, half, 1, 200);
    }

    static void SunView(Camera c)
    {
        Gl.glTranslatef(0, 0, -100);
        float[] s = SkyTime.LightDir;
        Gl.glRotatef((float)(Math.Asin(s[1]) * 180 / Math.PI), 1, 0, 0);
        Gl.glRotatef((float)(-Math.Atan2(s[0], s[2]) * 180 / Math.PI), 0, 1, 0);
        Gl.glTranslatef(-c.X, 0, -c.Z); // shadows follow the camera
    }

    static void Look(Scene scene, Camera c, uint buffer, int size, float half)
    {
        Gl.BindFramebuffer(0x8D40, buffer);
        Gl.glViewport(0, 0, size, size);
        Gl.glClear(0x0100);
        Gl.glMatrixMode(0x1701); Gl.glPushMatrix(); Gl.glLoadIdentity(); SunProjection(half);
        Gl.glMatrixMode(0x1700); Gl.glPushMatrix(); Gl.glLoadIdentity(); SunView(c);
        scene.Draw(false);
        Gl.glPopMatrix();
        Gl.glMatrixMode(0x1701); Gl.glPopMatrix();
    }

    public void Draw(Scene scene, Camera c, int width, int height)
    {
        Gl.glBindTexture(0x0DE1, 0);
        Gl.UseProgram(0);
        Gl.glMatrixMode(0x1702); Gl.glLoadIdentity();
        Look(scene, c, farBuffer, FarSize, Far);
        Look(scene, c, buffer, Size, Near);

        Gl.BindFramebuffer(0x8D40, 0);
        Gl.glViewport(0, 0, width, height);
        Gl.ActiveTexture(0x84CB); Gl.glBindTexture(0x0DE1, farTexture); // unit 11
        Gl.ActiveTexture(0x84CC); Gl.glBindTexture(0x0DE1, texture); // unit 12, for the light beams
        Gl.ActiveTexture(0x84C0);
        Gl.glBindTexture(0x0DE1, texture);

        // Matrix that turns "where the camera sees it" into "where the sun sees it"
        Gl.glMatrixMode(0x1702);
        Gl.glLoadIdentity();
        Gl.glTranslatef(0.5f, 0.5f, 0.5f);
        Gl.glScalef(0.5f, 0.5f, 0.5f);
        SunProjection(Near);
        SunView(c);
        Gl.glTranslatef(c.X, c.Y, c.Z);
        Gl.glRotatef(-c.Yaw, 0, 1, 0);
        Gl.glRotatef(c.Pitch, 1, 0, 0);
        Gl.glMatrixMode(0x1700);
    }
}
