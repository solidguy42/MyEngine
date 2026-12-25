using System;
using System.IO;

// The palm model from Sketchfab (see models/palm/CREDIT.txt)
static class Model
{
    static uint[] lists, textures;

    static void Load()
    {
        using (BinaryReader r = new BinaryReader(File.OpenRead("models/palm/palm.mesh")))
        {
            int parts = r.ReadInt32();
            lists = new uint[parts];
            textures = new uint[parts];
            for (int p = 0; p < parts; p++)
            {
                textures[p] = Textures.Single("models/palm/" + p + ".png");
                int count = r.ReadInt32();
                lists[p] = Gl.glGenLists(1);
                Gl.glNewList(lists[p], 0x1300);
                Gl.glBegin(0x0004);
                for (int i = 0; i < count; i++)
                {
                    float x = r.ReadSingle(), y = r.ReadSingle(), z = r.ReadSingle();
                    float a = r.ReadSingle(), b = r.ReadSingle(), c = r.ReadSingle();
                    float u = r.ReadSingle(), v = r.ReadSingle();
                    Gl.glNormal3f(a, b, c);
                    Gl.glTexCoord2f(u, v);
                    Gl.glVertex3f(x, y, z);
                }
                Gl.glEnd();
                Gl.glEndList();
            }
        }
    }

    public static void Draw(bool shadow)
    {
        if (lists == null) Load();
        // the shadow pass has no shader: let the alpha test cut out the leaf shapes
        uint unit = shadow ? 0x84C0u : 0x84C1u;
        if (shadow) { Gl.glEnable(0x0DE1); Gl.glEnable(0x0BC0); Gl.glAlphaFunc(0x0204, 0.2f); }
        else Gl.glEnable(0x809E); // leaf edges use the anti-aliasing samples too
        for (int p = 0; p < lists.Length; p++)
        {
            Gl.ActiveTexture(unit);
            Gl.glBindTexture(0x0DE1, textures[p]);
            Gl.ActiveTexture(0x84C0);
            Gl.glCallList(lists[p]);
        }
        if (shadow) { Gl.glBindTexture(0x0DE1, 0); Gl.glDisable(0x0DE1); Gl.glDisable(0x0BC0); }
        else Gl.glDisable(0x809E);
    }
}
