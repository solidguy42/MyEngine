using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

// The 3D picture in the middle of the editor
class SceneView : EngineView
{
    public Scene Scene = new Scene();
    Camera camera = new Camera();
    Input input;
    Shader shader;
    Shadows shadows;
    Shader sky;
    float time;
    Point mouse;
    GameObject dragged;
    float dragHeight, offsetX, offsetZ;
    public event Action<GameObject> Picked, Moved;
    public event Action Stopped;
    Player player;
    JoltWorld jolt;
    List<GameObject> originals;
    List<object[]> originalStates;
    public bool GameMode;
    PhysGun gun = new PhysGun();
    Post post;
    float stepTimer, lastY;
    bool swimming;
    Fire fire = new Fire();
    Shader flame;
    float editX, editY, editZ, editYaw, editPitch;

    public void Play()
    {
        if (player != null) return;
        editX = camera.X; editY = camera.Y; editZ = camera.Z; editYaw = camera.Yaw; editPitch = camera.Pitch;
        camera.Yaw = 0; camera.Pitch = 0;
        dragged = null;
        originals = new List<GameObject>(Scene.Objects);
        originalStates = new List<object[]>();
        foreach (GameObject o in originals)
        {
            originalStates.Add(new object[] { o.X, o.Y, o.Z, o.Color, o.OnFire, o.Physics });
            o.ResetMotion(); o.BurnTime = 0;
        }
        player = new Player(Scene);
        jolt = JoltWorld.TryCreate(Scene);
        Focus();
        Cursor.Position = Center();
        Cursor.Hide();
    }

    void Stop()
    {
        if (player == null) return;
        if (GameMode) { Cursor.Show(); return; }
        player = null;
        gun.Held = null;
        if (jolt != null) { jolt.Dispose(); jolt = null; }
        // put everything back the way it was before Play
        Scene.Objects.Clear();
        Scene.Objects.AddRange(originals);
        for (int i = 0; i < originals.Count; i++)
        {
            GameObject o = originals[i];
            object[] was = originalStates[i];
            o.X = (float)was[0]; o.Y = (float)was[1]; o.Z = (float)was[2];
            o.Color = (Color)was[3]; o.OnFire = (bool)was[4]; o.Physics = (bool)was[5];
            o.ResetMotion();
        }
        fire.Clear();
        Sand.Clear();
        camera.X = editX; camera.Y = editY; camera.Z = editZ; camera.Yaw = editYaw; camera.Pitch = editPitch;
        Cursor.Show();
        Stopped();
    }

    // The burning object closest to the camera lights up its surroundings
    void LightFromFire()
    {
        GameObject best = null;
        float bestDistance = float.MaxValue;
        foreach (GameObject o in Scene.Objects)
        {
            float d = (o.X - camera.X) * (o.X - camera.X) + (o.Z - camera.Z) * (o.Z - camera.Z);
            if (o.OnFire && d < bestDistance) { best = o; bestDistance = d; }
        }
        float power = best == null ? 0 : 1 + 0.15f * (float)Math.Sin(time * 17) + 0.1f * (float)Math.Sin(time * 29);
        if (best != null) Gl.glLightfv(0x4001, 0x1203, new float[] { best.X, best.Y + best.SizeY / 2 + 0.6f, best.Z, 1 });
        Gl.glLightfv(0x4001, 0x1201, new float[] { power, 0, 0, 1 });
    }

    // F in Play mode: set the wood you are looking at on fire
    void Ignite()
    {
        Ray ray = new Ray(camera, Width / 2, Height / 2, Width, Height);
        GameObject best = null;
        float bestDistance = 30;
        foreach (GameObject o in Scene.Objects)
        {
            float d = ray.Hit(o);
            if (d >= 0 && d < bestDistance && o.Material != 5) { best = o; bestDistance = d; }
        }
        if (best != null && best.Material == 2) best.OnFire = true;
    }

    // Left click in Play mode: throw a wooden box
    void Throw()
    {
        if (Scene.Objects.Count - originals.Count >= 60) return;
        float[] d = new Ray(camera, Width / 2, Height / 2, Width, Height).Dir;
        GameObject o = Scene.Add("Thrown", camera.X + d[0] * 1.2f, camera.Y + d[1] * 1.2f, camera.Z + d[2] * 1.2f,
            0.6f, 0.6f, 0.6f, Color.FromArgb(160, 105, 55));
        o.Material = 2;
        o.Physics = true;
        o.VX = d[0] * 14; o.VY = d[1] * 14 + 2; o.VZ = d[2] * 14;
    }

    Ray Aim() { return new Ray(camera, Width / 2, Height / 2, Width, Height); }

    // The small cross in the middle; it turns cyan while you hold something
    void Crosshair()
    {
        Gl.UseProgram(0);
        Gl.glDisable(0x0B71);
        Gl.glMatrixMode(0x1701); Gl.glLoadIdentity();
        Gl.glMatrixMode(0x1700); Gl.glLoadIdentity();
        float x = 9f / Width, y = 9f / Height;
        Gl.glColor3f(gun.Held == null ? 1 : 0, 1, 1);
        Gl.glBegin(0x0001);
        Gl.glVertex3f(-x, 0, 0); Gl.glVertex3f(x, 0, 0);
        Gl.glVertex3f(0, -y, 0); Gl.glVertex3f(0, y, 0);
        Gl.glEnd();
        Gl.glEnable(0x0B71);
    }

    Point Center() { return PointToScreen(new Point(Width / 2, Height / 2)); }

    public SceneView()
    {
        input = new Input(this);
        KeyDown += (s, e) => { if (e.KeyCode == Keys.F2) Post.Cinema = !Post.Cinema; if (e.KeyCode == Keys.E && player != null && jolt != null) jolt.Toggle(player, camera); if (e.KeyCode == Keys.Escape) Stop(); if (e.KeyCode == Keys.F && player != null) Ignite(); if (e.KeyCode == Keys.G && player != null) gun.Freeze(Scene); };
        MouseWheel += (s, e) => { if (player != null) gun.Scroll(Math.Sign(e.Delta)); };
        LostFocus += (s, e) => Stop();
        MouseDown += (s, e) =>
        {
            if (player != null)
            {
                if (GameMode && !Focused) { Focus(); Cursor.Hide(); return; }
                if (jolt != null && jolt.Driving) return;
                if (e.Button == MouseButtons.Right) gun.Grab(Scene, Aim());
                if (e.Button == MouseButtons.Left) { if (gun.Held != null) gun.Throw(Scene, Aim().Dir); else Throw(); }
                return;
            }
            Focus();
            mouse = e.Location;
            if (e.Button == MouseButtons.Left) Pick(e.X, e.Y);
        };
        MouseUp += (s, e) => { if (e.Button == MouseButtons.Left) dragged = null; if (e.Button == MouseButtons.Right && gun.Held != null) gun.Release(Scene); };
        MouseMove += (s, e) =>
        {
            if (player != null) return;
            if (e.Button == MouseButtons.Right) camera.Turn(e.X - mouse.X, e.Y - mouse.Y);
            else if (e.Button == MouseButtons.Left && e.Location != mouse) Drag(e.X, e.Y);
            mouse = e.Location;
        };
    }

    void Pick(int x, int y)
    {
        Ray ray = new Ray(camera, x, y, Width, Height);
        GameObject best = null;
        float bestDistance = float.MaxValue;
        foreach (GameObject o in Scene.Objects)
        {
            float d = ray.Hit(o);
            if (d >= 0 && d < bestDistance) { best = o; bestDistance = d; }
        }
        Picked(best);
        dragged = best == null || best.Name == "Baseplate" ? null : best; // the floor stays put
        if (dragged == null) return;
        dragHeight = ray.Start[1] + ray.Dir[1] * bestDistance;
        offsetX = best.X - (ray.Start[0] + ray.Dir[0] * bestDistance);
        offsetZ = best.Z - (ray.Start[2] + ray.Dir[2] * bestDistance);
    }

    // Slide the object sideways, in steps of 0.5
    void Drag(int x, int y)
    {
        if (dragged == null) return;
        Ray ray = new Ray(camera, x, y, Width, Height);
        float d = (dragHeight - ray.Start[1]) / ray.Dir[1];
        if (!(d > 0 && d < 300)) return;
        dragged.X = Snap(ray.Start[0] + ray.Dir[0] * d + offsetX);
        dragged.Z = Snap(ray.Start[2] + ray.Dir[2] * d + offsetZ);
        Moved(dragged);
    }

    static float Snap(float v)
    {
        return (float)Math.Max(-500, Math.Min(500, Math.Round(v * 2) / 2));
    }

    protected override void Start()
    {
        shader = new Shader("shaders/light.vert", "shaders/light.frag");
        Textures.Load(shader);
        post = new Post();
        Scene.WaterShader = new Shader("shaders/water.vert", "shaders/water.frag");
        Water.Load(Scene.WaterShader);
        shadows = new Shadows();
        CarModel.Load();
        Scenery.Load();
        shader.Use();
        shader.Set("sceneColor", 9);
        shader.Set("sceneDepth", 10);
        shader.Set("farShadowMap", 11);
        Scene.BeforeWater = post.Copy;
        Spray.Load();
        flame = new Shader("shaders/fire.vert", "shaders/fire.frag");
        sky = new Shader("shaders/sky.vert", "shaders/sky.frag");
    }

    protected override void Step(float seconds)
    {
        time += seconds;
        SkyTime.Advance(seconds);
        fire.Step(Scene, seconds, player != null);
        Water.Step(Scene, camera, seconds);
        Spray.Step(seconds);
        if (player == null) { Sound.Quiet(); camera.Move(input, seconds); return; }
        if (jolt != null && jolt.Driving)
        {
            if (Focused) Cursor.Position = Center();
            jolt.Drive(input);
            if (!jolt.Step(Scene, seconds)) { jolt = null; return; }
            jolt.Chase(camera);
            System.Numerics.Vector3 at = jolt.CarPosition;
            player.X = at.X; player.Y = at.Y; player.Z = at.Z;
            Sound.Quiet();
            Net.Step(seconds, player.X, player.Y, player.Z, camera.Yaw);
            return;
        }
        if (Focused)
        {
            Point center = Center();
            camera.Turn((Cursor.Position.X - center.X) / 2f, (Cursor.Position.Y - center.Y) / 2f);
            Cursor.Position = center;
        }
        player.Step(input, camera.Yaw, seconds);
        gun.Step(Scene, Aim(), input.Down(Keys.R), input.Down(Keys.T));
        if (jolt == null) Physics.Step(Scene, seconds);
        else if (!jolt.Step(Scene, seconds)) jolt = null;
        Sand.Step(Scene, player, seconds);
        if (input.Down(Keys.W) || input.Down(Keys.A) || input.Down(Keys.S) || input.Down(Keys.D))
            foreach (GameObject w in Scene.Objects) // your own wake while swimming
                if (w.Material == 5 && Math.Abs(player.X - w.X) < w.SizeX / 2 && Math.Abs(player.Z - w.Z) < w.SizeZ / 2
                    && Math.Abs(player.Y + 1.2f - w.Y - w.SizeY / 2) < 0.8f)
                {
                    Water.Disturb(player.X, player.Z, 0.3f, 0.3f, 0.02f, 0.03f);
                    swimming = true;
                    if (stepTimer <= 0) { Sound.Splash(0.15f); stepTimer = 0.7f; }
                    Spray.Emit(player.X, w.Y + w.SizeY / 2, player.Z, 0.45f, 4, 2.8f);
                }
        stepTimer -= seconds;
        bool walking = input.Down(Keys.W) || input.Down(Keys.A) || input.Down(Keys.S) || input.Down(Keys.D);
        if (walking && !swimming && stepTimer <= 0 && Math.Abs(player.Y - lastY) < 0.08f)
        {
            Sound.Step();
            stepTimer = input.Down(Keys.ShiftKey) ? 0.3f : 0.45f;
        }
        swimming = false;
        lastY = player.Y;
        float sea = 0, fireNear = 0; // louder the closer you are
        foreach (GameObject o in Scene.Objects)
        {
            float dx = Math.Max(0, Math.Abs(player.X - o.X) - o.SizeX / 2), dz = Math.Max(0, Math.Abs(player.Z - o.Z) - o.SizeZ / 2);
            float far = (float)Math.Sqrt(dx * dx + dz * dz);
            if (o.Material == 5) sea = Math.Max(sea, 1 - far / 40);
            if (o.OnFire) fireNear = Math.Max(fireNear, 1 - far / 15);
        }
        Sound.Loops(sea, fireNear);
        Net.Step(seconds, player.X, player.Y, player.Z, camera.Yaw);
        camera.X = player.X; camera.Y = player.Y + 1.6f; camera.Z = player.Z;
    }

    // A rectangle covering the whole screen; each corner knows which way it looks
    void DrawSky()
    {
        Gl.glDisable(0x0B71);
        sky.Use();
        Gl.glBegin(0x0007);
        Corner(0, Height, -1, -1); Corner(Width, Height, 1, -1);
        Corner(Width, 0, 1, 1); Corner(0, 0, -1, 1);
        Gl.glEnd();
        Gl.glEnable(0x0B71);
    }

    void Corner(int mx, int my, float x, float y)
    {
        float[] d = new Ray(camera, mx, my, Width, Height).Dir;
        Gl.glNormal3f(d[0], d[1], d[2]);
        Gl.glVertex3f(x, y, 0);
    }

    protected override void Render()
    {
        shadows.Draw(Scene, camera, Width, Height);
        post.Begin(Width, Height);
        SkyTime.Apply();
        DrawSky();
        camera.Apply();
        Gl.glLightfv(0x4000, 0x1201, new float[] { time, 0, 0, 1 }); // the water shader reads the time from here
        Gl.glLightfv(0x4000, 0x1203, SkyTime.LightDir);
        SkyTime.Apply();
        SkyTime.SunOnScreen(camera, Width, Height);
        Gl.glLightfv(0x4002, 0x1203, new float[] { 0, 1, 0, 0 }); // which way is up
        Gl.glLightfv(0x4003, 0x1203, new float[] { 0, 0, 0, 1 }); // where the world's center is
        Gl.glLightfv(0x4004, 0x1203, new float[] { 1, 0, 0, 0 }); // which way is world X
        LightFromFire();
        shader.Use();
        Sand.Bind();
        shader.Set("sandMap", 5);
        GameObject selected = Scene.Selected;
        if (player != null) Scene.Selected = null;
        Water.Bind();
        shader.Use();
        Net.Draw();
        Scene.Draw(true);
        if (player == null) { shader.Use(); CarModel.Preview(Scene); }
        Spray.Draw();
        Scene.Selected = selected;
        fire.Draw(flame, camera);
        post.View(camera.X, camera.Y, camera.Z, camera.Yaw, camera.Pitch, time);
        post.End();
        if (player != null) Crosshair();
    }
}
