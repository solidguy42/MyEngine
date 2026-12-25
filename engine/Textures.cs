using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Real photo textures: color, plus bumps (rgb) and roughness (alpha)
static class Textures
{
    static uint[] color = new uint[6], bumps = new uint[6];

    public static void Load(Shader shader)
    {
        string[] names = { null, "grass", "wood", "stone", "sand", null };
        for (int i = 0; i < names.Length; i++)
        {
            if (names[i] == null) continue;
            string file = "textures/" + names[i];
            using (Bitmap c = Open(file + "_color.jpg")) color[i] = Upload(c, null);
            using (Bitmap n = Open(file + "_normal.jpg"))
            using (Bitmap r = Open(file + "_rough.jpg")) bumps[i] = Upload(n, r);
        }
        shader.Use();
        shader.Set("colorMap", 1);
        shader.Set("bumpMap", 2);
    }

    static Bitmap Open(string file)
    {
        Bitmap b = new Bitmap(file);
        b.RotateFlip(RotateFlipType.RotateNoneFlipY); // OpenGL counts rows from the bottom
        return b;
    }

    public static uint Single(string file)
    {
        using (Bitmap b = Open(file)) return Upload(b, null);
    }

    static byte[] Pixels(Bitmap b)
    {
        BitmapData d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        byte[] bytes = new byte[d.Stride * b.Height];
        Marshal.Copy(d.Scan0, bytes, 0, bytes.Length);
        b.UnlockBits(d);
        return bytes;
    }

    static uint Upload(Bitmap image, Bitmap alpha)
    {
        byte[] p = Pixels(image);
        if (alpha != null)
        {
            byte[] a = Pixels(alpha);
            for (int i = 0; i < p.Length; i += 4) p[i + 3] = a[i];
        }
        uint id;
        Gl.glGenTextures(1, out id);
        Gl.glBindTexture(0x0DE1, id);
        GCHandle pin = GCHandle.Alloc(p, GCHandleType.Pinned);
        Gl.glTexImage2D(0x0DE1, 0, 0x8058, image.Width, image.Height, 0, 0x80E1, 0x1401, pin.AddrOfPinnedObject());
        pin.Free();
        Gl.GenerateMipmap(0x0DE1); // smaller copies, so far surfaces don't flicker
        Gl.glTexParameteri(0x0DE1, 0x2801, 0x2703);
        Gl.glTexParameteri(0x0DE1, 0x2800, 0x2601);
        Gl.glTexParameteri(0x0DE1, 0x84FE, 8); // stays sharp at low angles
        Gl.glBindTexture(0x0DE1, 0);
        return id;
    }

    public static void Use(int material)
    {
        Gl.ActiveTexture(0x84C1); Gl.glBindTexture(0x0DE1, color[material]);
        Gl.ActiveTexture(0x84C2); Gl.glBindTexture(0x0DE1, bumps[material]);
        Gl.ActiveTexture(0x84C0);
    }
}
