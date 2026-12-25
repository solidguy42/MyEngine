using System;
using System.Collections.Generic;

struct Vec
{
    public float X, Y, Z;
    public Vec(float x, float y, float z) { X = x; Y = y; Z = z; }
    public static Vec operator +(Vec a, Vec b) { return new Vec(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
    public static Vec operator -(Vec a, Vec b) { return new Vec(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
    public static Vec operator *(Vec a, float s) { return new Vec(a.X * s, a.Y * s, a.Z * s); }
    public float Dot(Vec b) { return X * b.X + Y * b.Y + Z * b.Z; }
    public Vec Cross(Vec b) { return new Vec(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X); }
    public float Length { get { return (float)Math.Sqrt(Dot(this)); } }
    public Vec Unit { get { float l = Length; return l > 1e-6f ? this * (1 / l) : new Vec(0, 1, 0); } }
}

// Rigid boxes: they fall, rotate, topple, stack and float
static class Physics
{
    class Contact { public GameObject A, B; public Vec P, N, T1, T2; public float Bias, Jn, J1, J2; }
    static float waiting;
    static int lastCount;

    // Water is 1. Lighter floats, heavier sinks.
    public static float Density(GameObject o)
    {
        float[] d = { 0.6f, 1.5f, 0.5f, 2.5f, 1.8f, 1 };
        return d[o.Material];
    }

    static bool Moves(GameObject o) { return o.Physics && o.Material != 5; }
    static float Mass(GameObject o) { return Density(o) * o.SizeX * o.SizeY * o.SizeZ; }
    static Vec Pos(GameObject o) { return new Vec(o.X, o.Y, o.Z); }
    static Vec Vel(GameObject o) { return new Vec(o.VX, o.VY, o.VZ); }
    static void SetVel(GameObject o, Vec v) { o.VX = v.X; o.VY = v.Y; o.VZ = v.Z; }

    // How much spin an impulse gives (long thin boxes turn differently on each axis)
    static Vec Spin(GameObject o, Vec t)
    {
        float k = 12 / Mass(o), x = o.SizeX * o.SizeX, y = o.SizeY * o.SizeY, z = o.SizeZ * o.SizeZ;
        return o.AxisX * (t.Dot(o.AxisX) * k / (y + z)) + o.AxisY * (t.Dot(o.AxisY) * k / (x + z))
             + o.AxisZ * (t.Dot(o.AxisZ) * k / (x + y));
    }

    public static void Push(GameObject o, Vec point, Vec impulse)
    {
        if (!Moves(o)) return;
        SetVel(o, Vel(o) + impulse * (1 / Mass(o)));
        o.W = o.W + Spin(o, (point - Pos(o)).Cross(impulse));
        o.Still = 0;
    }

    public static void Step(Scene scene, float seconds)
    {
        if (scene.Objects.Count < lastCount) // something burned away: wake everything
            foreach (GameObject o in scene.Objects) o.Still = 0;
        lastCount = scene.Objects.Count;
        waiting = Math.Min(waiting + seconds, 0.05f);
        while (waiting >= 1f / 120) { Tick(scene, 1f / 120); waiting -= 1f / 120; }
    }

    static void Tick(Scene scene, float t)
    {
        List<GameObject> all = scene.Objects;
        foreach (GameObject o in all)
            if (Moves(o) && o.Still < 0.6f) { o.VY = Math.Max(-30, o.VY - 22 * t); Float(all, o, t); }

        List<Contact> contacts = new List<Contact>();
        for (int i = 0; i < all.Count; i++)
            for (int j = i + 1; j < all.Count; j++)
            {
                GameObject a = all[i], b = all[j];
                if (a.Material == 5 || b.Material == 5) continue;
                bool aAwake = Moves(a) && a.Still < 0.6f, bAwake = Moves(b) && b.Still < 0.6f;
                if (!aAwake && !bAwake) continue;
                if (a.IsGrass || b.IsGrass) continue;
                if (a.IsBeach && bAwake) Sand(b, a, t, contacts);
                else if (b.IsBeach && aAwake) Sand(a, b, t, contacts);
                else Collide(a, b, t, contacts);
            }

        for (int pass = 0; pass < 12; pass++)
            foreach (Contact c in contacts) Solve(c);

        foreach (GameObject o in all)
        {
            if (!Moves(o)) continue;
            bool slow = Vel(o).Length < 0.25f && o.W.Length < 0.35f;
            o.Still = slow ? o.Still + t : 0;
            if (o.Still >= 0.6f || o.Y < -40) { SetVel(o, new Vec()); o.W = new Vec(); continue; }
            o.X += o.VX * t; o.Y += o.VY * t; o.Z += o.VZ * t;
            Vec x = o.AxisX + o.W.Cross(o.AxisX) * t, y = o.AxisY + o.W.Cross(o.AxisY) * t;
            o.AxisX = x.Unit;
            o.AxisY = (y - o.AxisX * y.Dot(o.AxisX)).Unit;
            o.AxisZ = o.AxisX.Cross(o.AxisY);
            o.W = o.W * (1 - 0.3f * t);
        }
    }

    // Eight points inside the box: each one under water gets pushed up
    static void Float(List<GameObject> all, GameObject o, float t)
    {
        foreach (GameObject w in all)
        {
            if (w.Material != 5) continue;
            for (int i = 0; i < 8; i++)
            {
                Vec p = o.Corner(i, 0.5f);
                if (Math.Abs(p.X - w.X) > w.SizeX / 2 || Math.Abs(p.Z - w.Z) > w.SizeZ / 2 || p.Y < w.Y - w.SizeY / 2) continue;
                float under = Math.Max(0, Math.Min(1, (w.Y + w.SizeY / 2 + Water.Height(p.X, p.Z) - p.Y) / (o.HalfY) + 0.5f));
                if (under == 0) continue;
                float still = o.Still; // floating things never fall asleep, so they ride the waves
                Push(o, p, new Vec(0, 22 * t * under * Mass(o) / Density(o) / 8, 0));
                float keep = 1 - 0.35f * under * t;
                SetVel(o, Vel(o) * keep); o.W = o.W * keep;
                o.Still = Math.Min(still, 0.1f);
            }
        }
    }

    // How far the box reaches from its center along a direction
    static float Reach(GameObject o, Vec n)
    {
        return (Math.Abs(n.Dot(o.AxisX)) * o.SizeX + Math.Abs(n.Dot(o.AxisY)) * o.SizeY + Math.Abs(n.Dot(o.AxisZ)) * o.SizeZ) / 2;
    }

    static bool Inside(GameObject o, Vec p)
    {
        Vec d = p - Pos(o);
        const float m = 0.02f;
        return Math.Abs(d.Dot(o.AxisX)) <= o.SizeX / 2 + m && Math.Abs(d.Dot(o.AxisY)) <= o.SizeY / 2 + m
            && Math.Abs(d.Dot(o.AxisZ)) <= o.SizeZ / 2 + m;
    }

    static void Collide(GameObject a, GameObject b, float t, List<Contact> list)
    {
        Vec d = Pos(a) - Pos(b);
        float ra = new Vec(a.SizeX, a.SizeY, a.SizeZ).Length / 2, rb = new Vec(b.SizeX, b.SizeY, b.SizeZ).Length / 2;
        if (d.Length > ra + rb) return;

        // Separating axis test: find the direction with the smallest overlap
        Vec[] u = { a.AxisX, a.AxisY, a.AxisZ }, v = { b.AxisX, b.AxisY, b.AxisZ };
        Vec n = new Vec();
        float best = float.MaxValue, depth = 0;
        for (int i = 0; i < 15; i++)
        {
            Vec axis = i < 3 ? u[i] : i < 6 ? v[i - 3] : u[(i - 6) / 3].Cross(v[(i - 6) % 3]);
            if (axis.Length < 0.01f) continue;
            axis = axis.Unit;
            float overlap = Reach(a, axis) + Reach(b, axis) - Math.Abs(d.Dot(axis));
            if (overlap <= 0) return;
            float score = i < 6 ? overlap : overlap * 1.05f + 0.005f; // prefer flat faces
            if (score < best) { best = score; depth = overlap; n = d.Dot(axis) < 0 ? axis * -1 : axis; }
        }

        int before = list.Count;
        float topB = Pos(b).Dot(n) + Reach(b, n), bottomA = Pos(a).Dot(n) - Reach(a, n);
        for (int i = 0; i < 8; i++)
        {
            Vec p = a.Corner(i, 1), q = b.Corner(i, 1);
            if (Inside(b, p)) Add(list, a, b, p, n, topB - p.Dot(n), t);
            if (Inside(a, q)) Add(list, a, b, q, n, q.Dot(n) - bottomA, t);
        }
        if (list.Count == before) // edges crossing: no corner is inside
            Add(list, a, b, (Support(a, n * -1) + Support(b, n)) * 0.5f, n, depth, t);
    }

    // The beach is bumpy ground: every corner of a box that dips under the sand is pushed out
    static void Sand(GameObject o, GameObject beach, float t, List<Contact> list)
    {
        const float e = 0.25f;
        for (int i = 0; i < 8; i++)
        {
            Vec p = o.Corner(i, 1);
            if (Math.Abs(p.X - beach.X) > beach.SizeX / 2 || Math.Abs(p.Z - beach.Z) > beach.HalfZ) continue;
            float depth = beach.TopAt(p.X, p.Z) - p.Y;
            if (depth < -0.02f) continue;
            Vec n = new Vec(beach.TopAt(p.X - e, p.Z) - beach.TopAt(p.X + e, p.Z), 2 * e,
                beach.TopAt(p.X, p.Z - e) - beach.TopAt(p.X, p.Z + e)).Unit;
            Add(list, o, beach, p, n, depth * n.Y, t);
        }
    }

    static Vec Support(GameObject o, Vec n)
    {
        Vec p = Pos(o);
        Vec[] axes = { o.AxisX, o.AxisY, o.AxisZ };
        float[] size = { o.SizeX, o.SizeY, o.SizeZ };
        for (int i = 0; i < 3; i++)
        {
            float s = axes[i].Dot(n);
            if (Math.Abs(s) > 0.05f) p = p + axes[i] * (Math.Sign(s) * size[i] / 2);
        }
        return p;
    }

    static void Add(List<Contact> list, GameObject a, GameObject b, Vec p, Vec n, float depth, float t)
    {
        Contact c = new Contact();
        c.A = a; c.B = b; c.P = p; c.N = n;
        c.T1 = n.Cross(Math.Abs(n.X) < 0.7f ? new Vec(1, 0, 0) : new Vec(0, 1, 0)).Unit;
        c.T2 = n.Cross(c.T1);
        c.Bias = Math.Min(3, 0.2f / t * Math.Max(0, depth - 0.01f));
        // a fast hit wakes a sleeping box
        if ((Vel(a) - Vel(b)).Length > 0.6f) a.Still = b.Still = 0;
        list.Add(c);
    }

    static Vec PointVelocity(GameObject o, Vec p) { return Vel(o) + o.W.Cross(p - Pos(o)); }

    // How hard it is to change the speed of this point
    static float Give(GameObject o, Vec p, Vec n)
    {
        if (!Moves(o) || o.Still >= 0.6f) return 0;
        Vec r = p - Pos(o);
        return 1 / Mass(o) + Spin(o, r.Cross(n)).Cross(r).Dot(n);
    }

    static void Impulse(Contact c, Vec j)
    {
        if (c.A.Still < 0.6f) Apply(c.A, c.P, j);
        if (c.B.Still < 0.6f) Apply(c.B, c.P, j * -1);
    }

    static void Apply(GameObject o, Vec p, Vec j)
    {
        if (!Moves(o)) return;
        SetVel(o, Vel(o) + j * (1 / Mass(o)));
        o.W = o.W + Spin(o, (p - Pos(o)).Cross(j));
    }

    static void Solve(Contact c)
    {
        float give = Give(c.A, c.P, c.N) + Give(c.B, c.P, c.N);
        if (give <= 0) return;
        float speed = (PointVelocity(c.A, c.P) - PointVelocity(c.B, c.P)).Dot(c.N);
        float old = c.Jn;
        c.Jn = Math.Max(0, old + (c.Bias - speed) / give);
        Impulse(c, c.N * (c.Jn - old));
        c.J1 = Friction(c, c.T1, c.J1);
        c.J2 = Friction(c, c.T2, c.J2);
    }

    static float Friction(Contact c, Vec dir, float old)
    {
        float give = Give(c.A, c.P, dir) + Give(c.B, c.P, dir);
        if (give <= 0) return old;
        float speed = (PointVelocity(c.A, c.P) - PointVelocity(c.B, c.P)).Dot(dir);
        float limit = 0.6f * c.Jn, now = Math.Max(-limit, Math.Min(limit, old - speed / give));
        Impulse(c, dir * (now - old));
        return now;
    }
}
