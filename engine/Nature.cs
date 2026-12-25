using System;

// Rocks and grass made by code: several shapes of each, built once
static class Nature
{
    static uint[] rocks = new uint[4], grass = new uint[4];

    static float Hash(int x, int y, int z)
    {
        unchecked
        {
            int n = x * 374761393 + y * 668265263 + z * 1442695041;
            n = (n ^ (n >> 13)) * 1274126177;
            return ((n ^ (n >> 16)) & 0xffff) / 65535f;
        }
    }

    static float Mix(float a, float b, float t) { return a + (b - a) * t; }

    static float Noise(float x, float y, float z)
    {
        int i = (int)Math.Floor(x), j = (int)Math.Floor(y), k = (int)Math.Floor(z);
        float u = x - i, v = y - j, w = z - k;
        u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v); w = w * w * (3 - 2 * w);
        return Mix(Mix(Mix(Hash(i, j, k), Hash(i + 1, j, k), u), Mix(Hash(i, j + 1, k), Hash(i + 1, j + 1, k), u), v),
            Mix(Mix(Hash(i, j, k + 1), Hash(i + 1, j, k + 1), u), Mix(Hash(i, j + 1, k + 1), Hash(i + 1, j + 1, k + 1), u), v), w);
    }

    // a ball cut by random flat planes (sharp edges), then roughened
    static Vec Surface(Vec d, Vec[] cuts, float[] depth, int seed)
    {
        d = d.Unit;
        float r = 0.62f;
        for (int k = 0; k < cuts.Length; k++)
        {
            float c = d.X * cuts[k].X + d.Y * cuts[k].Y + d.Z * cuts[k].Z;
            if (c > 0.05f) r = Math.Min(r, depth[k] / c);
        }
        float rough = 0, size = 0.2f, f = 3;
        for (int o = 0; o < 4; o++, f *= 2.3f, size *= 0.5f)
            rough += (Math.Abs(Noise(d.X * f + seed * 7, d.Y * f * 1.8f, d.Z * f) - 0.5f) - 0.25f) * size;
        return d * (r * (1 + rough));
    }

    public static void Rock(string name)
    {
        int v = name[name.Length - 1] & 3;
        if (rocks[v] == 0)
        {
            Random random = new Random(11 + v);
            Vec[] cuts = new Vec[16];
            float[] depth = new float[16];
            for (int k = 0; k < 16; k++)
            {
                cuts[k] = new Vec((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f).Unit;
                depth[k] = 0.36f + (float)random.NextDouble() * 0.17f;
            }
            rocks[v] = Gl.glGenLists(1);
            Gl.glNewList(rocks[v], 0x1300);
            Gl.glBegin(0x0007);
            const int n = 28;
            for (int face = 0; face < 6; face++)
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n; j++)
                        for (int c = 0; c < 4; c++)
                        {
                            float a = (i + (c == 1 || c == 2 ? 1 : 0)) * 2f / n - 1, b = (j + (c > 1 ? 1 : 0)) * 2f / n - 1;
                            float s = face % 2 == 0 ? 1 : -1;
                            Vec d = face < 2 ? new Vec(s, a, b * s) : face < 4 ? new Vec(b * s, s, a) : new Vec(a, b * s, s);
                            Vec side = face < 2 ? new Vec(0, 0.02f, 0) : face < 4 ? new Vec(0, 0, 0.02f) : new Vec(0.02f, 0, 0);
                            Vec up = face < 2 ? new Vec(0, 0, 0.02f * s) : face < 4 ? new Vec(0.02f * s, 0, 0) : new Vec(0, 0.02f * s, 0);
                            Vec p = Surface(d, cuts, depth, v);
                            Vec q = Surface(d + side, cuts, depth, v), t = Surface(d + up, cuts, depth, v);
                            float ax = q.X - p.X, ay = q.Y - p.Y, az = q.Z - p.Z, bx = t.X - p.X, by = t.Y - p.Y, bz = t.Z - p.Z;
                            Vec normal = new Vec(ay * bz - az * by, az * bx - ax * bz, ax * by - ay * bx).Unit;
                            if (normal.X * p.X + normal.Y * p.Y + normal.Z * p.Z < 0) normal = normal * -1;
                            Gl.glNormal3f(normal.X, normal.Y, normal.Z);
                            Gl.glVertex3f(p.X, p.Y, p.Z);
                        }
            Gl.glEnd();
            Gl.glEndList();
        }
        Gl.glCallList(rocks[v]);
    }

    // curved, tapering blades; the texture coordinate says how much the wind moves a point
    public static void Blades(Random r, float x, float y, float z, int count, float spread, float height, float width, float flex)
    {
        for (int i = 0; i < count; i++)
        {
            double turn = r.NextDouble() * Math.PI * 2, at = r.NextDouble() * Math.PI * 2;
            float dx = (float)Math.Cos(turn), dz = (float)Math.Sin(turn), off = (float)Math.Sqrt(r.NextDouble()) * spread;
            float bx = x + (float)Math.Cos(at) * off, bz = z + (float)Math.Sin(at) * off;
            float tall = height * (0.55f + (float)r.NextDouble() * 0.45f), lean = tall * (0.2f + (float)r.NextDouble() * 0.6f);
            float dry = (float)r.NextDouble();
            for (int s = 0; s < 3; s++)
                for (int c = 0; c < 4; c++)
                {
                    float t = (s + (c > 1 ? 1 : 0)) / 3f, half = width * (1 - t * 0.95f) * (c == 0 || c == 3 ? -1 : 1);
                    Gl.glColor4f(0.10f + t * (0.22f + dry * 0.22f), 0.14f + t * (0.26f + dry * 0.05f), 0.04f + t * 0.07f, 0.9f);
                    Gl.glNormal3f(dx * 0.35f, 1, dz * 0.35f);
                    Gl.glTexCoord2f(t * t * flex, 0);
                    Gl.glVertex3f(bx + dx * lean * t * t - dz * half, y + tall * (t - 0.25f * t * t * t), bz + dz * lean * t * t + dx * half);
                }
        }
    }

    public static void Grass(string name)
    {
        int v = name[name.Length - 1] & 3;
        if (grass[v] == 0)
        {
            grass[v] = Gl.glGenLists(1);
            Gl.glNewList(grass[v], 0x1300);
            Gl.glBegin(0x0007);
            Blades(new Random(5 + v), 0, -0.5f, 0, 150, 0.6f, 1.5f, 0.022f, 1);
            Gl.glEnd();
            Gl.glEndList();
        }
        Gl.glCallList(grass[v]);
    }

    // thick patches of grass on the high ground behind the beach
    public static void Meadow(GameObject shore)
    {
        Random r = new Random(9);
        Gl.glBegin(0x0007);
        for (int i = 0; i < 9000; i++)
        {
            float x = (float)r.NextDouble() * 140 - 70, z = 10 + (float)r.NextDouble() * 31;
            float patch = Noise(x * 0.16f, z * 0.16f, 0) + (z - 17) * 0.05f;
            if (patch > 0.55f) Blades(r, x, shore.TopAt(x, z) - 0.04f, z, 6, 0.3f, 0.35f + (float)r.NextDouble() * 0.35f, 0.02f, 0.5f);
        }
        Gl.glEnd();
    }
}
