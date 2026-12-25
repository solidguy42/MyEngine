using System;
using System.Collections.Generic;
using System.Numerics;

// The pump shotgun: the model, the pump, the second hand and the pellets
partial class Rulet
{
    const int Body = 0, Forend = 1, Trigger = 2;
    const float Long = 0.92f;       // length of the gun in metres
    const float PumpTravel = 0.085f; // how far the forend slides back
    const int Pellets = 9;

    bool shotgun, wasSupport;
    float stance; // 0..1: shoulders turned to hold a long gun
    Glb pump;
    Matrix4x4 pumpFit;           // from the file to our gun: barrel to -Z, up to +Y, grip at zero
    Vector3 longBore, forend, triggerPin;
    float rack, rackTime = -1;   // forend pulled back 0..1, and the clock of one stroke
    bool ejected;
    class Shell { public Vector3 At, Speed; public float Turn, Age; public bool Brass; }
    List<Shell> shells = new List<Shell>();

    string GunName { get { return shotgun ? "shotgun" : "revolver"; } }

    static int ShotgunPart(string name)
    {
        if (!name.Contains("_M_Shotgun")) return -1; // the file also has an ammo box
        return name.StartsWith("Forend") ? Forend : name.StartsWith("Trigger.") ? Trigger : Body;
    }

    void LoadShotgun()
    {
        pump = Glb.Merge("models/rulet/psx_shotgun.glb", ShotgunPart);
        Gl.glBindTexture(0x0DE1, pump.Texture); // hard pixels, like the PS1
        Gl.glTexParameteri(0x0DE1, 0x2801, 0x2700); Gl.glTexParameteri(0x0DE1, 0x2800, 0x2600);
        Gl.glBindTexture(0x0DE1, 0);

        int barrel = Array.FindIndex(pump.Names, n => n.StartsWith("Barrel") && n.EndsWith("_M_Shotgun_0"));
        int tube = Array.FindIndex(pump.Names, n => n.StartsWith("Magazine") && n.EndsWith("_M_Shotgun_0"));
        if (barrel < 0 || tube < 0) throw new Exception("psx_shotgun.glb: barrel not found");
        // the barrel is modelled along its own -Z, starting at its node
        Vector3 ahead = Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, pump.Global[barrel]));
        Vector3 up = pump.Global[barrel].Translation - pump.Global[tube].Translation;
        up = Vector3.Normalize(up - ahead * Vector3.Dot(up, ahead));
        Vector3 side = Vector3.Cross(ahead, up);
        Vector3 Turned(Vector3 p) { return new Vector3(Vector3.Dot(p, side), Vector3.Dot(p, up), -Vector3.Dot(p, ahead)); }
        for (int i = 0; i < pump.Pos.Length; i++) { pump.Pos[i] = Turned(pump.Pos[i]); pump.Nor[i] = Turned(pump.Nor[i]); }

        (Vector3 low, Vector3 high) Bounds(Func<int, bool> pick)
        {
            Vector3 low = new Vector3(float.MaxValue), high = new Vector3(float.MinValue);
            for (int i = 0; i < pump.Pos.Length; i++)
                if (pick(i)) { low = Vector3.Min(low, pump.Pos[i]); high = Vector3.Max(high, pump.Pos[i]); }
            return (low, high);
        }
        var all = Bounds(i => true);
        float size = Long / (all.high.Z - all.low.Z);
        var finger = Bounds(i => pump.Part[i] == Trigger);
        // the hand goes round the neck of the stock, just behind the trigger
        Vector3 grip = (finger.low + finger.high) / 2 + new Vector3(0, 0.01f, 0.055f) / size;
        pumpFit = Matrix4x4.CreateTranslation(-grip) * Matrix4x4.CreateScale(size);
        for (int i = 0; i < pump.Pos.Length; i++) pump.Pos[i] = Vector3.Transform(pump.Pos[i], pumpFit);

        var slide = Bounds(i => pump.Part[i] == Forend);
        forend = (slide.low + slide.high) / 2 + new Vector3(0, 0, 0.055f); // the hand takes the rear half
        float tip = Bounds(i => true).low.Z;
        var mouth = Bounds(i => pump.Pos[i].Z < tip + 0.01f);
        longBore = (mouth.low + mouth.high) / 2;
        longBore.Z = tip;
        var pin = Bounds(i => pump.Part[i] == Trigger);
        triggerPin = new Vector3(0, pin.high.Y, (pin.low.Z + pin.high.Z) / 2);
        bot.MuzzleAt = longBore; bot.ForendAt = forend;
    }

    // one stroke of the pump: a short wait for the kick, back, forward
    void Rack(bool shellOut) { if (rackTime < 0) { rackTime = 0; ejected = !shellOut; } }

    void StepPump(float dt)
    {
        if (rackTime >= 0)
        {
            float before = rackTime;
            rackTime += dt;
            const float wait = 0.22f, stroke = 0.36f;
            if (before < wait && rackTime >= wait) RuletSound.Play("pump", 0.9f);
            float p = (rackTime - wait) / stroke;
            rack = p <= 0 || p >= 1 ? 0 : MathF.Sin(p * MathF.PI);
            if (!ejected && p >= 0.45f)
            {
                ejected = true;
                Matrix4x4 rot = held ? HeldRot : Net && foeHolds ? foeGunRot : !Net && bot.Holds ? Upright(bot.GunRot) : Matrix4x4.CreateRotationZ(MathF.PI / 2);
                shells.Add(new Shell { At = gunAt + Vector3.TransformNormal(new Vector3(0.035f, 0.04f, -0.09f), rot),
                    Speed = Vector3.TransformNormal(new Vector3(1.1f, 0.7f, 0.25f), rot) });
                if (shells.Count > 30) shells.RemoveAt(0);
            }
            if (p >= 1) rackTime = -1;
        }
        if (!shotgun) rack = 0;
        foreach (Shell s in shells)
        {
            s.Age += dt;
            if (s.Speed == Vector3.Zero) continue;
            s.Speed.Y -= 9.8f * dt;
            s.At += s.Speed * dt;
            s.Turn += dt * 900;
            float ground = Math.Abs(s.At.X) < 0.8f && s.At.Z > -0.64f && s.At.Z < 0.48f && s.At.Y > 0.7f ? 0.762f : 0.012f;
            if (s.At.Y > ground || s.Speed.Y > 0) continue;
            s.At.Y = ground;
            if (s.Speed.Y < -0.7f) s.Speed = new Vector3(s.Speed.X * 0.5f, -s.Speed.Y * 0.3f, s.Speed.Z * 0.5f);
            else { s.Speed = Vector3.Zero; RuletSound.Play("casing", 0.4f); }
        }
    }

    void DrawShells()
    {
        foreach (Shell s in shells)
        {
            Gl.glPushMatrix();
            Gl.glTranslatef(s.At.X, s.At.Y, s.At.Z);
            Gl.glRotatef(s.Turn, 0, 1, 0);
            if (s.Brass) Box(0, 0, 0, 0.012f, 0.012f, 0.032f, 0.78f, 0.58f, 0.2f); // a revolver case
            else
            {
                Box(0, 0, 0, 0.022f, 0.022f, 0.045f, 0.6f, 0.07f, 0.05f);
                Box(0, 0, 0.028f, 0.024f, 0.024f, 0.012f, 0.78f, 0.58f, 0.2f);
            }
            Gl.glPopMatrix();
        }
    }

    // the second hand closes round the forend while the shotgun is held
    void Support(float dt)
    {
        Arm other = gunHand == right ? left : right;
        bool now = shotgun && held && !dead && !reloading;
        if (now)
            for (int i = 0; i < 5; i++) other.Curl[i] += Math.Clamp((i == 4 ? 0.3f : 0.6f) - other.Curl[i], -dt * 6, dt * 6);
        else if (wasSupport && !dead) Array.Clear(other.Curl, 0, 5);
        wasSupport = now;
        stance += Math.Clamp((now ? 1 : 0) - stance, -dt * 4, dt * 4);
    }

    // palm up under the forend, fingers running across and forward (side: the gun hand, 1 = right)
    static Matrix4x4 SupportRot(float side)
    {
        Vector3 fingers = Vector3.Normalize(new Vector3(side * 0.75f, 0.2f, -0.63f));
        Vector3 back = -fingers; // the hand's +Z
        Vector3 palmUp = new Vector3(-side * 0.25f, -1, 0); // the hand's +Y, the back of the hand is down
        Vector3 y = Vector3.Normalize(palmUp - back * Vector3.Dot(palmUp, back));
        Vector3 x = Vector3.Cross(y, back);
        return new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, back.X, back.Y, back.Z, 0, 0, 0, 0, 1);
    }

    void DrawShotgun()
    {
        Matrix4x4 rot = held ? HeldRot
            : Net && foeHolds ? foeGunRot
            : !Net && bot.Holds ? Upright(bot.GunRot)
            : Matrix4x4.CreateRotationZ(MathF.PI / 2); // lying on its side
        Matrix4x4 where = rot * Matrix4x4.CreateTranslation(gunAt);
        float slide = Net && foeHolds && !held ? foeRack : rack;
        float squeeze = Net && foeHolds && !held ? foePull : pull;
        Matrix4x4 back = Matrix4x4.CreateTranslation(0, 0, slide * PumpTravel) * where;
        Matrix4x4 finger = Matrix4x4.CreateTranslation(-triggerPin) * Matrix4x4.CreateRotationX(-0.3f * squeeze)
            * Matrix4x4.CreateTranslation(triggerPin) * where;
        var pos = new Vector3[pump.Pos.Length];
        var nor = new Vector3[pump.Pos.Length];
        for (int i = 0; i < pos.Length; i++)
        {
            Matrix4x4 m = pump.Part[i] == Forend ? back : pump.Part[i] == Trigger ? finger : where;
            pos[i] = Vector3.Transform(pump.Pos[i], m);
            nor[i] = Vector3.TransformNormal(pump.Nor[i], m);
        }
        Gl.glColor3f(1, 1, 1);
        Mesh(pump, pos, nor, null);
    }

    Vector3 Spread(Vector3 way)
    {
        Vector3 R() { return new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f); }
        return Vector3.Normalize(way + R() * 0.075f);
    }

    void TrimHoles() { while (holes.Count > 90) holes.RemoveAt(0); }

    // one pull of the trigger: a bullet, or a cloud of pellets
    void Blast(Vector3 from, Vector3 way)
    {
        if (!shotgun) { Fly(from, way); return; }
        if (range)
        {
            int before = hits, fired = shots;
            for (int i = 0; i < Pellets; i++) Fly(from, i == 0 ? way : Spread(way));
            shots = fired + 1; hits = before + (hits > before ? 1 : 0);
        }
        else
        {
            // one wound for the whole load: a deadly pellet wins over a grazing one
            float best = float.MaxValue; bool deadly = false; Vector3 hitWay = way;
            for (int i = 0; i < Pellets; i++)
            {
                Vector3 one = i == 0 ? way : Spread(way);
                float far = Obstacle(from, one, out bool table);
                if (bot.Ray(from, one, out float d, out bool lethal) && d < far)
                {
                    if (lethal && !deadly || lethal == deadly && d < best) { best = d; deadly = lethal; hitWay = one; }
                }
                else holes.Add((from + one * (far - 0.004f), table));
            }
            if (best < float.MaxValue)
            {
                Vector3 hit = from + hitWay * best;
                if (deadly) Kill(hitWay, hit, hit.Y > 1.15f);
                else { bot.Wound(hit, 0.08f); blood.Burst(hit, hitWay, false); RuletSound.Play("splat"); line.Say("Flesh wound. The bot is still breathing.", 3); }
            }
        }
        TrimHoles();
        tracer = 0; // pellets leave no single line
    }
}
