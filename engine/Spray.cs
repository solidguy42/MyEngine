using System;
using System.Collections.Generic;

// Splashes: thousands of tiny streaking droplets plus ragged sheets of white water
static class Spray
{
    class Drop { public float X, Y, Z, VX, VY, VZ, Floor, Size, Seed, Age, Life; public bool Sheet; }
    static List<Drop> drops = new List<Drop>();
    static Random random = new Random();
    static Shader shader;

    static float Next() { return (float)random.NextDouble(); }

    // A crown: water is thrown up and outwards from a ring around the hit
    public static void Emit(float x, float top, float z, float radius, int count, float speed)
    {
        speed = Math.Min(speed, 9);
        for (int i = 0; i < count * 4 && drops.Count < 5000; i++)
        {
            bool sheet = i % 14 == 0 && (count > 10 || Next() < 0.25f);
            double angle = Next() * Math.PI * 2;
            float cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle);
            float ring = radius * (0.7f + Next() * 0.5f), outward = speed * Next() * (sheet ? 0.12f : 0.35f);
            drops.Add(new Drop { X = x + cos * ring, Y = top + 0.03f, Z = z + sin * ring, Floor = top, Sheet = sheet,
                VX = cos * outward, VZ = sin * outward, VY = speed * (0.15f + Next() * (sheet ? 0.25f : 0.55f)),
                Size = sheet ? 0.12f + Next() * 0.15f : 0.004f + Next() * Next() * 0.016f,
                Seed = Next() * 50, Life = sheet ? 0.35f + Next() * 0.3f : 3 });
        }
    }

    public static void Step(float seconds)
    {
        for (int i = drops.Count - 1; i >= 0; i--)
        {
            Drop d = drops[i];
            d.Age += seconds;
            d.VY -= 9.8f * seconds;
            d.X += d.VX * seconds; d.Y += d.VY * seconds; d.Z += d.VZ * seconds;
            if (d.Age < d.Life && (d.Y > d.Floor || d.VY > 0)) continue;
            if (random.Next(12) == 0) Water.Disturb(d.X, d.Z, 0.1f, 0.1f, 0.01f, 0.05f);
            drops.RemoveAt(i);
        }
    }

    public static void Load() { shader = new Shader("shaders/drop.vert", "shaders/drop.frag"); }

    public static void Draw()
    {
        shader.Use();
        Gl.glEnable(0x0BE2);
        Gl.glBlendFunc(0x0302, 0x0303);
        Gl.glDepthMask(0);
        Pass(true);
        Pass(false);
        Gl.glDepthMask(1);
        Gl.glDisable(0x0BE2);
    }

    static void Pass(bool sheet)
    {
        shader.Set("sheet", sheet ? 1 : 0);
        Gl.glBegin(0x0007);
        foreach (Drop d in drops)
        {
            if (d.Sheet != sheet) continue;
            float size = sheet ? d.Size * (1 + d.Age * 2) : d.Size;
            float fade = sheet ? Math.Max(0, 1 - d.Age / d.Life) : 1;
            Gl.glNormal3f(d.VX, d.VY, d.VZ);
            Gl.glTexCoord2f(d.Seed, 0);
            for (int c = 0; c < 4; c++)
            {
                Gl.glColor4f(c == 1 || c == 2 ? 1 : 0, c > 1 ? 1 : 0, size, fade);
                Gl.glVertex3f(d.X, d.Y, d.Z);
            }
        }
        Gl.glEnd();
    }
}
