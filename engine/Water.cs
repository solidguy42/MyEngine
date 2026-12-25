using System;

// Real wave simulation: a grid of water heights that spreads ripples, plus the foam they leave
static class Water
{
    const int N = 256;
    const float Cell = 0.25f;
    static float[] now = new float[N * N], old = new float[N * N], foam = new float[N * N], pixels = new float[N * N * 3], depth = new float[N * N];
    static bool[] wall = new bool[N * N];
    static float scanTimer;
    static float originX = -32, originZ = -32, waiting, time;
    static uint map, foamMap;

    static float Wave(double a, double size) { double s = Math.Sin(a) * 0.5 + 0.5; return (float)(size * (s * s - 0.375)); }

    // Height above the flat surface: big waves (same formula as water.vert) + ripples
    public static float Height(float x, float z)
    {
        int i = (int)((x - originX) / Cell), j = (int)((z - originZ) / Cell);
        float ripple = i >= 0 && j >= 0 && i < N && j < N ? now[j * N + i] : 0;
        float deep = i >= 0 && j >= 0 && i < N && j < N ? depth[j * N + i] : 10;
        return ripple + Math.Min(1, deep / 1.5f) * (Wave(x * 0.55 + z * 0.25 + time * 1.3, 0.13) + Wave(-x * 0.35 + z * 0.9 + time * 1.8, 0.08)
             + Wave(x * 1.7 - z * 1.1 + time * 2.6, 0.035));
    }

    public static void Disturb(float x, float z, float rx, float rz, float push, float white)
    {
        for (int j = (int)((z - rz - originZ) / Cell); j <= (int)((z + rz - originZ) / Cell); j++)
            for (int i = (int)((x - rx - originX) / Cell); i <= (int)((x + rx - originX) / Cell); i++)
            {
                if (i < 1 || j < 1 || i >= N - 1 || j >= N - 1) continue;
                int k = j * N + i;
                now[k] = Math.Max(-0.6f, now[k] - push);
                foam[k] = Math.Min(1, foam[k] + white);
            }
    }

    public static void Step(Scene scene, Camera c, float seconds)
    {
        time += seconds;
        Follow(c.X, c.Z);
        scanTimer -= seconds;
        if (scanTimer <= 0) { Scan(scene); scanTimer = 0.5f; }
        waiting = Math.Min(waiting + seconds, 0.1f);
        while (waiting >= 1f / 30)
        {
            waiting -= 1f / 30;
            Touch(scene);
            for (int j = 1; j < N - 1; j++)
                for (int i = 1; i < N - 1; i++)
                {
                    int k = j * N + i;
                    foam[k] *= 0.98f;
                    if (wall[k]) { old[k] = 0; continue; }
                    float h = now[k]; // a wall sends the wave back
                    float sum = (wall[k - 1] ? h : now[k - 1]) + (wall[k + 1] ? h : now[k + 1])
                              + (wall[k - N] ? h : now[k - N]) + (wall[k + N] ? h : now[k + N]);
                    int edge = Math.Min(Math.Min(i, N - 1 - i), Math.Min(j, N - 1 - j));
                    float next = (sum * 0.5f - old[k]) * (edge < 24 ? 0.85f + 0.12f * edge / 24 : 0.972f); // waves die out
                    old[k] = Math.Abs(next) < 0.001f ? 0 : next;
                }
            float[] swap = now; now = old; old = swap;
        }
    }

    // How deep the water is in every cell, and where ripples must bounce
    static void Scan(Scene scene)
    {
        for (int k = 0; k < N * N; k++) { depth[k] = -1; wall[k] = true; }
        foreach (GameObject w in scene.Objects)
        {
            if (w.Material != 5) continue;
            Cells(w.X, w.Z, w.SizeX / 2, w.SizeZ / 2, (k, x, z) => { depth[k] = 10; wall[k] = false; });
            float top = w.Y + w.SizeY / 2;
            foreach (GameObject o in scene.Objects)
            {
                if (o.Material == 5 || o.Physics) continue;
                Cells(o.X, o.Z, o.HalfX, o.HalfZ, (k, x, z) =>
                {
                    float ground = o.TopAt(x, z);
                    if (depth[k] < 0 || ground < top - w.SizeY) return;
                    depth[k] = Math.Max(0, Math.Min(depth[k], top - ground));
                    if (ground >= top) wall[k] = true;
                });
            }
        }
        for (int k = 0; k < N * N; k++) if (depth[k] < 0) depth[k] = 10;
    }

    static void Cells(float x, float z, float rx, float rz, Action<int, float, float> act)
    {
        int i0 = Math.Max(0, (int)((x - rx - originX) / Cell)), i1 = Math.Min(N - 1, (int)((x + rx - originX) / Cell));
        int j0 = Math.Max(0, (int)((z - rz - originZ) / Cell)), j1 = Math.Min(N - 1, (int)((z + rz - originZ) / Cell));
        for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++) act(j * N + i, originX + (i + 0.5f) * Cell, originZ + (j + 0.5f) * Cell);
    }

    // Everything that crosses the surface pushes the water
    static void Touch(Scene scene)
    {
        foreach (GameObject w in scene.Objects)
        {
            if (w.Material != 5) continue;
            float top = w.Y + w.SizeY / 2;
            foreach (GameObject o in scene.Objects)
            {
                if (o.Material == 5 || o.HalfX > 10 || o.HalfZ > 10) continue;
                if (Math.Abs(o.X - w.X) > w.SizeX / 2 || Math.Abs(o.Z - w.Z) > w.SizeZ / 2) continue;
                if (o.Y - o.HalfY > top + 0.3f || o.Y + o.HalfY < top - 0.3f) continue;
                float speed = Math.Abs(o.VY) + 0.4f * (float)Math.Sqrt(o.VX * o.VX + o.VZ * o.VZ);
                float force = speed * (float)Math.Sqrt(Physics.Density(o) * o.SizeX * o.SizeY * o.SizeZ);
                if (o.VY < -2) Sound.Splash(force * 0.08f);
                if (o.VY < -2) Spray.Emit(o.X, top, o.Z, Math.Max(o.HalfX, o.HalfZ), Math.Min(120, (int)(force * 8)), -o.VY);
                if (speed > 0.7f) Disturb(o.X, o.Z, o.HalfX, o.HalfZ, Math.Min(0.14f, force * 0.012f), Math.Min(0.3f, force * 0.025f));
                else Disturb(o.X, o.Z, o.HalfX + 0.15f, o.HalfZ + 0.15f, 0, 0.004f);
            }
        }
    }

    // The simulated area (64 x 64 meters) moves along with the camera
    static void Follow(float x, float z)
    {
        int dx = (int)((x - originX) / Cell) - N / 2, dz = (int)((z - originZ) / Cell) - N / 2;
        if (Math.Abs(dx) < 48 && Math.Abs(dz) < 48) return;
        now = Shift(now, dx, dz); old = Shift(old, dx, dz); foam = Shift(foam, dx, dz);
        originX += dx * Cell; originZ += dz * Cell;
        scanTimer = 0;
    }

    static float[] Shift(float[] a, int dx, int dz)
    {
        float[] b = new float[N * N];
        for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++)
                if (i + dx >= 0 && i + dx < N && j + dz >= 0 && j + dz < N) b[j * N + i] = a[(j + dz) * N + i + dx];
        return b;
    }

    public static void Load(Shader shader)
    {
        shader.Use();
        shader.Set("rippleMap", 3);
        shader.Set("foamMap", 4);
        shader.Set("sceneColor", 9);
        shader.Set("sceneDepth", 10);
        Gl.glGenTextures(1, out map);
        Gl.glBindTexture(0x0DE1, map);
        Gl.glTexParameteri(0x0DE1, 0x2801, 0x2601);
        Gl.glTexParameteri(0x0DE1, 0x2800, 0x2601);
        Gl.glTexParameteri(0x0DE1, 0x2802, 0x812F);
        Gl.glTexParameteri(0x0DE1, 0x2803, 0x812F);
        Gl.glBindTexture(0x0DE1, 0);
        foamMap = Textures.Single("textures/foam.jpg");
    }

    public static void Bind()
    {
        for (int k = 0; k < N * N; k++) { pixels[k * 3] = now[k]; pixels[k * 3 + 1] = foam[k]; pixels[k * 3 + 2] = depth[k]; }
        Gl.ActiveTexture(0x84C3);
        Gl.glBindTexture(0x0DE1, map);
        var pin = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
        Gl.glTexImage2D(0x0DE1, 0, 0x8815, N, N, 0, 0x1907, 0x1406, pin.AddrOfPinnedObject());
        pin.Free();
        Gl.ActiveTexture(0x84C4);
        Gl.glBindTexture(0x0DE1, foamMap);
        Gl.ActiveTexture(0x84C0);
        Gl.glLightfv(0x4005, 0x1201, new float[] { originX, originZ, N * Cell, 1 });
    }
}
