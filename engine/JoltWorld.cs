using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Windows.Forms;
using JoltPhysicsSharp;

// Physics by Jolt: boxes, beach and a drivable car (E: get in or out, Space: handbrake, R: flip back)
class JoltWorld
{
    class Entry
    {
        public BodyID Id;
        public bool Moves;
        public string Shape;
        public Vector3 Pos, Vel, Spin; // what we wrote to the object last time
    }

    static JobSystemThreadPool jobs;
    static TempAllocator temp;
    static readonly ObjectLayer Fixed = new ObjectLayer(0), Moving = new ObjectLayer(1);

    PhysicsSystem physics;
    BodyInterface bodies;
    Dictionary<GameObject, Entry> map = new Dictionary<GameObject, Entry>();
    float waiting;

    BodyID car;
    VehicleConstraint vehicle;
    WheeledVehicleController driver;
    List<GameObject> parts = new List<GameObject>();
    public bool Driving;

    public static JoltWorld TryCreate(Scene scene)
    {
        if (PhysicsCheck.Status != "Jolt OK") return null;
        try { return new JoltWorld(scene); }
        catch (Exception ex) { PhysicsCheck.Fail(ex); return null; }
    }

    JoltWorld(Scene scene)
    {
        if (jobs == null) jobs = new JobSystemThreadPool();
        if (temp == null) temp = MakeAllocator();

        ObjectLayerPairFilterTable pairs = new ObjectLayerPairFilterTable(2);
        pairs.EnableCollision(Moving, Fixed);
        pairs.EnableCollision(Moving, Moving);
        BroadPhaseLayerInterfaceTable broad = new BroadPhaseLayerInterfaceTable(2, 1);
        broad.MapObjectToBroadPhaseLayer(Fixed, new BroadPhaseLayer(0));
        broad.MapObjectToBroadPhaseLayer(Moving, new BroadPhaseLayer(0));

        // these three filters are "required": they must be set while the object is being made
        PhysicsSystemSettings s = new PhysicsSystemSettings
        {
            MaxBodies = 4096, MaxBodyPairs = 8192, MaxContactConstraints = 4096,
            ObjectLayerPairFilter = pairs,
            BroadPhaseLayerInterface = broad,
            ObjectVsBroadPhaseLayerFilter = new ObjectVsBroadPhaseLayerFilterTable(broad, 1, pairs, 2)
        };
        physics = new PhysicsSystem(s);
        physics.Gravity = new Vector3(0, -15, 0);
        bodies = physics.BodyInterface;

        Sync(scene);
        MakeCar(scene);
        physics.OptimizeBroadPhase();
    }

    // The binding does not list how this is made, so we find it at run time
    static TempAllocator MakeAllocator()
    {
        Type type = typeof(Foundation).Assembly.GetTypes().First(t => !t.IsAbstract && typeof(TempAllocator).IsAssignableFrom(t));
        ConstructorInfo make = type.GetConstructors().OrderBy(c => c.GetParameters().Length).First();
        object[] args = make.GetParameters().Select(p => p.ParameterType == typeof(int) ? (object)(10 * 1024 * 1024)
            : p.ParameterType == typeof(uint) ? (object)(10u * 1024 * 1024) : p.HasDefaultValue ? p.DefaultValue : null).ToArray();
        return (TempAllocator)make.Invoke(args);
    }

    static Quaternion Turn(GameObject o)
    {
        Matrix4x4 m = new Matrix4x4(o.AxisX.X, o.AxisX.Y, o.AxisX.Z, 0, o.AxisY.X, o.AxisY.Y, o.AxisY.Z, 0,
            o.AxisZ.X, o.AxisZ.Y, o.AxisZ.Z, 0, 0, 0, 0, 1);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(m));
    }

    static void Place(GameObject o, Vector3 p, Quaternion q)
    {
        Vector3 x = Vector3.Transform(Vector3.UnitX, q), y = Vector3.Transform(Vector3.UnitY, q), z = Vector3.Transform(Vector3.UnitZ, q);
        o.X = p.X; o.Y = p.Y; o.Z = p.Z;
        o.AxisX = new Vec(x.X, x.Y, x.Z); o.AxisY = new Vec(y.X, y.Y, y.Z); o.AxisZ = new Vec(z.X, z.Y, z.Z);
    }

    // The beach becomes a height map
    static Shape Ground(GameObject o)
    {
        const int n = 128;
        float[] h = new float[n * n];
        float x0 = o.X - o.SizeX / 2, z0 = o.Z - o.SizeZ / 2;
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
                h[z * n + x] = o.TopAt(x0 + o.SizeX * x / (n - 1), z0 + o.SizeZ * z / (n - 1));
        Vector3 offset = new Vector3(x0, 0, z0), scale = new Vector3(o.SizeX / (n - 1), 1, o.SizeZ / (n - 1));
        return new HeightFieldShapeSettings(h.AsSpan(), offset, scale, (uint)n).Create();
    }

    void Add(GameObject o, bool moves)
    {
        Shape shape;
        Vector3 pos = new Vector3(o.X, o.Y, o.Z);
        Quaternion turn = Turn(o);
        if (o.IsBeach) { shape = Ground(o); pos = Vector3.Zero; turn = Quaternion.Identity; }
        else
        {
            Vector3 half = new Vector3(Math.Max(0.02f, o.SizeX / 2), Math.Max(0.02f, o.SizeY / 2), Math.Max(0.02f, o.SizeZ / 2));
            shape = new BoxShape(half, Math.Min(0.05f, Math.Min(half.X, Math.Min(half.Y, half.Z)) * 0.5f));
        }
        BodyCreationSettings s = new BodyCreationSettings(shape, pos, turn, moves ? MotionType.Dynamic : MotionType.Static, moves ? Moving : Fixed);
        s.Friction = 0.7f;
        Body body = bodies.CreateBody(s);
        Entry e = new Entry();
        e.Id = body.ID; e.Moves = moves; e.Shape = Key(o); e.Pos = pos;
        BodyID id = e.Id;
        bodies.AddBody(id, Activation.Activate);
        if (moves)
        {
            Vector3 v = new Vector3(o.VX, o.VY, o.VZ), w = new Vector3(o.W.X, o.W.Y, o.W.Z);
            bodies.SetLinearAndAngularVelocity(id, v, w);
            e.Vel = v; e.Spin = w;
        }
        map[o] = e;
    }

    static string Key(GameObject o) { return o.SizeX + " " + o.SizeY + " " + o.SizeZ; }

    void Remove(GameObject o)
    {
        BodyID id = map[o].Id;
        bodies.RemoveAndDestroyBody(id);
        map.Remove(o);
    }

    // Brings Jolt up to date with whatever the game changed: new, burned, pushed, held or frozen things
    void Sync(Scene scene)
    {
        HashSet<GameObject> alive = new HashSet<GameObject>(scene.Objects);
        List<GameObject> gone = map.Keys.Where(o => !alive.Contains(o)).ToList();
        foreach (GameObject o in gone) Remove(o);
        if (gone.Count > 0) // wake things that may have been resting on them
            foreach (Entry e in map.Values) if (e.Moves) { BodyID id = e.Id; bodies.ActivateBody(id); }

        foreach (GameObject o in scene.Objects)
        {
            if (o.Material == 5 || o.IsGrass || o.IsCar) continue;
            bool moves = o.Physics && !o.IsBeach;
            Entry e;
            if (map.TryGetValue(o, out e) && (e.Moves != moves || e.Shape != Key(o))) { Remove(o); e = null; }
            if (e == null) { Add(o, moves); continue; }
            if (!moves) continue;
            Vector3 v = new Vector3(o.VX, o.VY, o.VZ), w = new Vector3(o.W.X, o.W.Y, o.W.Z);
            if (v != e.Vel || w != e.Spin)
            {
                BodyID id = e.Id;
                bodies.ActivateBody(id);
                bodies.SetLinearAndAngularVelocity(id, v, w);
                e.Vel = v; e.Spin = w;
            }
        }
    }

    public bool Step(Scene scene, float seconds)
    {
        try
        {
            Sync(scene);
            waiting = Math.Min(waiting + seconds, 0.1f);
            while (waiting >= 1f / 60)
            {
                waiting -= 1f / 60;
                Float(scene, 1f / 60);
                physics.Update(1f / 60, 2, temp, jobs);
            }
            foreach (KeyValuePair<GameObject, Entry> pair in map)
            {
                Entry e = pair.Value;
                if (!e.Moves) continue;
                BodyID id = e.Id;
                GameObject o = pair.Key;
                Place(o, bodies.GetPosition(id), bodies.GetRotation(id));
                e.Vel = bodies.GetLinearVelocity(id); e.Spin = bodies.GetAngularVelocity(id);
                o.VX = e.Vel.X; o.VY = e.Vel.Y; o.VZ = e.Vel.Z;
                o.W = new Vec(e.Spin.X, e.Spin.Y, e.Spin.Z);
                o.Still = 0;
            }
            DrawCar();
            return true;
        }
        catch (Exception ex) { PhysicsCheck.Fail(ex); return false; }
    }

    void Float(Scene scene, float t)
    {
        foreach (GameObject w in scene.Objects)
        {
            if (w.Material != 5) continue;
            foreach (KeyValuePair<GameObject, Entry> pair in map)
                if (pair.Value.Moves) Buoy(w, pair.Value.Id, 1 / Physics.Density(pair.Key), t);
            Buoy(w, car, 0.8f, t);
        }
    }

    void Buoy(GameObject w, BodyID id, float lift, float t)
    {
        Vector3 p = bodies.GetPosition(id);
        if (Math.Abs(p.X - w.X) > w.SizeX / 2 || Math.Abs(p.Z - w.Z) > w.SizeZ / 2) return;
        float top = w.Y + w.SizeY / 2 + Water.Height(p.X, p.Z);
        if (p.Y > top + 2 || !bodies.IsActive(id)) return;
        Vector3 surface = new Vector3(p.X, top, p.Z), up = Vector3.UnitY, flow = Vector3.Zero, gravity = new Vector3(0, -15, 0);
        bodies.ApplyBuoyancyImpulse(id, surface, up, lift, 0.5f, 0.05f, flow, gravity, t);
    }

    // ---- the car ----

    static readonly Vector3[] Mounts = { new Vector3(0.95f, -0.05f, 1.4f), new Vector3(-0.95f, -0.05f, 1.4f),
        new Vector3(0.95f, -0.05f, -1.4f), new Vector3(-0.95f, -0.05f, -1.4f) };

    void MakeCar(Scene scene)
    {
        float x = CarModel.SpawnX, z = CarModel.SpawnZ, y = CarModel.Ground(scene);

        Vector3 half = new Vector3(0.9f, 0.13f, 1.9f), low = new Vector3(0, -0.3f, 0), start = new Vector3(x, y + 1.3f, z);
        Shape shape = new OffsetCenterOfMassShape(low, new BoxShape(half, 0.05f));
        Quaternion turn = Quaternion.Identity;
        BodyCreationSettings s = new BodyCreationSettings(shape, start, turn, MotionType.Dynamic, Moving);
        s.AllowSleeping = false;
        Body body = bodies.CreateBody(s);
        car = body.ID;
        bodies.AddBody(car, Activation.Activate);

        WheelSettings[] wheels = new WheelSettings[4];
        for (int i = 0; i < 4; i++)
        {
            WheelSettingsWV w = new WheelSettingsWV();
            w.Position = Mounts[i];
            w.Radius = 0.45f; w.Width = 0.3f;
            w.SuspensionMinLength = 0.2f; w.SuspensionMaxLength = 0.55f;
            w.MaxSteerAngle = i < 2 ? 0.55f : 0;
            w.MaxHandBrakeTorque = i < 2 ? 0 : 4000;
            wheels[i] = w;
        }
        WheeledVehicleControllerSettings c = new WheeledVehicleControllerSettings();
        c.AddDifferential(2, 3);
        VehicleConstraintSettings v = new VehicleConstraintSettings();
        v.Wheels = wheels;
        v.Controller = c;
        vehicle = new VehicleConstraint(body, v);
        vehicle.SetVehicleCollisionTester(new VehicleCollisionTesterRay(Moving));
        physics.AddConstraint(vehicle);
        object listener = vehicle;
        physics.AddStepListener((IPhysicsStepListener)listener);
        driver = vehicle.GetController<WheeledVehicleController>();

        // one object for the body and one per wheel; the sizes are what the player bumps into
        parts.Add(scene.Add("Car body", 0, 0, 0, 2f, 1f, 4.3f, Color.FromArgb(175, 30, 25)));
        for (int i = 0; i < 4; i++)
            parts.Add(scene.Add("Car wheel " + i, 0, 0, 0, 0.33f, 0.9f, 0.9f, Color.FromArgb(22, 22, 22)));
        DrawCar();
    }

    void DrawCar()
    {
        Vector3 pos = bodies.GetPosition(car);
        Quaternion q = bodies.GetRotation(car);
        Place(parts[0], pos, q);
        for (int i = 0; i < 4; i++)
        {
            Wheel wheel = vehicle.GetWheel(i);
            Vector3 center = pos + Vector3.Transform(Mounts[i] - new Vector3(0, wheel.SuspensionLength, 0), q);
            Quaternion local = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -wheel.SteerAngle)
                * Quaternion.CreateFromAxisAngle(Vector3.UnitX, wheel.RotationAngle);
            Place(parts[1 + i], center, Quaternion.Normalize(q * local));
        }
    }

    public void Drive(Input input)
    {
        float gas = (input.Down(Keys.W) ? 1 : 0) - (input.Down(Keys.S) ? 1 : 0);
        float steer = (input.Down(Keys.D) ? 1 : 0) - (input.Down(Keys.A) ? 1 : 0);
        float hand = input.Down(Keys.Space) ? 1 : 0, brake = 0;
        float speed = Vector3.Dot(bodies.GetLinearVelocity(car), Vector3.Transform(Vector3.UnitZ, bodies.GetRotation(car)));
        if (gas * speed < 0 && Math.Abs(speed) > 1) { brake = 1; gas = 0; } // brake first, then reverse
        bodies.ActivateBody(car);
        driver.SetDriverInput(gas, steer, brake, hand);
        if (input.Down(Keys.R)) // back on its wheels
        {
            Vector3 f = Vector3.Transform(Vector3.UnitZ, bodies.GetRotation(car));
            Vector3 p = bodies.GetPosition(car) + new Vector3(0, 0.05f, 0), none = Vector3.Zero;
            Quaternion flat = Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)Math.Atan2(f.X, f.Z));
            bodies.SetPositionAndRotation(car, p, flat, Activation.Activate);
            bodies.SetLinearAndAngularVelocity(car, none, none);
        }
    }

    public Vector3 CarPosition { get { return bodies.GetPosition(car); } }

    // E: get in when you are close, get out when you are inside
    public void Toggle(Player player, Camera camera)
    {
        Vector3 p = CarPosition;
        if (Driving)
        {
            driver.SetDriverInput(0, 0, 0, 1);
            Vector3 side = p + Vector3.Transform(new Vector3(2.2f, 0.5f, 0), bodies.GetRotation(car));
            player.X = side.X; player.Y = side.Y; player.Z = side.Z;
            Driving = false;
        }
        else if (Vector3.Distance(p, new Vector3(player.X, player.Y + 1, player.Z)) < 5) Driving = true;
    }

    public void Chase(Camera camera)
    {
        Vector3 p = CarPosition, f = Vector3.Transform(Vector3.UnitZ, bodies.GetRotation(car));
        camera.Yaw = (float)(Math.Atan2(f.X, -f.Z) * 180 / Math.PI);
        camera.Pitch = -16;
        float flat = (float)Math.Sqrt(f.X * f.X + f.Z * f.Z) + 0.001f;
        camera.X = p.X - f.X / flat * 8; camera.Y = p.Y + 3.2f; camera.Z = p.Z - f.Z / flat * 8;
    }

    public void Dispose()
    {
        physics.RemoveConstraint(vehicle);
        object system = physics;
        IDisposable d = system as IDisposable;
        if (d != null) d.Dispose();
    }
}
