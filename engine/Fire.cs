using System;
using System.Collections.Generic;

// Burning wood: spreading, going out in water, flame particles
class Fire
{
    class Flame { public float X, Y, Z, Age, Life, Size; }
    List<Flame> flames = new List<Flame>(); // only the flying sparks
    List<GameObject> burning = new List<GameObject>();
    uint flipbook;
    Random random = new Random();
    float spawnTimer;

    float Around(float size) { return ((float)random.NextDouble() - 0.5f) * size; }

    static bool Near(GameObject a, GameObject b, float gap)
    {
        return Math.Abs(a.X - b.X) < a.HalfX + b.HalfX + gap
            && Math.Abs(a.Y - b.Y) < a.HalfY + b.HalfY + gap
            && Math.Abs(a.Z - b.Z) < a.HalfZ + b.HalfZ + gap;
    }

    // play = true: fire spreads and burns things up. In the editor it only flickers.
    public void Step(Scene scene, float t, bool play)
    {
        spawnTimer += t;
        bool spawn = spawnTimer > 0.03f;
        if (spawn) spawnTimer = 0;
        foreach (GameObject o in scene.Objects.ToArray())
        {
            if (!o.OnFire) continue;
            foreach (GameObject w in scene.Objects)
                if (w.Material == 5 && Near(o, w, -0.05f)) o.OnFire = false;
            if (!o.OnFire) continue;
            if (spawn && flames.Count < 600 && random.Next(3) == 0)
            {
                Vec p = new Vec(o.X, o.Y, o.Z) + o.AxisX * Around(o.SizeX) + o.AxisY * Around(o.SizeY) + o.AxisZ * Around(o.SizeZ);
                flames.Add(new Flame { X = p.X, Y = p.Y + 0.15f, Z = p.Z, Life = 1 + (float)random.NextDouble() * 1.5f, Size = 0.012f });
            }
            if (!play) continue;
            o.BurnTime += t;
            if (o.BurnTime > 2)
                foreach (GameObject other in scene.Objects)
                    if (other.Material == 2 && !other.OnFire && Near(o, other, 0.6f) && random.NextDouble() < t) other.OnFire = true;
            float dark = 1 - 0.12f * t; // wood turns black
            o.Color = System.Drawing.Color.FromArgb((int)(o.Color.R * dark), (int)(o.Color.G * dark), (int)(o.Color.B * dark));
            if (o.BurnTime > 12) scene.Objects.Remove(o); // burned away
        }
        burning.Clear();
        foreach (GameObject o in scene.Objects)
            if (o.OnFire) burning.Add(o);
        for (int i = flames.Count - 1; i >= 0; i--)
        {
            Flame f = flames[i];
            f.Age += t;
            f.Y += 1.6f * t;
            f.X += Around(0.8f) * t; f.Z += Around(0.8f) * t;
            if (f.Age > f.Life) flames.RemoveAt(i);
        }
    }

    public void Clear() { flames.Clear(); burning.Clear(); }

    // A fixed "random" number for tongue i, so flames stay where they are
    static float Pick(int i, int k)
    {
        double v = Math.Sin(i * 12.9898 + k * 78.233) * 43758.5453;
        return (float)(v - Math.Floor(v));
    }

    // One upright picture that always faces the camera
    static void Card(float x, float y, float z, float rx, float rz, float w, float h)
    {
        for (int i = 0; i < 4; i++)
        {
            float u = i == 1 || i == 2 ? 1 : -1, v = i >= 2 ? 1 : -1;
            Gl.glNormal3f(u, v, 0);
            Gl.glVertex3f(x + rx * u * w, y + (v + 1) * h / 2, z + rz * u * w);
        }
    }

    public void Draw(Shader shader, Camera c)
    {
        if (flipbook == 0) flipbook = Textures.Single("textures/fire.jpg");
        double yaw = c.Yaw * Math.PI / 180;
        float rx = (float)Math.Cos(yaw), rz = (float)Math.Sin(yaw);
        shader.Use();
        shader.Set("flipbook", 0);
        Gl.glBindTexture(0x0DE1, flipbook);
        Gl.glEnable(0x0BE2);
        Gl.glBlendFunc(0x0302, 1); // flames add light
        Gl.glDepthMask(0);
        Gl.glBegin(0x0007);
        foreach (GameObject o in burning)
        {
            // tongues are spread along the two longest sides of the object, on its upper face
            float length = Math.Max(o.SizeX, Math.Max(o.SizeY, o.SizeZ));
            int count = Math.Max(5, Math.Min(90, (int)(length * 14)));
            float grow = Math.Max(0.45f, Math.Min(1, 0.45f + o.BurnTime / 4));
            for (int i = 0; i < count; i++)
            {
                float along = (i + Pick(i, 1)) / count - 0.5f;
                Vec p = new Vec(o.X, o.Y, o.Z);
                if (o.SizeX >= o.SizeY && o.SizeX >= o.SizeZ)
                    p = p + o.AxisX * (along * o.SizeX) + o.AxisZ * ((Pick(i, 2) - 0.5f) * o.SizeZ) + o.AxisY * (o.SizeY * 0.4f);
                else if (o.SizeZ >= o.SizeY)
                    p = p + o.AxisZ * (along * o.SizeZ) + o.AxisX * ((Pick(i, 2) - 0.5f) * o.SizeX) + o.AxisY * (o.SizeY * 0.4f);
                else // standing things, like a palm trunk, burn all the way up
                    p = p + o.AxisY * (along * o.SizeY) + o.AxisX * ((Pick(i, 2) - 0.5f) * o.SizeX) + o.AxisZ * ((Pick(i, 3) - 0.5f) * o.SizeZ);
                float big = Pick(i, 4);
                float w = (0.09f + big * big * 0.2f) * grow;
                Gl.glColor4f(Pick(i, 5), 1.3f, 0, 1);
                Card(p.X, p.Y - w * 0.25f, p.Z, rx, rz, w, w * 3.4f);
            }
        }
        foreach (Flame f in flames)
        {
            Gl.glColor4f(f.Age / f.Life, 0, 1, 1);
            Card(f.X, f.Y, f.Z, rx, rz, f.Size, f.Size * 2);
        }
        Gl.glEnd();
        Gl.glDepthMask(1);
        Gl.glDisable(0x0BE2);
        Gl.glBindTexture(0x0DE1, 0);
    }
}
