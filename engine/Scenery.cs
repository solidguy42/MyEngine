using System.Collections.Generic;
using System.IO;

// The world around the beach (models/world): mountains, jungle, pier and huts.
// It is only scenery for now: nothing here blocks the player.
static class Scenery
{
    class Part { public int Material, Texture; public float R, G, B; public uint List; }
    struct Plant { public int Kind; public float X, Y, Z, Yaw, Size; }
    static Part[] land, village, fern, bush;
    static List<Plant> plants;

    static Part[] Load(string name)
    {
        using (BinaryReader r = new BinaryReader(File.OpenRead("models/world/" + name + ".mesh")))
        {
            Part[] parts = new Part[r.ReadInt32()];
            for (int p = 0; p < parts.Length; p++)
            {
                Part part = new Part { Material = r.ReadInt32(), Texture = r.ReadInt32(),
                    R = r.ReadSingle(), G = r.ReadSingle(), B = r.ReadSingle() };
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

    public static void Load()
    {
        if (plants != null) return;
        land = Load("land"); village = Load("village"); fern = Load("fern"); bush = Load("bush");
        plants = new List<Plant>();
        using (BinaryReader r = new BinaryReader(File.OpenRead("models/world/plants.bin")))
            for (int n = r.ReadInt32(); n > 0; n--)
                plants.Add(new Plant { Kind = r.ReadInt32(), X = r.ReadSingle(), Y = r.ReadSingle(), Z = r.ReadSingle(),
                    Yaw = r.ReadSingle(), Size = r.ReadSingle() });
    }

    static void Draw(Part[] parts)
    {
        foreach (Part p in parts)
        {
            if (p.Texture > 0) Textures.Use(p.Texture);
            Gl.glColor4f(p.R, p.G, p.B, p.Material / 10f);
            Gl.glCallList(p.List);
        }
    }

    public static void Draw(bool shadow)
    {
        Load();
        if (!shadow) Draw(land); // the mountains only receive shadows
        Draw(village);
        foreach (Plant p in plants)
        {
            Gl.glPushMatrix();
            Gl.glTranslatef(p.X, p.Y, p.Z);
            Gl.glRotatef(p.Yaw, 0, 1, 0);
            Gl.glScalef(p.Size, p.Size, p.Size);
            if (p.Kind == 0) // the palm model, 5 m tall in a 0.5 x 5 x 0.5 box
            {
                Gl.glTranslatef(0, 2.5f, 0);
                Gl.glScalef(0.5f, 5, 0.5f);
                Gl.glColor4f(160 / 255f, 105 / 255f, 55 / 255f, 0.6f);
                Model.Draw(shadow);
            }
            else Draw(p.Kind == 1 ? fern : bush);
            Gl.glPopMatrix();
        }
    }
}
