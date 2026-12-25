using System;
using System.Drawing;
using System.IO;

// The car meshes (models/car). Each part has a material number that light.frag understands.
static class CarModel
{
    const int Paint = 11;
    // Where the car waits: just ahead of where the player starts (0, 8)
    public const float SpawnX = 1.8f, SpawnZ = 2.5f;
    class Part { public int Material; public float R, G, B; public uint List; }
    static Part[] body, wheel;

    static Part[] Load(string file)
    {
        using (BinaryReader r = new BinaryReader(File.OpenRead(file)))
        {
            Part[] parts = new Part[r.ReadInt32()];
            for (int p = 0; p < parts.Length; p++)
            {
                Part part = new Part { Material = r.ReadInt32(), R = r.ReadSingle(), G = r.ReadSingle(), B = r.ReadSingle() };
                int count = r.ReadInt32();
                part.List = Gl.glGenLists(1);
                Gl.glNewList(part.List, 0x1300);
                Gl.glBegin(0x0004);
                for (int i = 0; i < count; i++)
                {
                    float x = r.ReadSingle(), y = r.ReadSingle(), z = r.ReadSingle();
                    float a = r.ReadSingle(), b = r.ReadSingle(), c = r.ReadSingle();
                    Gl.glNormal3f(a, b, c);
                    Gl.glVertex3f(x, y, z);
                }
                Gl.glEnd();
                Gl.glEndList();
                parts[p] = part;
            }
            return parts;
        }
    }

    // Lists are made before drawing starts, because a list cannot be created inside another one
    public static void Load()
    {
        if (body != null) return;
        body = Load("models/car/body.mesh");
        wheel = Load("models/car/wheel.mesh");
    }

    // The ground height under the car's spot
    public static float Ground(Scene scene)
    {
        float y = 0;
        foreach (GameObject o in scene.Objects)
            if (o.Material != 5 && !o.IsGrass && !o.IsCar && Math.Abs(SpawnX - o.X) < o.HalfX && Math.Abs(SpawnZ - o.Z) < o.HalfZ)
                y = Math.Max(y, o.TopAt(SpawnX, SpawnZ));
        return y;
    }

    // In the editor there is no physics yet, so the parked car is only drawn
    public static void Preview(Scene scene)
    {
        Color red = Color.FromArgb(175, 30, 25);
        Gl.glPushMatrix();
        Gl.glTranslatef(SpawnX, Ground(scene) + 0.9f, SpawnZ);
        Draw(false, red, 0);
        for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                Gl.glPushMatrix();
                Gl.glTranslatef(x * 0.95f, -0.45f, z * 1.4f);
                Draw(true, red, 0);
                Gl.glPopMatrix();
            }
        Gl.glPopMatrix();
    }

    public static void Draw(bool isWheel, Color paint, float glow)
    {
        Load();
        foreach (Part p in isWheel ? wheel : body)
        {
            bool painted = p.Material == Paint;
            Gl.glColor4f((painted ? paint.R / 255f : p.R) + glow, (painted ? paint.G / 255f : p.G) + glow,
                (painted ? paint.B / 255f : p.B) + glow, p.Material / 10f);
            Gl.glCallList(p.List);
        }
    }
}
