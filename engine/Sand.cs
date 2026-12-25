using System;
using System.Runtime.InteropServices;

// Remembers where the beach sand has been pressed down (a 96 x 96 m picture)
static class Sand
{
    const int Size = 1024;
    static byte[] map = new byte[Size * Size];
    static uint texture;
    static bool dirty = true, left;
    static float lastX, lastZ, fade;

    public static void Clear() { Array.Clear(map, 0, map.Length); dirty = true; }

    static void Press(float x, float z, float radius)
    {
        float scale = Size / 96f, cx = (x + 48) * scale, cz = (z + 48) * scale, r = radius * scale;
        for (int j = Math.Max(0, (int)(cz - r)); j <= Math.Min(Size - 1, (int)(cz + r)); j++)
            for (int i = Math.Max(0, (int)(cx - r)); i <= Math.Min(Size - 1, (int)(cx + r)); i++)
            {
                float d = ((i - cx) * (i - cx) + (j - cz) * (j - cz)) / (r * r);
                if (d >= 1) continue;
                byte v = (byte)(255 * Math.Min(1, (1 - d) * 2));
                if (v > map[j * Size + i]) { map[j * Size + i] = v; dirty = true; }
            }
    }

    public static void Step(Scene scene, Player player, float seconds)
    {
        fade += seconds;
        if (fade > 0.5f) // old marks slowly fill in
        {
            fade = 0;
            for (int i = 0; i < map.Length; i++)
                if (map[i] > 0) { map[i]--; dirty = true; }
        }
        foreach (GameObject beach in scene.Objects)
        {
            if (!beach.IsBeach) continue;
            float dx = player.X - lastX, dz = player.Z - lastZ, far = (float)Math.Sqrt(dx * dx + dz * dz);
            if (far > 0.65f && Math.Abs(player.Y - beach.TopAt(player.X, player.Z)) < 0.25f)
            {
                left = !left;
                float side = (left ? 0.16f : -0.16f) / far;
                Press(player.X - dz * side, player.Z + dx * side, 0.19f);
                lastX = player.X; lastZ = player.Z;
            }
            foreach (GameObject o in scene.Objects)
                if (o != beach && o.Physics && o.Y - o.SizeY / 2 - beach.TopAt(o.X, o.Z) < 0.15f)
                    Press(o.X, o.Z, Math.Min(1.2f, Math.Max(0.2f, Math.Min(o.SizeX, o.SizeZ) * 0.6f)));
        }
    }

    // Send the picture to the graphics card (texture unit 5)
    public static void Bind()
    {
        Gl.ActiveTexture(0x84C5);
        if (texture == 0) Gl.glGenTextures(1, out texture);
        Gl.glBindTexture(0x0DE1, texture);
        if (dirty)
        {
            GCHandle pin = GCHandle.Alloc(map, GCHandleType.Pinned);
            Gl.glTexImage2D(0x0DE1, 0, 0x1909, Size, Size, 0, 0x1909, 0x1401, pin.AddrOfPinnedObject());
            pin.Free();
            Gl.glTexParameteri(0x0DE1, 0x2801, 0x2601);
            Gl.glTexParameteri(0x0DE1, 0x2800, 0x2601);
            Gl.glTexParameteri(0x0DE1, 0x2802, 0x812F);
            Gl.glTexParameteri(0x0DE1, 0x2803, 0x812F);
            dirty = false;
        }
        Gl.ActiveTexture(0x84C0);
    }
}
