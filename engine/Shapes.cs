using System;
static class Shapes
{
    static uint cube;

    // The cube is stored on the graphics card once, then reused (much faster)
    public static void Cube()
    {
        if (cube == 0)
        {
            cube = Gl.glGenLists(1);
            Gl.glNewList(cube, 0x1300);
            Build();
            Gl.glEndList();
        }
        Gl.glCallList(cube);
    }

    static uint water;

    // A finely divided top and four sides, so waves can bend them
    public static void Water()
    {
        if (water == 0)
        {
            water = Gl.glGenLists(1);
            Gl.glNewList(water, 0x1300);
            const int n = 256;
            Gl.glBegin(0x0007);
            for (int i = 0; i < n; i++)
            {
                float a = (float)i / n - 0.5f, b = (float)(i + 1) / n - 0.5f;
                for (int j = 0; j < n; j++)
                {
                    float c = (float)j / n - 0.5f, d = (float)(j + 1) / n - 0.5f;
                    Gl.glVertex3f(a, 0.5f, c); Gl.glVertex3f(b, 0.5f, c); Gl.glVertex3f(b, 0.5f, d); Gl.glVertex3f(a, 0.5f, d);
                }
                for (int s = -1; s <= 1; s += 2)
                {
                    float e = s * 0.5f;
                    Gl.glVertex3f(a, -0.5f, e); Gl.glVertex3f(b, -0.5f, e); Gl.glVertex3f(b, 0.5f, e); Gl.glVertex3f(a, 0.5f, e);
                    Gl.glVertex3f(e, -0.5f, a); Gl.glVertex3f(e, -0.5f, b); Gl.glVertex3f(e, 0.5f, b); Gl.glVertex3f(e, 0.5f, a);
                }
            }
            Gl.glEnd();
            Gl.glEndList();
        }
        Gl.glCallList(water);
    }

    static uint palm;

    // Drawn inside a box 0.5 wide and 5 tall: a curved ringed trunk and drooping leaves
    static uint beach, rock, grass;
    static string beachShape;

    public static void Beach(GameObject o)
    {
        string shape = o.X + " " + o.Y + " " + o.Z + " " + o.SizeX + " " + o.SizeY + " " + o.SizeZ + " " + o.Tilt;
        if (shape != beachShape)
        {
            beachShape = shape;
            if (beach == 0) beach = Gl.glGenLists(1);
            Gl.glNewList(beach, 0x1300);
            Gl.glBegin(0x0007);
            const float step = 0.5f;
            for (float x = o.X - o.SizeX / 2; x < o.X + o.SizeX / 2; x += step)
                for (float z = o.Z - o.SizeZ / 2; z < o.Z + o.SizeZ / 2; z += step)
                {
                    Ground(o, x, z); Ground(o, x, z + step); Ground(o, x + step, z + step); Ground(o, x + step, z);
                }
            Gl.glEnd();
            Nature.Meadow(o);
            Gl.glEndList();
        }
        Gl.glCallList(beach);
    }

    static void Ground(GameObject o, float x, float z)
    {
        const float e = 0.25f;
        float dx = o.TopAt(x + e, z) - o.TopAt(x - e, z), dz = o.TopAt(x, z + e) - o.TopAt(x, z - e);
        float length = (float)Math.Sqrt(dx * dx + dz * dz + 4 * e * e);
        Gl.glNormal3f(-dx / length, 2 * e / length, -dz / length);
        Gl.glVertex3f(x, o.TopAt(x, z), z);
    }

    // A lumpy ball inside a 1 x 1 x 1 box
    public static void Rock()
    {
        if (rock == 0)
        {
            rock = Gl.glGenLists(1);
            Gl.glNewList(rock, 0x1300);
            Gl.glBegin(0x0007);
            for (int i = 0; i < 12; i++)
                for (int j = 0; j < 18; j++)
                {
                    RockPoint(i, j); RockPoint(i, j + 1); RockPoint(i + 1, j + 1); RockPoint(i + 1, j);
                }
            Gl.glEnd();
            Gl.glEndList();
        }
        Gl.glCallList(rock);
    }

    static void RockPoint(int i, int j)
    {
        double a = i * Math.PI / 12, b = (j % 18) * Math.PI / 9;
        float x = (float)(Math.Sin(a) * Math.Cos(b)), y = (float)Math.Cos(a), z = (float)(Math.Sin(a) * Math.Sin(b));
        float r = 0.5f * (float)(0.85 + 0.15 * Math.Sin(x * 5 + y * 3) * Math.Sin(z * 4 - y * 6));
        Gl.glNormal3f(x, y, z);
        Gl.glVertex3f(x * r, y * r, z * r);
    }

    public static void Grass()
    {
        if (grass == 0)
        {
            grass = Gl.glGenLists(1);
            Gl.glNewList(grass, 0x1300);
            Gl.glBegin(0x0004);
            for (int i = 0; i < 60; i++)
            {
                double a = i * 2.4;
                float x = (float)Math.Cos(a), z = (float)Math.Sin(a), lean = 0.2f + (i % 7) * 0.12f, tall = 1.6f - lean;
                Gl.glNormal3f(x * 0.4f, 1, z * 0.4f);
                Gl.glVertex3f(-z * 0.04f, -0.5f, x * 0.04f); Gl.glVertex3f(z * 0.04f, -0.5f, -x * 0.04f);
                Gl.glVertex3f(x * lean, -0.5f + tall, z * lean);
            }
            Gl.glEnd();
            Gl.glEndList();
        }
        Gl.glCallList(grass);
    }

    public static void Palm()
    {
        if (palm == 0)
        {
            palm = Gl.glGenLists(1);
            Gl.glNewList(palm, 0x1300);
            Gl.glBegin(0x0007);
            const int rings = 14, sides = 10;
            for (int i = 0; i < rings; i++)
                for (int j = 0; j < sides; j++)
                {
                    TrunkPoint(i, j, 0.53f - i * 0.008f); TrunkPoint(i, j + 1, 0.53f - i * 0.008f);
                    TrunkPoint(i + 1, j + 1, 0.505f - i * 0.008f); TrunkPoint(i + 1, j, 0.505f - i * 0.008f); // the step makes the rings
                }
            Gl.glEnd();
            Gl.glBegin(0x0004);
            Random r = new Random(7);
            for (int frond = 0; frond < 13; frond++)
            {
                double a = frond * 2.4;
                float dx = (float)Math.Cos(a), dz = (float)Math.Sin(a);
                float rise = 0.2f + (frond % 5) * 0.45f, length = 2.6f + (float)r.NextDouble();
                for (int i = 1; i < 24; i++)
                {
                    float t = i / 24f, n = (i + 1) / 24f;
                    float reach = t * length, y = Arc(t, rise);
                    Gl.glNormal3f(dx * 0.2f, 1, dz * 0.2f);
                    // the stem of the frond
                    Gl.glColor4f(0.12f, 0.13f, 0.03f, 0);
                    float thick = 0.045f * (1 - t) + 0.008f;
                    Leaf(dx, dz, reach, -thick, y); Leaf(dx, dz, reach, thick, y); Leaf(dx, dz, n * length, 0, Arc(n, rise));
                    // long narrow leaflets that hang down, pointing toward the tip
                    float size = 1.05f * (float)Math.Sin(0.3f + t * 2.6f);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float shade = (float)r.NextDouble() * 0.05f;
                        Gl.glColor4f(0.035f + shade, 0.11f + shade, 0.02f, 0);
                        Leaf(dx, dz, reach - 0.07f, 0, y); Leaf(dx, dz, reach + 0.07f, 0, y);
                        Gl.glColor4f(0.14f + shade, 0.17f, 0.03f, 0);
                        Leaf(dx, dz, reach + size * 0.6f, size * 0.75f * side, y - size * (0.25f + 0.35f * t));
                    }
                }
            }
            Gl.glEnd();
            Gl.glEndList();
        }
        Gl.glCallList(palm);
    }

    static float Arc(float t, float rise) { return 2.5f + rise * t * 2 - 2.1f * t * t; }

    static float Bend(float t) { return 0.7f * t * t; }

    static void TrunkPoint(int ring, int side, float radius)
    {
        float t = ring / 14f, c = (float)Math.Cos(side * Math.PI / 5), s = (float)Math.Sin(side * Math.PI / 5);
        Gl.glNormal3f(c, 0, s);
        Gl.glVertex3f(Bend(t) / 0.5f + c * radius, t - 0.5f, s * radius);
    }

    // world-sized leaf coordinates, converted into the box (0.5 x 5 x 0.5)
    static void Leaf(float dx, float dz, float reach, float side, float y)
    {
        Gl.glVertex3f((Bend(1) + dx * reach - dz * side) / 0.5f, y / 5, (dz * reach + dx * side) / 0.5f);
    }

    static void Build()
    {
        Gl.glBegin(0x0007);
        for (int axis = 0; axis < 3; axis++)
            for (int side = -1; side <= 1; side += 2)
            {
                float[] n = new float[3];
                n[axis] = side;
                Gl.glNormal3f(n[0], n[1], n[2]);
                Corner(axis, side, -1, -1); Corner(axis, side, 1, -1);
                Corner(axis, side, 1, 1); Corner(axis, side, -1, 1);
            }
        Gl.glEnd();
    }

    static void Corner(int axis, int side, int u, int v)
    {
        float[] p = new float[3];
        p[axis] = side * 0.5f;
        p[(axis + 1) % 3] = u * 0.5f;
        p[(axis + 2) % 3] = v * 0.5f;
        Gl.glVertex3f(p[0], p[1], p[2]);
    }
}
