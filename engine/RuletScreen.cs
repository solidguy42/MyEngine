using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;

// The room, the training range, and everything drawn on screen
partial class Rulet
{
    bool range, reloading, rightClick;
    int[] chambers = new int[6]; // 0 empty, 1 loaded, 2 fired
    int hits, shots;
    bool dragging;
    Vector3 flashAt, tracerFrom, tracerTo;
    float tracer;
    List<(Vector3 at, bool flat)> holes = new List<(Vector3, bool)>();
    List<(float x, float y, float r, float born)> splats = new List<(float, float, float, float)>();
    uint wood, stone, roomList;
    (bool, int, float) roomKey = (false, -1, 0);

    class Target { public Vector3 At; public float Radius, Fall, Down, Swing; }
    List<Target> targets = new List<Target>();

    void LoadRoom()
    {
        wood = Textures.Single("textures/wood_color.jpg");
        stone = Textures.Single("textures/stone_color.jpg");
        Shapes.Cube(); // build the cube now: it cannot be built while the room is being recorded
    }

    void ResetRange()
    {
        casings.Clear(); shells.Clear(); wasLoading = keepGrip = false; carrying = false;
        fear = shock = 0;
        for (int i = 0; i < 6; i++) chambers[i] = 1;
        hits = shots = 0;
        targets.Clear();
        float[,] t = { { -1.1f, 1.25f, -3.5f, 0.17f, 0 }, { 0.2f, 1.5f, -4.5f, 0.16f, 0 }, { 1.3f, 1.15f, -5.5f, 0.18f, 0 },
            { -1.5f, 1.6f, -7, 0.2f, 0 }, { 0, 1.1f, -8, 0.22f, 1.4f } };
        for (int i = 0; i < 5; i++) targets.Add(new Target { At = new Vector3(t[i, 0], t[i, 1], t[i, 2]), Radius = t[i, 3], Swing = t[i, 4] });
    }

    Vector3 Place(Target t) { return t.At + new Vector3(MathF.Sin(clock * 1.3f) * t.Swing, 0, 0); }

    void StepRange(float dt)
    {
        if (!range) return;
        foreach (Target t in targets)
        {
            if (t.Down > 0) { t.Down -= dt; t.Fall = Math.Min(1.45f, t.Fall + dt * 7); }
            else t.Fall = Math.Max(0, t.Fall - dt * 3);
        }
    }

    bool HitTarget(Vector3 from, Vector3 way, ref float far)
    {
        shots++;
        foreach (Target t in targets)
        {
            if (t.Down > 0 || way.Z > -0.05f) continue;
            float d = (t.At.Z - from.Z) / way.Z;
            Vector3 p = from + way * d, c = Place(t);
            if (d <= 0 || d > far || Vector2.Distance(new Vector2(p.X, p.Y), new Vector2(c.X, c.Y)) > t.Radius) continue;
            far = d; t.Down = 3; hits++;
            RuletSound.Play("ding");
            return true;
        }
        return false;
    }

    // how far a bullet gets before wood or stone stops it
    float Obstacle(Vector3 from, Vector3 way, out bool table)
    {
        float far = 30;
        table = false;
        void Plane(float start, float speed, float wall)
        {
            if (Math.Abs(speed) < 1e-5f) return;
            float d = (wall - start) / speed;
            if (d > 0 && d < far) far = d;
        }
        Plane(from.X, way.X, way.X > 0 ? 2.6f : -2.6f);
        Plane(from.Y, way.Y, way.Y > 0 ? 2.8f : 0);
        Plane(from.Z, way.Z, way.Z > 0 ? 2 : range ? -9.9f : -1.95f);
        if (way.Y < 0 && from.Y > 0.75f)
        {
            float d = (0.75f - from.Y) / way.Y;
            Vector3 p = from + way * d;
            if (d < far && OverTable(p.X, p.Z)) { far = d; table = true; }
        }
        return far;
    }

    void Splash(int count)
    {
        if (!Options.Gore) return;
        for (int i = 0; i < count; i++)
            splats.Add(((float)random.NextDouble(), (float)random.NextDouble(), 0.004f + MathF.Pow((float)random.NextDouble(), 3) * 0.07f, clock));
    }

    // ---------------------------------------------------------------- the 3D room

    static void Box(float x, float y, float z, float w, float h, float d, float r, float g, float b)
    {
        Gl.glPushMatrix();
        Gl.glTranslatef(x, y, z);
        Gl.glScalef(w, h, d);
        Gl.glColor3f(r, g, b);
        Shapes.Cube();
        Gl.glPopMatrix();
    }

    // a flat surface cut into small squares, so the lamp can light it smoothly
    static void Surface(Vector3 corner, Vector3 u, Vector3 v, float step, float repeat)
    {
        Vector3 n = Vector3.Normalize(Vector3.Cross(u, v));
        int nu = Math.Max(1, (int)(u.Length() / step)), nv = Math.Max(1, (int)(v.Length() / step));
        Gl.glBegin(0x0007);
        Gl.glNormal3f(n.X, n.Y, n.Z);
        for (int i = 0; i < nu; i++)
            for (int j = 0; j < nv; j++)
                foreach (var (a, b) in new[] { (i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1) })
                {
                    Vector3 p = corner + u * ((float)a / nu) + v * ((float)b / nv);
                    Gl.glTexCoord2f(u.Length() * a / nu / repeat, v.Length() * b / nv / repeat);
                    Gl.glVertex3f(p.X, p.Y, p.Z);
                }
        Gl.glEnd();
    }

    void Room()
    {
        if (roomKey != (range, Options.Quality, TableR))
        {
            roomKey = (range, Options.Quality, TableR);
            if (roomList == 0) roomList = Gl.glGenLists(1);
            float step = new[] { 0.5f, 0.25f, 0.14f }[Options.Quality], far = range ? -10 : -2;
            Gl.glNewList(roomList, 0x1300);
            Gl.glEnable(0x0DE1);
            Gl.glBindTexture(0x0DE1, stone);
            Gl.glColor3f(0.62f, 0.55f, 0.48f);
            Surface(new Vector3(-2.6f, 0, far + 0.04f), new Vector3(5.2f, 0, 0), new Vector3(0, 2.8f, 0), step, 1.2f);
            Surface(new Vector3(-2.6f, 0, 2), new Vector3(0, 0, far - 2), new Vector3(0, 2.8f, 0), step, 1.2f);
            Surface(new Vector3(2.6f, 0, far), new Vector3(0, 0, 2 - far), new Vector3(0, 2.8f, 0), step, 1.2f);
            Surface(new Vector3(2.6f, 0, 2), new Vector3(-5.2f, 0, 0), new Vector3(0, 2.8f, 0), step, 1.2f);
            Gl.glColor3f(0.25f, 0.22f, 0.2f);
            Surface(new Vector3(-2.6f, 2.8f, far), new Vector3(5.2f, 0, 0), new Vector3(0, 0, 2 - far), step * 2, 1.5f);
            Gl.glBindTexture(0x0DE1, wood);
            Gl.glColor3f(0.4f, 0.32f, 0.27f);
            Surface(new Vector3(-2.6f, 0, 2), new Vector3(5.2f, 0, 0), new Vector3(0, 0, far - 2), step, 1.4f);
            if (TableR > 0) RoundTable();
            else
            {
                Gl.glColor3f(0.85f, 0.68f, 0.52f);
                Surface(new Vector3(-0.8f, 0.75f, 0.48f), new Vector3(1.6f, 0, 0), new Vector3(0, 0, -1.12f), step * 0.5f, 0.9f);
                Gl.glColor3f(0.55f, 0.42f, 0.32f);
                Surface(new Vector3(-0.8f, 0.69f, 0.48f), new Vector3(1.6f, 0, 0), new Vector3(0, 0.06f, 0), 0.2f, 0.4f);
                Surface(new Vector3(0.8f, 0.69f, -0.64f), new Vector3(-1.6f, 0, 0), new Vector3(0, 0.06f, 0), 0.2f, 0.4f);
                Surface(new Vector3(0.8f, 0.69f, 0.48f), new Vector3(0, 0, -1.12f), new Vector3(0, 0.06f, 0), 0.2f, 0.4f);
                Surface(new Vector3(-0.8f, 0.69f, -0.64f), new Vector3(0, 0, 1.12f), new Vector3(0, 0.06f, 0), 0.2f, 0.4f);
                Gl.glBindTexture(0x0DE1, 0);
                Gl.glDisable(0x0DE1);
                foreach (float x in new[] { -0.72f, 0.72f })
                    foreach (float z in new[] { -0.56f, 0.4f })
                        Box(x, 0.35f, z, 0.09f, 0.7f, 0.09f, 0.2f, 0.12f, 0.07f);
            }
            if (!range && TableR == 0) // round table: each player brings a chair
            {
                Box(0, 0.4f, -0.93f, 0.46f, 0.06f, 0.4f, 0.16f, 0.1f, 0.06f); // bot's chair
                Box(0, 1.03f, -1.13f, 0.46f, 0.12f, 0.05f, 0.16f, 0.1f, 0.06f);
                Box(0, 0.83f, -1.13f, 0.46f, 0.07f, 0.04f, 0.16f, 0.1f, 0.06f);
                foreach (float x in new[] { -0.2f, 0.2f })
                {
                    Box(x, 0.55f, -1.13f, 0.05f, 1.1f, 0.05f, 0.14f, 0.09f, 0.05f);
                    Box(x, 0.19f, -0.76f, 0.05f, 0.38f, 0.05f, 0.14f, 0.09f, 0.05f);
                }
            }
            Gl.glEndList();
        }
        Gl.glCallList(roomList);
    }

    // drawn in rings of small pieces, so the lamp can light it smoothly
    void RoundTable()
    {
        const int sides = 48, rings = 8;
        Vector3 At(int i, float r, float y) { float a = i * MathF.Tau / sides; return new Vector3(MathF.Cos(a) * r, y, TableZ + MathF.Sin(a) * r); }
        void Point(Vector3 p) { Gl.glTexCoord2f(p.X / 0.9f, p.Z / 0.9f); Gl.glVertex3f(p.X, p.Y, p.Z); }
        Gl.glColor3f(0.85f, 0.68f, 0.52f);
        Gl.glBegin(0x0007);
        Gl.glNormal3f(0, 1, 0);
        for (int j = 0; j < rings; j++)
            for (int i = 0; i < sides; i++)
            {
                float r = TableR * j / rings, q = TableR * (j + 1) / rings;
                Point(At(i, r, 0.75f)); Point(At(i + 1, r, 0.75f)); Point(At(i + 1, q, 0.75f)); Point(At(i, q, 0.75f));
            }
        Gl.glColor3f(0.55f, 0.42f, 0.32f);
        for (int i = 0; i < sides; i++)
        {
            Vector3 n = At(i, 1, 0) - new Vector3(0, 0, TableZ);
            Gl.glNormal3f(n.X, 0, n.Z);
            Point(At(i, TableR, 0.69f)); Point(At(i + 1, TableR, 0.69f)); Point(At(i + 1, TableR, 0.75f)); Point(At(i, TableR, 0.75f));
        }
        Gl.glEnd();
        Gl.glBindTexture(0x0DE1, 0);
        Gl.glDisable(0x0DE1);
        float leg = TableR * 0.6f;
        foreach (float x in new[] { -leg, leg })
            foreach (float z in new[] { TableZ - leg, TableZ + leg })
                Box(x, 0.35f, z, 0.09f, 0.7f, 0.09f, 0.2f, 0.12f, 0.07f);
    }

    Vector3 Bulb { get { return new Vector3(MathF.Sin(clock * 0.9f) * 0.035f, 1.98f, -0.2f); } }

    void Lamps()
    {
        float flicker = 1 + 0.03f * MathF.Sin(clock * 23) - (MathF.Sin(clock * 1.7f) * MathF.Sin(clock * 6.1f) > 0.93f ? 0.3f : 0);
        Vector3 b = Bulb;
        Gl.glLightfv(0x4000, 0x1203, new float[] { b.X, b.Y - 0.08f, b.Z, 1 });
        float k = 1.9f * flicker;
        Gl.glLightfv(0x4000, 0x1201, new float[] { k, k * 0.82f, k * 0.58f, 1 });
        Gl.glLightfv(0x4000, 0x1200, new float[] { 0.17f, 0.16f, 0.19f, 1 });
        Gl.glLightfv(0x4000, 0x1208, new float[] { 0.05f });
        Gl.glLightfv(0x4000, 0x1209, new float[] { 0.16f });
        // a second light: down the range, or the muzzle flash
        Vector3 other = flash > 0 ? flashAt : new Vector3(0, 2.5f, -6.5f);
        float[] colour = flash > 0 ? new float[] { 4, 2.8f, 1.2f, 1 } : range ? new float[] { 1.5f, 1.45f, 1.35f, 1 } : new float[] { 0, 0, 0, 1 };
        Gl.glLightfv(0x4001, 0x1203, new float[] { other.X, other.Y, other.Z, 1 });
        Gl.glLightfv(0x4001, 0x1201, colour);
        Gl.glLightfv(0x4001, 0x1209, new float[] { flash > 0 ? 0.8f : 0.12f });
        Gl.glEnable(0x4001);
    }

    static void Ball(Vector3 c, float r)
    {
        Gl.glBegin(0x0007);
        for (int i = 0; i < 8; i++)
            for (int j = 0; j < 12; j++)
                foreach (var (a, b) in new[] { (i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1) })
                {
                    float up = a * MathF.PI / 8, round = b * MathF.Tau / 12;
                    Gl.glVertex3f(c.X + MathF.Sin(up) * MathF.Cos(round) * r, c.Y + MathF.Cos(up) * r, c.Z + MathF.Sin(up) * MathF.Sin(round) * r);
                }
        Gl.glEnd();
    }

    // things that shine by themselves: the bulb with its glow, the muzzle flash, the tracer
    void Glow()
    {
        Vector3 b = Bulb;
        Gl.glDisable(0x0B50);
        Gl.glColor3f(0.05f, 0.04f, 0.03f);
        Box(b.X, 2.45f, b.Z, 0.008f, 0.72f, 0.008f, 0.03f, 0.03f, 0.03f);
        Box(b.X, b.Y + 0.085f, b.Z, 0.05f, 0.07f, 0.05f, 0.25f, 0.2f, 0.12f);
        Gl.glBegin(0x0004); // the metal shade
        for (int i = 0; i < 16; i++)
        {
            float a = i * MathF.Tau / 16, c = (i + 1) * MathF.Tau / 16;
            Gl.glColor3f(0.1f + 0.04f * MathF.Cos(a), 0.13f + 0.04f * MathF.Cos(a), 0.11f);
            foreach (var (angle, r, y) in new[] { (a, 0.04f, 0.13f), (a, 0.2f, 0.02f), (c, 0.2f, 0.02f), (a, 0.04f, 0.13f), (c, 0.2f, 0.02f), (c, 0.04f, 0.13f) })
                Gl.glVertex3f(b.X + MathF.Cos(angle) * r, b.Y + y, b.Z + MathF.Sin(angle) * r);
        }
        Gl.glEnd();
        Gl.glColor3f(1, 0.93f, 0.68f);
        Ball(b, 0.042f);
        Gl.glEnable(0x0BE2); Gl.glBlendFunc(0x0302, 1); Gl.glDepthMask(0);
        Halo(b, 0.3f, 1, 0.75f, 0.4f, 0.35f);
        if (flash > 0) Halo(flashAt, 0.22f, 1, 0.7f, 0.25f, 0.95f);
        if (tracer > 0)
        {
            Gl.glColor4f(1, 0.85f, 0.5f, 0.9f);
            Vector3 side = Vector3.Normalize(Vector3.Cross(tracerTo - tracerFrom, Vector3.UnitY)) * 0.006f;
            Gl.glBegin(0x0007);
            foreach (Vector3 p in new[] { tracerFrom - side, tracerFrom + side, tracerTo + side, tracerTo - side }) Gl.glVertex3f(p.X, p.Y, p.Z);
            Gl.glEnd();
        }
        if (held && !aim && !reloading && !dead)
        {
            Vector3 from = Muzzle(HeldRot), way = Barrel(HeldRot);
            float far = Obstacle(from, way, out _);
            if (Net && HitsPeer(from, way, Reach, out _, out float onFoe)) far = Math.Min(far, onFoe);
            if (!Net && !range && bot.Ray(from, way, out float onBot, out _)) far = Math.Min(far, onBot);
            Halo(from + way * (far - 0.02f), 0.004f + Vector3.Distance(Eye, from + way * far) * 0.004f, 1, 0.9f, 0.8f, 0.8f);
        }
        Gl.glDepthMask(1); Gl.glDisable(0x0BE2);
        Gl.glColor3f(0.02f, 0.015f, 0.012f);
        Gl.glBegin(0x0004);
        foreach (var (at, flat) in holes) Blood.Disc(at, 0.012f, !flat);
        Gl.glEnd();
        Gl.glEnable(0x0B50);
    }

    void Halo(Vector3 c, float r, float red, float green, float blue, float alpha)
    {
        Matrix4x4 eyes = Camera(1);
        Vector3 x = Vector3.TransformNormal(Vector3.UnitX, eyes), y = Vector3.TransformNormal(Vector3.UnitY, eyes);
        Gl.glBegin(0x0006);
        Gl.glColor4f(red, green, blue, alpha);
        Gl.glVertex3f(c.X, c.Y, c.Z);
        Gl.glColor4f(red, green, blue, 0);
        for (int i = 0; i <= 20; i++)
        {
            Vector3 p = c + x * MathF.Cos(i * MathF.Tau / 20) * r + y * MathF.Sin(i * MathF.Tau / 20) * r;
            Gl.glVertex3f(p.X, p.Y, p.Z);
        }
        Gl.glEnd();
    }

    void DrawTargets()
    {
        foreach (Target t in targets)
        {
            Vector3 c = Place(t);
            Box(c.X, (c.Y - t.Radius) / 2, c.Z - 0.03f, 0.05f, c.Y - t.Radius, 0.05f, 0.2f, 0.15f, 0.1f);
            Gl.glPushMatrix();
            Gl.glTranslatef(c.X, c.Y - t.Radius, c.Z);
            Gl.glRotatef(-t.Fall * 180 / MathF.PI, 1, 0, 0);
            Gl.glBegin(0x0004);
            Gl.glNormal3f(0, 0, 1);
            for (int ring = 0; ring < 3; ring++)
            {
                if (ring == 1) Gl.glColor3f(0.8f, 0.8f, 0.76f); else Gl.glColor3f(0.75f, 0.08f, 0.06f);
                Blood.Disc(new Vector3(0, t.Radius, ring * 0.002f), t.Radius * (1 - ring * 0.33f), true);
            }
            Gl.glEnd();
            Gl.glPopMatrix();
        }
    }

    protected override void Render()
    {
        Gl.UseProgram(0);
        Gl.ActiveTexture(0x84C0);
        Gl.glClearColor(0.01f, 0.01f, 0.012f, 1);
        Gl.glClear(0x4100);
        const float deg = 180 / MathF.PI;
        bool menu = page != Page.Play && page != Page.Pause && back != Page.Pause;
        if (menu)
        {
            // in the menu the camera drifts slowly round the table
            yaw = MathF.Sin(clock * 0.17f) * 0.35f; pitch = -0.28f + MathF.Sin(clock * 0.23f) * 0.04f;
        }
        Gl.glRotatef(-slump * 35, 0, 0, 1);
        Gl.glRotatef(-pitch * deg, 1, 0, 0);
        Gl.glRotatef(-yaw * deg, 0, 1, 0);
        Gl.glTranslatef(-Eye.X, -Eye.Y + slump * 0.35f, -Eye.Z);
        Gl.glEnable(0x0B50); Gl.glEnable(0x4000); Gl.glEnable(0x0B57); Gl.glEnable(0x0BA1);
        Lamps();

        Room();
        DrawShells();
        DrawRounds();
        if (range) DrawTargets(); else if (Net) DrawPeers(); else bot.Draw();
        blood.Draw();
        if (!Spectating) { DrawArm(right); DrawArm(left); }
        DrawGun();
        Glow();
        Gl.glDisable(0x0B50);
        MotionBlur();

        ui.Begin(Width, Height, frame);
        Overlay();
        ui.End();
        rightClick = false;
    }

    [DllImport("opengl32.dll")] static extern void glGenTextures(int count, out uint id);
    [DllImport("opengl32.dll")] static extern void glTexParameteri(uint target, uint name, int value);
    [DllImport("opengl32.dll")] static extern void glCopyTexImage2D(uint target, int level, uint format, int x, int y, int w, int h, int border);
    [DllImport("opengl32.dll")] static extern void glMatrixMode(uint mode);
    [DllImport("opengl32.dll")] static extern void glLoadIdentity();
    uint last;
    (int, int) lastSize;

    // lays the previous picture faintly over the new one, then keeps the result for next time
    void MotionBlur()
    {
        if (!Options.Blur || page != Page.Play) { lastSize = (0, 0); return; }
        if (last == 0)
        {
            glGenTextures(1, out last);
            Gl.glBindTexture(0x0DE1, last);
            glTexParameteri(0x0DE1, 0x2801, 0x2601); glTexParameteri(0x0DE1, 0x2800, 0x2601);
        }
        Gl.glBindTexture(0x0DE1, last);
        if (lastSize == (Width, Height))
        {
            glMatrixMode(0x1701); Gl.glPushMatrix(); glLoadIdentity();
            glMatrixMode(0x1700); Gl.glPushMatrix(); glLoadIdentity();
            Gl.glDisable(0x0B71); Gl.glDisable(0x0B57); Gl.glEnable(0x0DE1);
            Gl.glEnable(0x0BE2); Gl.glBlendFunc(0x0302, 0x0303);
            // the same trail length at any frame rate
            float strong = Math.Clamp(Math.Max(fear, shock * 0.6f), 0, 1);
            float light = Math.Min(0.3f, MathF.Exp(-frame / 0.008f)), heavy = Math.Min(0.92f, MathF.Exp(-frame / 0.09f));
            Gl.glColor4f(1, 1, 1, light + (heavy - light) * strong);
            Gl.glBegin(0x0007);
            foreach (var (u, v) in new[] { (0, 0), (1, 0), (1, 1), (0, 1) }) { Gl.glTexCoord2f(u, v); Gl.glVertex3f(u * 2 - 1, v * 2 - 1, 0); }
            Gl.glEnd();
            Gl.glDisable(0x0BE2); Gl.glDisable(0x0DE1); Gl.glEnable(0x0B71); Gl.glEnable(0x0B57);
            glMatrixMode(0x1701); Gl.glPopMatrix();
            glMatrixMode(0x1700); Gl.glPopMatrix();
        }
        glCopyTexImage2D(0x0DE1, 0, 0x1907, 0, 0, Width, Height, 0);
        lastSize = (Width, Height);
        Gl.glBindTexture(0x0DE1, 0);
    }

    void DrawGun()
    {
        if (shotgun) { DrawShotgun(); return; }
        Matrix4x4 where = held
            ? HeldRot * Matrix4x4.CreateTranslation(gunAt)
            : Holder != null ? HolderRot(Holder) * Matrix4x4.CreateTranslation(gunAt)
            : !Net && bot.Holds ? Matrix4x4.CreateRotationZ(MathF.PI / 2) * bot.GunRot * Matrix4x4.CreateTranslation(gunAt)
            : Matrix4x4.CreateRotationZ(gunAt.Y > 0.8f ? 0 : MathF.PI / 2) * Matrix4x4.CreateTranslation(gunAt);
        Matrix4x4 spin = Matrix4x4.CreateTranslation(0, -0.198f, 0) * Matrix4x4.CreateRotationX(cylinder) * Matrix4x4.CreateTranslation(0, 0.198f, 0);
        Matrix4x4[] moves = {
            Matrix4x4.Identity, spin,
            Around(0.098f, 0.183f, Matrix4x4.CreateRotationZ(pull > 0.95f ? 0 : -0.6f * pull)),
            Around(0.047f, 0.145f, Matrix4x4.CreateRotationZ(0.35f * pull)) };
        if (HandLoading) moves[1] *= Matrix4x4.CreateTranslation(0, -0.012f, open * 0.035f); // cylinder swung out
        Matrix4x4 whirl = Around(0.042f, 0.12f, Matrix4x4.CreateRotationZ(twirl));
        var all = Array.ConvertAll(moves, m => m * whirl * gunFit * where);
        var pos = new Vector3[gun.Pos.Length];
        var nor = new Vector3[gun.Pos.Length];
        for (int i = 0; i < pos.Length; i++)
        {
            pos[i] = Vector3.Transform(gun.Pos[i], all[part[i]]);
            nor[i] = Vector3.TransformNormal(gun.Nor[i], all[part[i]]);
        }
        Gl.glColor3f(1, 1, 1);
        Mesh(gun, pos, nor, null);
        if (HandLoading) DrawChambers(all[1]);
    }

    // ---------------------------------------------------------------- menus and on-screen things

    void Overlay()
    {
        float s = ui.S, w = ui.W, h = ui.H;
        foreach (var p in splats)
        {
            float old = clock - p.born, a = Math.Clamp(0.85f - old * 0.09f, dead ? 0.6f : 0, 0.85f);
            ui.Circle(p.x * w, p.y * h + Math.Min(old, 6) * p.r * h * 0.25f, p.r * h, 0.35f, 0, 0, a);
        }
        float pulse = fear * 0.06f * MathF.Sin(clock * 8);
        ui.Vignette(dead ? 0.4f : 0, dead ? 0.95f : 0.75f);
        float dark = dead ? 0 : Math.Clamp(Math.Max(fear * 0.95f + pulse, shock * shock), 0, 1);
        if (dark > 0.01f) { ui.Vignette(0, dark); ui.Vignette(0, dark); }

        if (page == Page.Play)
        {
            if (range)
            {
                ui.Text("HITS " + hits + " / " + shots, 30 * s, 36 * s, 24 * s, 1, 0.9f, 0.7f, 1, 0);
                if (reloading && !ByHand) Reload();
                if (ByHand && reloading) ui.Text("LOADED " + Loaded + " / 6", ui.W - 130 * s, 36 * s, 24 * s, 1, 0.9f, 0.7f);
            }
            if (Over && ui.Click) { if (Net) AskNewRound(); else NewRound(false); }
            if (Net && talking > 0) ui.Text("MIC", w - 60 * s, 36 * s, 22 * s, 0.4f, 1, 0.4f);
            if (Net && me.Seated) // my colour and how many are still alive
                ui.Text("YOU: " + Names[me.Slot] + "   ALIVE " + AliveCount + " / " + seats, 30 * s, 36 * s, 22 * s,
                    Shirts[me.Slot, 0] + 0.35f, Shirts[me.Slot, 1] + 0.35f, Shirts[me.Slot, 2] + 0.35f, 1, 0);
            line.Draw(ui, frame);
            return;
        }

        ui.Rect(0, 0, w, h, 0, 0, 0, page == Page.Main ? 0.3f : 0.6f);
        float bw = 360 * s, bh = 50 * s, x = w / 2, gap = 62 * s;
        float drop = 1 - MathF.Pow(1 - Math.Min(1, age * 2), 3);
        void Title(string text, float size)
        {
            float y = h * 0.17f - (1 - drop) * 80 * s;
            ui.Text(text, x + MathF.Sin(clock * 31) * 1.5f * s, y, size * s, 0.75f, 0.06f, 0.05f, drop);
            ui.Rect(x - 190 * s * drop, y + size * s * 0.75f, 380 * s * drop, 3 * s, 0.75f, 0.1f, 0.08f, 0.9f);
        }

        if (page == Page.Main)
        {
            Title("RUSSIAN ROULETTE", 58);
            if (ui.Button("play", "PLAY VS BOT", x, h * 0.4f - gap, bw, bh, age, 0)) { Leave(""); NewRound(false); Open(Page.Play); }
            if (ui.Button("friend", "PLAY WITH FRIENDS", x, h * 0.4f, bw, bh, age, 0)) { netNote = ""; Open(Page.Friend); }
            if (ui.Button("range", "TRAINING RANGE", x, h * 0.4f + gap, bw, bh, age, 1)) { Leave(""); NewRound(true); Open(Page.Play); }
            if (ui.Button("set", "SETTINGS", x, h * 0.4f + gap * 2, bw, bh, age, 2)) { back = Page.Main; Open(Page.Settings); }
            if (ui.Button("quit", "QUIT", x, h * 0.4f + gap * 3, bw, bh, age, 3)) FindForm().Close();
            if (ui.Button("gun", "GUN: " + GunName.ToUpperInvariant(), x, h * 0.4f + gap * 4, bw, bh, age, 3)) ChooseGun(shotgun ? 0 : 1);
        }
        else if (page == Page.Pause)
        {
            back = Page.Main;
            Title("PAUSED", 48);
            if (ui.Button("res", "RESUME", x, h * 0.4f, bw, bh, age, 0)) Open(Page.Play);
            if (ui.Button("new", "RESTART", x, h * 0.4f + gap, bw, bh, age, 1)) { if (Net) AskNewRound(); else NewRound(range); Open(Page.Play); }
            if (ui.Button("set2", "SETTINGS", x, h * 0.4f + gap * 2, bw, bh, age, 2)) { back = Page.Pause; Open(Page.Settings); }
            if (ui.Button("main", "MAIN MENU", x, h * 0.4f + gap * 3, bw, bh, age, 3)) { Leave(""); NewRound(false); Open(Page.Main); }
            if (ui.Button("gun2", "GUN: " + GunName.ToUpperInvariant(), x, h * 0.4f + gap * 4, bw, bh, age, 3)) { ChooseGun(shotgun ? 0 : 1); Open(Page.Play); }
        }
        else if (page == Page.Settings) Settings(x, h * 0.29f, Title);
        else if (page == Page.Friend) FriendPage(x, Title);
        else ControlsPage(x, Title);
    }

    void Settings(float x, float top, Action<string, float> title)
    {
        float s = ui.S, row = 33 * s, y = top - 40 * s;
        title("SETTINGS", 44);
        // a row: name on the left, arrows around the value
        int Choice(string name, string value)
        {
            int turn = 0;
            ui.Text(name, x - 260 * s, y, 21 * s, 0.85f, 0.82f, 0.78f, 1, 0);
            if (ui.Button(name + "<", "<", x + 70 * s, y, 40 * s, 36 * s, age, 0)) turn = -1;
            ui.Text(value, x + 160 * s, y, 21 * s, 1, 0.9f, 0.7f);
            if (ui.Button(name + ">", ">", x + 250 * s, y, 40 * s, 36 * s, age, 0)) turn = 1;
            y += row;
            if (turn != 0) changed = true;
            return turn;
        }
        changed = false;
        Options.Mouse = Math.Clamp(Options.Mouse + Choice("Mouse speed", Options.Mouse.ToString()), 3, 30);
        Options.Volume = Math.Clamp(Options.Volume + Choice("Volume", Options.Volume.ToString()), 0, 10);
        Options.Quality = (Options.Quality + 3 + Choice("Graphics", new[] { "LOW", "MEDIUM", "HIGH" }[Options.Quality])) % 3;
        int fps = Options.FpsSteps[Options.Fps];
        Options.Fps = Math.Clamp(Options.Fps + Choice("FPS limit", fps == 0 ? "OFF" : fps.ToString()), 0, Options.FpsSteps.Length - 1);
        if (Choice("Window", Options.Fullscreen ? "FULLSCREEN" : "WINDOWED") != 0) Options.Fullscreen = !Options.Fullscreen;
        if (Choice("Reload", Options.ReloadKind == 1 ? "BY HAND" : "MINIGAME") != 0) { Options.ReloadKind = 1 - Options.ReloadKind; reloading = false; }
        if (Choice("Blood", Options.Gore ? "ON" : "OFF") != 0) Options.Gore = !Options.Gore;
        if (Choice("Motion blur", Options.Blur ? "ON" : "OFF") != 0) Options.Blur = !Options.Blur;
        Options.Voice = (Options.Voice + 3 + Choice("Voice chat", new[] { "OFF", "OPEN MIC", "HOLD V" }[Options.Voice])) % 3;
        Options.VoiceVolume = Math.Clamp(Options.VoiceVolume + Choice("Voice volume", Options.VoiceVolume.ToString()), 0, 10);
        Options.MicLevel = Math.Clamp(Options.MicLevel + Choice("Mic sensitivity", Options.MicLevel.ToString()), 1, 10);
        if (changed) { Options.Save(); Apply(); RuletSound.Loop("ambient", 0.35f); }
        if (ui.Button("ctl", "CONTROLS", x, y + 16 * s, 300 * s, 44 * s, age, 1)) Open(Page.Controls);
        if (ui.Button("bk", "BACK", x, y + 68 * s, 300 * s, 44 * s, age, 2)) Open(back);
    }

    bool changed;

    void ControlsPage(float x, Action<string, float> title)
    {
        float s = ui.S, row = Math.Min(34 * s, ui.H * 0.54f / Options.Actions.Length), y = ui.H * 0.27f;
        title("CONTROLS", 40);
        for (int i = 0; i < Options.Actions.Length; i++, y += row)
        {
            ui.Text(Options.Actions[i], x - 250 * s, y, row * 0.55f, 0.85f, 0.82f, 0.78f, 1, 0);
            if (ui.Button("k" + i, rebind == i ? "PRESS A KEY..." : Options.Name(i), x + 140 * s, y, 230 * s, row * 0.88f, age, 0)) rebind = i;
        }
        if (ui.Button("def", "DEFAULTS", x - 130 * s, y + 26 * s, 220 * s, 40 * s, age, 1)) { Options.DefaultKeys(); Options.Save(); }
        if (ui.Button("bk2", "BACK", x + 130 * s, y + 26 * s, 220 * s, 40 * s, age, 2)) Open(Page.Settings);
    }

    class Casing { public float X, Y, Vx, Vy, Turn; public bool Brass, Rang; }
    List<Casing> casings = new List<Casing>();
    float[] slide = new float[6];

    // the opened cylinder: drag bullets from the tray into the holes
    void Reload()
    {
        float s = ui.S, cx = ui.W / 2, cy = ui.H * 0.42f;
        ui.Rect(0, 0, ui.W, ui.H, 0, 0, 0, 0.5f);
        if (shotgun) ui.Rect(cx - 250 * s, cy - 55 * s, 500 * s, 110 * s, 0.32f, 0.33f, 0.35f, 1); // the tube
        else
        {
            ui.Circle(cx, cy, 150 * s, 0.32f, 0.33f, 0.35f, 1);
            ui.Circle(cx, cy, 26 * s, 0.18f, 0.18f, 0.2f, 1);
        }
        void Bullet(float x, float y, float r)
        {
            if (shotgun) // seen from behind: red hull, brass head, primer
            {
                ui.Circle(x, y, r, 0.6f, 0.07f, 0.05f, 1);
                ui.Circle(x, y, r * 0.75f, 0.78f, 0.58f, 0.2f, 1);
                ui.Circle(x, y, r * 0.25f, 0.55f, 0.45f, 0.3f, 1);
                return;
            }
            ui.Circle(x, y, r, 0.78f, 0.58f, 0.2f, 1);
            ui.Circle(x, y, r * 0.62f, 0.72f, 0.45f, 0.28f, 1);
            ui.Circle(x - r * 0.2f, y - r * 0.2f, r * 0.2f, 1, 0.9f, 0.7f, 0.7f);
        }
        bool drop = dragging && !ui.Down;
        for (int i = 0; i < 6; i++)
        {
            int c = (turns + i) % 6; // the top hole is the one that fires next
            float a = -MathF.PI / 2 + i * Notch, x = cx + MathF.Cos(a) * 92 * s, y = cy + MathF.Sin(a) * 92 * s;
            if (shotgun) { x = cx + (i - 2.5f) * 80 * s; y = cy; }
            bool over = Vector2.Distance(ui.Mouse, new Vector2(x, y)) < 40 * s;
            ui.Circle(x, y, 38 * s, over ? 0.45f : 0.12f, over ? 0.35f : 0.11f, 0.1f, 1);
            slide[c] = Math.Max(0, slide[c] - frame * 5);
            // a new round starts big and sinks into the chamber
            if (chambers[c] == 1) Bullet(x, y - slide[c] * slide[c] * 45 * s, (32 + slide[c] * 12) * s);
            if (chambers[c] == 2) { ui.Circle(x, y, 32 * s, 0.45f, 0.36f, 0.16f, 1); ui.Circle(x, y, 9 * s, 0.08f, 0.06f, 0.04f, 1); }
            if (over && drop && chambers[c] == 0) { chambers[c] = 1; slide[c] = 1; RuletSound.Play("load"); }
            if (over && rightClick && chambers[c] != 0) {
                casings.Add(new Casing { X = x, Y = y, Vx = ((float)random.NextDouble() - 0.5f) * 260 * s, Vy = -220 * s, Brass = chambers[c] == 1 });
                chambers[c] = 0; RuletSound.Play("load", 0.6f);
            }
        }
        ui.Text("NEXT", shotgun ? cx - 200 * s : cx, shotgun ? cy - 80 * s : cy - 170 * s, 18 * s, 1, 0.8f, 0.5f);
        float tray = cy + 230 * s;
        ui.Rect(cx - 170 * s, tray - 36 * s, 340 * s, 72 * s, 0.2f, 0.12f, 0.07f, 0.95f);
        for (int i = -2; i <= 2; i++) Bullet(cx + i * 62 * s, tray, 24 * s);
        if (ui.Click && ui.Over(cx - 170 * s, tray - 36 * s, 340 * s, 72 * s)) { dragging = true; ui.Click = false; RuletSound.Play("tick"); }
        if (ui.Button("close", "CLOSE", cx + (shotgun ? 350 : 290) * s, cy, 160 * s, 44 * s, 1, 0)) reloading = false;
        for (int i = casings.Count - 1; i >= 0; i--)
        {
            Casing k = casings[i];
            k.Vy += 1500 * s * frame; k.X += k.Vx * frame; k.Y += k.Vy * frame; k.Turn += k.Vx * frame * 0.05f;
            if (k.Y > ui.H - 24 * s && k.Vy > 0)
            {
                if (!k.Rang) RuletSound.Play("casing", 0.7f);
                if (k.Rang && k.Vy < 140 * s) { casings.RemoveAt(i); continue; }
                k.Rang = true; k.Y = ui.H - 24 * s; k.Vy *= -0.4f; k.Vx *= 0.7f;
            }
            float ex = MathF.Cos(k.Turn) * 11 * s, ey = MathF.Sin(k.Turn) * 11 * s;
            for (int p = -1; p <= 1; p++) ui.Circle(k.X + ex * p, k.Y + ey * p, 9 * s, 0.7f, 0.52f, 0.2f, 1);
            if (k.Brass) ui.Circle(k.X + ex * 2, k.Y + ey * 2, 8 * s, 0.72f, 0.45f, 0.28f, 1);
        }
        if (dragging) Bullet(ui.Mouse.X, ui.Mouse.Y, 32 * s);
        if (!ui.Down) dragging = false;
    }
}
