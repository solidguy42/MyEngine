using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Numerics;
using System.Text.Json;
using System.Windows.Forms;

// A .glb file: one mesh, optional skeleton, first material texture
class Glb
{
    JsonElement json;
    byte[] bin;
    public Vector3[] Pos, Nor;
    public Vector2[] Uv;
    public int[] Index, Joints;
    public float[] Weights;
    public int[] Skin, Parent;
    public string[] Names;
    public Matrix4x4[] Global, InverseBind;
    public uint Texture;
    public int[] Part; // only for merged models: which piece each point belongs to
    Glb() { }

    // every mesh that partOf gives a number (not -1), welded into one with its own place applied
    public static Glb Merge(string file, Func<string, int> partOf)
    {
        var g = new Glb();
        g.Open(file);
        var pos = new List<Vector3>(); var nor = new List<Vector3>(); var uv = new List<Vector2>();
        var index = new List<int>(); var part = new List<int>();
        JsonElement nodes = g.json.GetProperty("nodes");
        int material = -1;
        for (int n = 0; n < g.Names.Length; n++)
        {
            if (!nodes[n].TryGetProperty("mesh", out var mesh)) continue;
            int which = partOf(g.Names[n]);
            if (which < 0) continue;
            var prim = g.json.GetProperty("meshes")[mesh.GetInt32()].GetProperty("primitives")[0];
            var at = prim.GetProperty("attributes");
            Vector3[] p = V3(g.Read(at.GetProperty("POSITION").GetInt32())), m = V3(g.Read(at.GetProperty("NORMAL").GetInt32()));
            float[] t = g.Read(at.GetProperty("TEXCOORD_0").GetInt32());
            int first = pos.Count;
            foreach (float i in g.Read(prim.GetProperty("indices").GetInt32())) index.Add(first + (int)i);
            for (int i = 0; i < p.Length; i++)
            {
                pos.Add(Vector3.Transform(p[i], g.Global[n]));
                nor.Add(Vector3.Normalize(Vector3.TransformNormal(m[i], g.Global[n])));
                uv.Add(new Vector2(t[i * 2], 1 - t[i * 2 + 1]));
                part.Add(which);
            }
            material = prim.GetProperty("material").GetInt32();
        }
        if (material < 0) throw new Exception("No usable mesh in " + file);
        g.Pos = pos.ToArray(); g.Nor = nor.ToArray(); g.Uv = uv.ToArray(); g.Index = index.ToArray(); g.Part = part.ToArray();
        g.LoadTexture(material);
        return g;
    }

    void Open(string file)
    {
        byte[] b = File.ReadAllBytes(file);
        int len = BitConverter.ToInt32(b, 12);
        json = JsonDocument.Parse(new ReadOnlyMemory<byte>(b, 20, len)).RootElement;
        bin = b.AsSpan(28 + len).ToArray();

        JsonElement nodes = json.GetProperty("nodes");
        int n = nodes.GetArrayLength();
        Parent = new int[n]; Names = new string[n]; Global = new Matrix4x4[n];
        Array.Fill(Parent, -1);
        for (int i = 0; i < n; i++)
        {
            Names[i] = nodes[i].TryGetProperty("name", out var name) ? name.GetString() : "";
            if (nodes[i].TryGetProperty("children", out var kids))
                foreach (var k in kids.EnumerateArray()) Parent[k.GetInt32()] = i;
        }
        int meshNode = 0;
        for (int i = 0; i < n; i++)
        {
            Global[i] = World(nodes, i);
        }
    }

    public Glb(string file)
    {
        Open(file);
        JsonElement nodes = json.GetProperty("nodes");
        int meshNode = 0;
        for (int i = 0; i < Names.Length; i++)
            if (nodes[i].TryGetProperty("mesh", out _)) meshNode = i;

        var prim = json.GetProperty("meshes")[0].GetProperty("primitives")[0];
        var at = prim.GetProperty("attributes");
        Pos = V3(Read(at.GetProperty("POSITION").GetInt32()));
        Nor = V3(Read(at.GetProperty("NORMAL").GetInt32()));
        float[] uv = Read(at.GetProperty("TEXCOORD_0").GetInt32());
        Uv = new Vector2[uv.Length / 2];
        for (int i = 0; i < Uv.Length; i++) Uv[i] = new Vector2(uv[i * 2], 1 - uv[i * 2 + 1]);
        Index = Array.ConvertAll(Read(prim.GetProperty("indices").GetInt32()), x => (int)x);

        if (json.TryGetProperty("skins", out var skins))
        {
            var s = skins[0];
            var list = s.GetProperty("joints");
            Skin = new int[list.GetArrayLength()];
            for (int i = 0; i < Skin.Length; i++) Skin[i] = list[i].GetInt32();
            float[] m = Read(s.GetProperty("inverseBindMatrices").GetInt32());
            InverseBind = new Matrix4x4[Skin.Length];
            for (int i = 0; i < Skin.Length; i++) InverseBind[i] = Mat(m, i * 16);
            Joints = Array.ConvertAll(Read(at.GetProperty("JOINTS_0").GetInt32()), x => (int)x);
            Weights = Read(at.GetProperty("WEIGHTS_0").GetInt32());
        }
        else // no skeleton: move the points to where the node puts them
            for (int i = 0; i < Pos.Length; i++)
            {
                Pos[i] = Vector3.Transform(Pos[i], Global[meshNode]);
                Nor[i] = Vector3.Normalize(Vector3.TransformNormal(Nor[i], Global[meshNode]));
            }

        LoadTexture(0);
    }

    void LoadTexture(int material)
    {
        int tex = json.GetProperty("materials")[material].GetProperty("pbrMetallicRoughness").GetProperty("baseColorTexture").GetProperty("index").GetInt32();
        int image = json.GetProperty("textures")[tex].GetProperty("source").GetInt32();
        var view = json.GetProperty("bufferViews")[json.GetProperty("images")[image].GetProperty("bufferView").GetInt32()];
        string temp = Path.GetTempFileName();
        File.WriteAllBytes(temp, bin.AsSpan(Int(view, "byteOffset"), Int(view, "byteLength")).ToArray());
        Texture = Textures.Single(temp);
        File.Delete(temp);
    }

    static int Int(JsonElement e, string name) { return e.TryGetProperty(name, out var v) ? v.GetInt32() : 0; }

    static Matrix4x4 Mat(float[] m, int o)
    {
        return new Matrix4x4(m[o], m[o + 1], m[o + 2], m[o + 3], m[o + 4], m[o + 5], m[o + 6], m[o + 7],
            m[o + 8], m[o + 9], m[o + 10], m[o + 11], m[o + 12], m[o + 13], m[o + 14], m[o + 15]);
    }

    static float[] Floats(JsonElement e, string name, float[] other)
    {
        if (!e.TryGetProperty(name, out var v)) return other;
        var r = new float[v.GetArrayLength()];
        for (int i = 0; i < r.Length; i++) r[i] = v[i].GetSingle();
        return r;
    }

    Matrix4x4 World(JsonElement nodes, int i)
    {
        var e = nodes[i];
        float[] m = Floats(e, "matrix", null);
        float[] s = Floats(e, "scale", new float[] { 1, 1, 1 });
        float[] r = Floats(e, "rotation", new float[] { 0, 0, 0, 1 });
        float[] t = Floats(e, "translation", new float[] { 0, 0, 0 });
        Matrix4x4 local = m != null ? Mat(m, 0) : Matrix4x4.CreateScale(s[0], s[1], s[2])
            * Matrix4x4.CreateFromQuaternion(new Quaternion(r[0], r[1], r[2], r[3])) * Matrix4x4.CreateTranslation(t[0], t[1], t[2]);
        return Parent[i] < 0 ? local : local * World(nodes, Parent[i]);
    }

    float[] Read(int accessor)
    {
        var a = json.GetProperty("accessors")[accessor];
        var v = json.GetProperty("bufferViews")[a.GetProperty("bufferView").GetInt32()];
        int type = a.GetProperty("componentType").GetInt32();
        string kind = a.GetProperty("type").GetString();
        int parts = kind == "SCALAR" ? 1 : kind == "VEC2" ? 2 : kind == "VEC3" ? 3 : kind == "VEC4" ? 4 : 16;
        int size = type == 5126 || type == 5125 ? 4 : type == 5123 ? 2 : 1;
        int stride = Int(v, "byteStride"); if (stride == 0) stride = size * parts;
        int start = Int(v, "byteOffset") + Int(a, "byteOffset"), count = a.GetProperty("count").GetInt32();
        var r = new float[count * parts];
        for (int i = 0; i < count; i++)
            for (int p = 0; p < parts; p++)
            {
                int o = start + i * stride + p * size;
                r[i * parts + p] = type == 5126 ? BitConverter.ToSingle(bin, o) : type == 5125 ? BitConverter.ToUInt32(bin, o)
                    : type == 5123 ? BitConverter.ToUInt16(bin, o) : bin[o];
            }
        return r;
    }

    static Vector3[] V3(float[] f)
    {
        var r = new Vector3[f.Length / 3];
        for (int i = 0; i < r.Length; i++) r[i] = new Vector3(f[i * 3], f[i * 3 + 1], f[i * 3 + 2]);
        return r;
    }
}

// The hand swings on a damped spring; the elbow is worked out from shoulder and hand
class Arm
{
    public string Side;
    public Vector3 Shoulder, Elbow, Wrist, Speed;
    public Vector3 UpperFace = -Vector3.UnitY, LowerFace = -Vector3.UnitY;
    public Matrix4x4 HandRot = Matrix4x4.Identity;
    public float[] Curl = new float[5];
    public float Upper, Lower, Roll, Bend;
    public Vector3 Reach;

    public void Move(float dt, Vector3 shoulder, Vector3 target, Vector3 pole, bool limp, float damping)
    {
        Shoulder = shoulder;
        if (limp) Speed += (new Vector3(0, -9.8f, 0) - Speed * 2) * dt;
        else Speed += ((target - Wrist) * 130 - Speed * 2 * MathF.Sqrt(130) * damping) * dt;
        Wrist += Speed * dt;
        if (Wrist.X > -0.8f && Wrist.X < 0.8f && Wrist.Z > -0.64f && Wrist.Z < 0.48f && Wrist.Y < 0.79f) { Wrist.Y = 0.79f; Speed.Y = 0; }

        Vector3 d = Wrist - Shoulder;
        float length = Math.Max(d.Length(), 0.001f);
        Vector3 u = d / length;
        float reach = Math.Clamp(length, Math.Abs(Upper - Lower) + 0.03f, Upper + Lower - 0.01f);
        Wrist = Shoulder + u * reach;
        float x = (Upper * Upper - Lower * Lower + reach * reach) / (2 * reach);
        float h = MathF.Sqrt(Math.Max(Upper * Upper - x * x, 0));
        Vector3 bend = pole - Shoulder;
        bend -= u * Vector3.Dot(bend, u);
        Elbow = Shoulder + u * x + Vector3.Normalize(bend + new Vector3(0, -0.001f, 0)) * h;

        UpperFace = Keep(UpperFace, -Vector3.UnitY, Elbow - Shoulder, dt * 3);
        LowerFace = Keep(LowerFace, Vector3.TransformNormal(-Vector3.UnitY, HandRot), Wrist - Elbow, dt * 12);
    }

    // turns the old twist a little towards the wanted one, never flipping suddenly
    static Vector3 Keep(Vector3 old, Vector3 want, Vector3 along, float step)
    {
        Vector3 a = Vector3.Normalize(along);
        Vector3 v = old + want * step;
        v -= a * Vector3.Dot(v, a);
        return v.LengthSquared() < 0.0001f ? Vector3.Normalize(Vector3.Cross(a, Vector3.UnitX)) : Vector3.Normalize(v);
    }
}

// The opponent: poses were prepared from the Mixamo files (bot.bin)
class Bot
{
    int[] tri, part;
    Vector3[][] pos, nor; // 0-11 idle, 12 reach, 13 temple, 14 dead
    Vector3[] wrist = new Vector3[2];
    Quaternion[] turn = new Quaternion[2];
    float clock, t = -1, wait, deadFor = -1, spinFor;
    bool fired;
    public bool AtPlayer;
    List<(Vector3 at, float size)> wounds = new List<(Vector3, float)>(); // on the resting mesh

    // tears a hole where the bullet met the body
    public void Wound(Vector3 hit, float size)
    {
        if (!Blood.On) return;
        Vector3[] rest = pos[13];
        int near = 0;
        for (int i = 1; i < rest.Length; i++)
            if (Vector3.DistanceSquared(rest[i], hit) < Vector3.DistanceSquared(rest[near], hit)) near = i;
        wounds.Add((rest[near], size));
        if (wounds.Count > 6) wounds.RemoveAt(0);
        shown = (-1, -1, -1); dirty = true;
    }
    public bool Long; // a shotgun: held in front with both hands
    public Vector3 MuzzleAt, ForendAt; // on the long gun, measured from its grip
    Vector3[] posed = new Vector3[16];
    Vector3 elbowAim, wristAim, aimWay = Vector3.UnitZ;
    int shoulderJoint = 4;
    Vector3 gunFrom;
    uint list;
    int[][] bone = new int[2][];
    int[] seg;
    float[] weight;
    Vector3[] joint = new Vector3[16], p = new Vector3[16], old = new Vector3[16], side = new Vector3[11];
    Matrix4x4[] restFrame = new Matrix4x4[11], move = new Matrix4x4[11];
    float time;
    bool dirty;
    // each body part: from joint, to joint
    static readonly int[,] Part = { {0,1}, {1,2}, {2,3}, {4,5}, {5,6}, {7,8}, {8,9}, {10,11}, {11,12}, {13,14}, {14,15} };
    // pairs that keep their distance: the bones, plus braces for chest and hips
    static readonly int[,] Link = { {0,1},{1,2},{2,3},{4,5},{5,6},{7,8},{8,9},{10,11},{11,12},{13,14},{14,15},
        {4,7},{4,1},{7,1},{4,2},{7,2},{4,0},{7,0},{10,0},{13,0},{10,13},{10,1},{13,1},{3,1} };
    float[] length;
    public Vector3 Head { get { return Dead ? (p[2] + p[3]) / 2 : (joint[2] + joint[3]) / 2; } }
    (int, int, int) shown = (-1, -1, -1);

    public bool Busy { get { return t >= 0; } }
    public bool Dead { get { return deadFor >= 0; } }
    public bool Holds { get { return t >= 1 && t < Start + 2.4f + wait && !Dead; } }
    public bool Spinning { get { return !Dead && t >= 1 && t < 1 + spinFor; } }
    float Start { get { return 1 + spinFor; } }

    public Bot(string file)
    {
        using var r = new BinaryReader(File.OpenRead(file));
        int points = r.ReadInt32(), corners = r.ReadInt32(), frames = r.ReadInt32();
        Vector3 V() { return new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); }
        tri = new int[corners]; part = new int[points];
        for (int i = 0; i < corners; i++) tri[i] = r.ReadInt32();
        for (int i = 0; i < points; i++) part[i] = r.ReadInt32();
        pos = new Vector3[frames][]; nor = new Vector3[frames][];
        for (int f = 0; f < frames; f++)
        {
            pos[f] = new Vector3[points]; nor[f] = new Vector3[points];
            for (int i = 0; i < points; i++) pos[f][i] = V();
            for (int i = 0; i < points; i++) nor[f][i] = V();
        }
        for (int h = 0; h < 2; h++)
        {
            wrist[h] = V();
            Vector3 x = V(), y = V(), z = V();
            turn[h] = Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1));
        }
        seg = new int[points * 4]; weight = new float[points * 4];
        for (int i = 0; i < seg.Length; i++) seg[i] = r.ReadInt32();
        for (int i = 0; i < seg.Length; i++) weight[i] = r.ReadSingle();
        for (int i = 0; i < 16; i++) joint[i] = V();
        length = new float[Link.GetLength(0)];
        for (int i = 0; i < length.Length; i++) length[i] = Vector3.Distance(joint[Link[i, 0]], joint[Link[i, 1]]);
    }

    public void Begin(float hesitate, bool spin, bool atPlayer)
    {
        t = 0; wait = hesitate; fired = false; spinFor = spin ? 1.3f : 0; AtPlayer = atPlayer;
        Aim(Rulet.Eye);
    }

    // where the gun arm goes when it points at the player
    void Aim(Vector3 at)
    {
        shoulderJoint = Vector3.Distance(joint[6], wrist[1]) < Vector3.Distance(joint[9], wrist[1]) ? 4 : 7;
        int s = shoulderJoint;
        float upper = Vector3.Distance(joint[s], joint[s + 1]), lower = Vector3.Distance(joint[s + 1], joint[s + 2]);
        Vector3 way = Vector3.Normalize(at - joint[s]);
        elbowAim = joint[s] + Vector3.Normalize(way - Vector3.UnitY * 0.25f) * upper;
        aimWay = Vector3.Normalize(at - elbowAim);
        wristAim = elbowAim + aimWay * lower;
    }

    public void Die(Vector3 way, Vector3 hit)
    {
        bool armUp = Holds, longUp = Long && t >= 1 && t < Start + 2.4f + wait;
        deadFor = 0; t = -1; time = 0;
        Array.Copy(longUp ? posed : joint, p, 16);
        if (!armUp && !longUp) // the arm was resting, not at the temple: start it like the other one
        {
            int gunArm = Vector3.Distance(joint[6], wrist[1]) < Vector3.Distance(joint[9], wrist[1]) ? 4 : 7, rest = 11 - gunArm;
            float middle = (joint[gunArm].X + joint[rest].X) / 2;
            for (int i = 1; i <= 2; i++) p[gunArm + i] = new Vector3(2 * middle - joint[rest + i].X, joint[rest + i].Y, joint[rest + i].Z);
        }
        Array.Copy(p, old, 16);
        for (int s = 0; s < 11; s++)
        {
            side[s] = Side(s, joint, Vector3.UnitZ);
            restFrame[s] = Rulet.Frame(joint[Part[s, 1]] - joint[Part[s, 0]], side[s]);
        }
        // the joints near the bullet are thrown the way it was going
        const float dt = 1 / 120f;
        for (int i = 0; i < 16; i++)
        {
            float near = Math.Max(0, 1 - Vector3.Distance(joint[i], hit) / 0.55f);
            old[i] -= (way * 3.6f + Vector3.UnitY * 0.4f) * near * near * dt;
        }
    }

    // does a bullet touch the body? head, chest, arms and legs each have their own thickness
    public bool Ray(Vector3 from, Vector3 way, out float distance, out bool lethal)
    {
        distance = float.MaxValue; lethal = false;
        if (Dead) return false;
        void Ball(Vector3 c, float r, bool kills, ref float best, ref bool deadly)
        {
            float along = Vector3.Dot(c - from, way);
            if (along <= 0) return;
            float off = (from + way * along - c).LengthSquared();
            if (off > r * r) return;
            float d = along - MathF.Sqrt(r * r - off);
            if (d < best) { best = d; deadly = kills; }
        }
        float nearest = float.MaxValue; bool fatal = false;
        Ball(Vector3.Lerp(joint[2], joint[3], 0.6f), 0.125f, true, ref nearest, ref fatal);
        for (int s = 0; s < 11; s++)
        {
            bool body = s < 3;
            for (int k = 0; k <= 6; k++)
                Ball(Vector3.Lerp(joint[Part[s, 0]], joint[Part[s, 1]], k / 6f), body ? (s == 2 ? 0.08f : 0.16f) : s < 7 ? 0.055f : 0.08f, body, ref nearest, ref fatal);
        }
        distance = nearest; lethal = fatal;
        return nearest < float.MaxValue;
    }

    static Vector3 Side(int s, Vector3[] j, Vector3 before)
    {
        if (s == 1 || s == 2) return j[4] - j[7];
        if (s == 0) return j[10] - j[13];
        Vector3 along = Vector3.Normalize(j[Part[s, 1]] - j[Part[s, 0]]);
        Vector3 v = before - along * Vector3.Dot(before, along);
        return v.LengthSquared() < 0.001f ? Vector3.Cross(along, Vector3.UnitX) : Vector3.Normalize(v);
    }

    void Ragdoll(float dt)
    {
        for (int i = 0; i < 16; i++)
        {
            Vector3 v = (p[i] - old[i]) * 0.99f;
            old[i] = p[i];
            p[i] += v + new Vector3(0, -9.8f * dt * dt, 0);
        }
        for (int n = 0; n < 8; n++)
        {
            for (int i = 0; i < length.Length; i++)
            {
                int a = Link[i, 0], b = Link[i, 1];
                Vector3 d = p[b] - p[a];
                float now = d.Length();
                if (now < 0.0001f) continue;
                Vector3 fix = d * ((now - length[i]) / now) * (i == length.Length - 1 ? 0.03f : 0.5f);
                p[a] += fix; p[b] -= fix;
            }
            p[0] = Vector3.Lerp(p[0], joint[0], 0.3f); // stays on the chair
            for (int i = 0; i < 16; i++)
            {
                float floor = 0.05f;
                bool chair = Math.Abs(p[i].X) < 0.23f && p[i].Z > -1.13f && p[i].Z < -0.73f;
                if (chair && old[i].Y > 0.45f) floor = 0.49f;
                if (Math.Abs(p[i].X) < 0.8f && p[i].Z > -0.64f && p[i].Z < 0.48f && old[i].Y > 0.73f) floor = 0.8f;
                if (p[i].Y < floor) { p[i].Y = floor; old[i] = Vector3.Lerp(old[i], p[i], 0.2f); }
            }
        }
    }
    public void Reset() { wounds.Clear(); t = -1; deadFor = -1; shown = (-1, -1, -1); }

    // returns true at the moment the bot pulls the trigger
    public bool Update(float seconds)
    {
        clock += seconds;
        if (Dead)
        {
            deadFor += seconds;
            if (deadFor < 6)
            {
                for (time += seconds; time > 1 / 120f; time -= 1 / 120f) Ragdoll(1 / 120f);
                dirty = true;
            }
        }
        if (t < 0) return false;
        t += seconds;
        if (!fired && t >= Start + 1 + wait) { fired = true; return true; }
        if (t >= Start + 3.4f + wait) t = -1;
        return false;
    }

    static float Ease(float v) { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }
    float Raised { get { float down = Start + 1.4f + wait; return t < down ? Ease(t - Start) : 1 - Ease(t - down); } }

    // where the long gun is when fully raised
    void LongPose(out Vector3 grip, out Matrix4x4 upright)
    {
        if (AtPlayer)
        {
            grip = joint[1] + new Vector3(-0.1f, 0.06f, 0.24f);
            upright = Rulet.Look(Vector3.Normalize(Rulet.Eye - grip));
        }
        else // muzzle under its own chin
        {
            upright = Rulet.Look(Vector3.Normalize(new Vector3(0.12f, 0.72f, -0.68f)));
            grip = (joint[2] + joint[3]) / 2 + new Vector3(0, -0.11f, 0.09f) - Vector3.TransformNormal(MuzzleAt, upright);
        }
    }

    public Matrix4x4 GunRot
    {
        get
        {
            if (Long)
            {
                LongPose(out _, out Matrix4x4 upright);
                var aim = Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateRotationZ(-MathF.PI / 2) * upright);
                return Matrix4x4.CreateFromQuaternion(Quaternion.Slerp(turn[0], aim, Raised));
            }
            var up = AtPlayer ? Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateRotationZ(-MathF.PI / 2) * Rulet.Look(aimWay)) : turn[1];
            return Matrix4x4.CreateFromQuaternion(Quaternion.Slerp(turn[0], up, Raised));
        }
    }
    public Vector3 GunAt(Vector3 grip)
    {
        if (Long)
        {
            LongPose(out Vector3 to, out _);
            return Vector3.Lerp(wrist[0] + Vector3.TransformNormal(grip, GunRot), to, Raised);
        }
        if (AtPlayer) return Vector3.Lerp(wrist[0], wristAim, Raised) + Vector3.TransformNormal(grip, GunRot);
        return Vector3.Lerp(wrist[0], wrist[1], Raised) + Vector3.TransformNormal(grip, GunRot);
    }

    // turns the two bones of the gun arm from the temple pose into the aiming pose
    void Point(out Vector3[] at, out Vector3[] up)
    {
        int s = shoulderJoint, first = s == 4 ? 3 : 5;
        Matrix4x4 upper = Bend(joint[s], joint[s + 1], joint[s], elbowAim);
        Matrix4x4 lower = Bend(joint[s + 1], joint[s + 2], elbowAim, wristAim);
        at = new Vector3[pos[13].Length]; up = new Vector3[at.Length];
        for (int v = 0; v < at.Length; v++)
            for (int k = 0; k < 4; k++)
            {
                float w = weight[v * 4 + k];
                if (w == 0) continue;
                int g = seg[v * 4 + k];
                Matrix4x4 m = g == first ? upper : g == first + 1 ? lower : Matrix4x4.Identity;
                at[v] += Vector3.Transform(pos[13][v], m) * w;
                up[v] += Vector3.TransformNormal(nor[13][v], m) * w;
            }
    }

    // both arms bent so the hands reach the long gun
    void Hold(Vector3 gripOffset, out Vector3[] at, out Vector3[] up)
    {
        Matrix4x4 rot = GunRot, gun = Matrix4x4.CreateRotationZ(MathF.PI / 2) * rot;
        Vector3 grip = GunAt(gripOffset);
        int gunArm = Vector3.Distance(joint[6], wrist[1]) < Vector3.Distance(joint[9], wrist[1]) ? 4 : 7;
        var move = new Matrix4x4[11];
        for (int i = 0; i < 11; i++) move[i] = Matrix4x4.Identity;
        Array.Copy(joint, posed, 16);
        foreach (int s in new[] { 4, 7 })
        {
            Vector3 target = s == gunArm ? grip - Vector3.TransformNormal(gripOffset, rot)
                : Vector3.Lerp(joint[s + 2], grip + Vector3.TransformNormal(ForendAt + new Vector3(0, -0.04f, 0.03f), gun), Raised);
            float upper = Vector3.Distance(joint[s], joint[s + 1]), lower = Vector3.Distance(joint[s + 1], joint[s + 2]);
            // the target is where the palm goes; the wrist stays a hand's length short of it
            target -= Vector3.Normalize(target - joint[s]) * 0.07f * Raised;
            Vector3 d = target - joint[s];
            float reach = Math.Clamp(d.Length(), Math.Abs(upper - lower) + 0.02f, upper + lower - 0.005f);
            Vector3 u = Vector3.Normalize(d);
            float x = (upper * upper - lower * lower + reach * reach) / (2 * reach);
            Vector3 pole = new Vector3(joint[s].X * 2.5f, -1, -0.2f);
            pole -= u * Vector3.Dot(pole, u);
            Vector3 elbow = joint[s] + u * x + Vector3.Normalize(pole) * MathF.Sqrt(Math.Max(upper * upper - x * x, 0));
            Vector3 hand = joint[s] + u * reach;
            int first = s == 4 ? 3 : 5;
            move[first] = Bend(joint[s], joint[s + 1], joint[s], elbow);
            move[first + 1] = Bend(joint[s + 1], joint[s + 2], elbow, hand);
            posed[s + 1] = elbow; posed[s + 2] = hand;
        }
        at = new Vector3[pos[13].Length]; up = new Vector3[at.Length];
        for (int v = 0; v < at.Length; v++)
            for (int k = 0; k < 4; k++)
            {
                float w = weight[v * 4 + k];
                if (w == 0) continue;
                Matrix4x4 m = move[seg[v * 4 + k]];
                at[v] += Vector3.Transform(pos[13][v], m) * w;
                up[v] += Vector3.TransformNormal(nor[13][v], m) * w;
            }
    }

    // turns a bone lying from a to b into one lying from a2 towards b2
    static Matrix4x4 Bend(Vector3 a, Vector3 b, Vector3 a2, Vector3 b2)
    {
        Vector3 x = Vector3.Normalize(b - a), y = Vector3.Normalize(b2 - a2);
        Vector3 axis = Vector3.Cross(x, y);
        Quaternion q = axis.LengthSquared() < 1e-6f ? Quaternion.Identity
            : Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Acos(Math.Clamp(Vector3.Dot(x, y), -1, 1)));
        return Matrix4x4.CreateTranslation(-a) * Matrix4x4.CreateFromQuaternion(q) * Matrix4x4.CreateTranslation(a2);
    }

    public void Draw()
    {
        float idle = clock * 12 / 4.3f;
        int a = (int)idle % 12, b = (a + 1) % 12;
        float mix = idle % 1;
        if (Dead) { a = b = 13; mix = 0; }
        else if (t >= 0)
        {
            if (t < 1) { a = 0; b = 12; mix = Ease(t); }
            else if (t < Start + 2.4f + wait) { a = 12; b = 13; mix = Raised; }
            else { a = 12; b = 0; mix = Ease(t - Start - 2.4f - wait); }
        }
        var key = (a, b, (int)(mix * 30) + (AtPlayer && t >= 0 ? 100 : 0) + (Long ? 1000 : 0));
        if (list == 0) list = Gl.glGenLists(1);
        if (!key.Equals(shown) || Dead && dirty) // rebuild only when the pose has changed
        {
            shown = key;
            dirty = false;
            Vector3[] at = null, up = null;
            if (Dead)
            {
                for (int s = 0; s < 11; s++)
                {
                    side[s] = Side(s, p, side[s]);
                    move[s] = Matrix4x4.CreateTranslation(-joint[Part[s, 0]]) * Matrix4x4.Transpose(restFrame[s])
                        * Rulet.Frame(p[Part[s, 1]] - p[Part[s, 0]], side[s]) * Matrix4x4.CreateTranslation(p[Part[s, 0]]);
                }
                at = new Vector3[pos[13].Length]; up = new Vector3[at.Length];
                for (int v = 0; v < at.Length; v++)
                    for (int k = 0; k < 4; k++)
                    {
                        float w = weight[v * 4 + k];
                        if (w == 0) continue;
                        Matrix4x4 m = move[seg[v * 4 + k]];
                        at[v] += Vector3.Transform(pos[13][v], m) * w;
                        up[v] += Vector3.TransformNormal(nor[13][v], m) * w;
                    }
            }
            Vector3[] from = pos[a], fromN = nor[a], to = pos[b], toN = nor[b];
            if (!Dead && Long && a == 12 && b == 13) { Hold(Rulet.GripOffset, out at, out up); }
            else if (!Dead && AtPlayer && a == 12 && b == 13) Point(out to, out toN);
            Gl.glNewList(list, 0x1300);
            Gl.glBegin(0x0004);
            foreach (int i in tri)
            {
                if (part[i] == 0) Gl.glColor3f(0.55f, 0.56f, 0.6f); else Gl.glColor3f(0.16f, 0.2f, 0.32f);
                Vector3 n = up != null ? up[i] : Vector3.Lerp(fromN[i], toN[i], mix), q = at != null ? at[i] : Vector3.Lerp(from[i], to[i], mix);
                foreach (var (centre, size) in wounds)
                {
                    float off = Vector3.Distance(pos[13][i], centre) / size;
                    if (off >= 1) continue;
                    float rough = 0.5f + 0.5f * MathF.Sin(i * 12.9898f); // ragged, not a smooth bowl
                    q -= Vector3.Normalize(n) * size * (1 - off) * (0.25f + 0.55f * rough);
                    Gl.glColor3f(0.12f + 0.3f * rough * off, 0.008f, 0.008f);
                }
                Gl.glNormal3f(n.X, n.Y, n.Z);
                Gl.glVertex3f(q.X, q.Y, q.Z);
            }
            Gl.glEnd();
            Gl.glEndList();
        }
        Gl.glCallList(list);
    }
}

// Spray that flies and then stays as stains, plus pieces that are blown off
class Blood
{
    public static bool On = true;
    public static float Amount = 1, Wall = -1.945f;
    struct Drop { public Vector3 At, Speed; public float Size, Born; public bool Chunk, Bone; }
    List<Drop> flying = new List<Drop>(), stains = new List<Drop>(), pieces = new List<Drop>();
    Random random = new Random();
    float pool, spurt, time, puff;
    Vector3 puffAt;
    Vector3 poolAt, spurtAt, spurtWay;

    float R() { return (float)random.NextDouble() * 2 - 1; }
    float U() { return (float)random.NextDouble(); }
    public void Clear() { flying.Clear(); stains.Clear(); pieces.Clear(); pool = spurt = puff = 0; }

    // lumps of flesh and splinters of bone
    public void Gib(Vector3 from, Vector3 way, int count)
    {
        for (int i = 0; i < (int)(count * Amount); i++)
            flying.Add(new Drop { At = from, Speed = way * (0.4f + U() * 2.6f) + new Vector3(R(), U() * 1.8f, R()) * 1.1f,
                Size = 0.007f + U() * U() * 0.022f, Chunk = true, Bone = i % 4 == 0 });
    }

    void Spray(Vector3 from, Vector3 way, int count, float speed)
    {
        for (int i = 0; i < count; i++)
            flying.Add(new Drop { At = from, Speed = way * (0.3f + U() * speed) + new Vector3(R(), R() + 0.4f, R()) * 0.8f, Size = 0.003f + U() * 0.011f });
    }

    // where a bullet goes in and, much more, where it comes out
    public void Burst(Vector3 from, Vector3 way, bool head)
    {
        Spray(from, way, (int)(800 * Amount), 3.6f);
        Spray(from, -way, (int)(200 * Amount), 1.4f);
        if (head)
            for (int i = 0; i < (int)(26 * Amount); i++)
                flying.Add(new Drop { At = from, Speed = way * (0.5f + U() * 2.2f) + new Vector3(R(), U() * 1.4f, R()), Size = 0.008f + U() * 0.016f, Chunk = true });
        spurt = head ? 5f : 3.5f; spurtAt = from; spurtWay = way;
        puff = 0.45f; puffAt = from + way * 0.08f;
    }

    // the wound keeps pumping for a while, following the body
    public void Follow(Vector3 wound, float seconds)
    {
        if (spurt <= 0) return;
        spurt -= seconds;
        float beat = Math.Max(0, MathF.Sin(spurt * 8));
        spurtAt = wound;
        Spray(spurtAt, spurtWay * beat * 0.5f + Vector3.UnitY * beat * 0.4f, (int)(10 * beat * Amount), 0.8f);
    }

    public void Pool(Vector3 under, float seconds)
    {
        if (pool == 0) poolAt = new Vector3(under.X, Surface(under) + 0.002f, under.Z);
        pool = Math.Min(0.3f, pool + seconds * 0.035f);
    }

    static float Surface(Vector3 p) { return Math.Abs(p.X) < 0.8f && p.Z > -0.64f && p.Z < 0.48f && p.Y > 0.7f ? 0.751f : 0.002f; }

    public void Update(float dt)
    {
        time += dt; puff -= dt;
        for (int i = flying.Count - 1; i >= 0; i--)
        {
            Drop d = flying[i];
            d.Speed.Y -= 9.8f * dt;
            Vector3 next = d.At + d.Speed * dt;
            float ground = Surface(d.At);
            bool wall = next.Z < Wall;
            if (next.Y <= ground || wall)
            {
                d.At = wall ? new Vector3(next.X, next.Y, Wall) : new Vector3(next.X, ground + 0.001f + (i % 9) * 0.0001f, next.Z);
                if (d.Chunk) { d.Speed = Vector3.UnitY; d.Born = time; pieces.Add(d); }
                else
                {
                    d.Size *= 2.2f;
                    d.Speed = wall ? Vector3.UnitZ : Vector3.UnitY;
                    d.Born = time;
                    stains.Add(d);
                    if (stains.Count > 2500 * Amount) stains.RemoveAt(0);
                }
                flying.RemoveAt(i);
                continue;
            }
            d.At = next;
            flying[i] = d;
        }
    }

    public static void Disc(Vector3 c, float r, bool upright)
    {
        for (int k = 0; k < 7; k++)
        {
            float a = k * MathF.Tau / 7, b = (k + 1) * MathF.Tau / 7;
            Gl.glVertex3f(c.X, c.Y, c.Z);
            foreach (float g in new[] { a, b })
            {
                float x = MathF.Cos(g) * r, y = MathF.Sin(g) * r;
                if (upright) Gl.glVertex3f(c.X + x, c.Y + y, c.Z); else Gl.glVertex3f(c.X + x, c.Y, c.Z - y);
            }
        }
    }

    // a splash is never a neat circle: every stain gets its own ragged edge
    static void Splat(Vector3 c, float r, bool upright, float seed, int points)
    {
        Vector3 Rim(int k)
        {
            float a = k % points * MathF.Tau / points;
            float wild = MathF.Abs(MathF.Sin(seed * 91.7f + k % points * 7.31f));
            float far = r * (0.82f + 0.28f * wild + (wild > 0.96f ? 0.4f : 0));
            float x = MathF.Cos(a) * far, y = MathF.Sin(a) * far;
            return upright ? new Vector3(c.X + x, c.Y + y, c.Z) : new Vector3(c.X + x, c.Y, c.Z - y);
        }
        for (int k = 0; k < points; k++)
        {
            Vector3 p = Rim(k), q = Rim(k + 1);
            Gl.glVertex3f(c.X, c.Y, c.Z); Gl.glVertex3f(p.X, p.Y, p.Z); Gl.glVertex3f(q.X, q.Y, q.Z);
        }
    }

    static void Triangle(Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 n = Vector3.Normalize(Vector3.Cross(b - a, c - a));
        Gl.glNormal3f(n.X, n.Y, n.Z);
        Gl.glVertex3f(a.X, a.Y, a.Z); Gl.glVertex3f(b.X, b.Y, b.Z); Gl.glVertex3f(c.X, c.Y, c.Z);
    }

    // an uneven little solid, tumbling while it flies
    static void Lump(Vector3 c, float r, float turn)
    {
        var q = Matrix4x4.CreateFromYawPitchRoll(turn, turn * 1.7f, turn * 0.6f);
        Vector3 P(float x, float y, float z) { return c + Vector3.Transform(new Vector3(x, y, z) * r, q); }
        Vector3 a = P(1.3f, 0, 0), b = P(-0.7f, 0.9f, 0.2f), d = P(-0.5f, -0.6f, 0.9f), e = P(-0.4f, -0.3f, -1);
        Triangle(a, b, d); Triangle(a, e, b); Triangle(a, d, e); Triangle(b, e, d);
    }

    public void Draw()
    {
        if (!On) return;
        Gl.glBegin(0x0004);
        Gl.glNormal3f(0, 1, 0);
        foreach (Drop d in stains)
        {
            float age = time - d.Born, seed = d.At.X * 13.1f + d.At.Z * 7.7f + d.At.Y;
            float dry = Math.Min(1, age / 25); // fresh is bright, old turns brown and dark
            Gl.glColor3f(0.4f - 0.2f * dry, 0.006f + 0.012f * dry, 0.006f);
            bool wall = d.Speed.Z > 0.5f;
            Splat(d.At, d.Size, wall, seed, 10);
            if (wall && d.Size > 0.012f) // heavy drops run down the wall
            {
                float run = Math.Min(d.Size * 9, age * d.Size * 2.2f), w = d.Size * 0.22f;
                Vector3 top = d.At + new Vector3(0, 0, 0.0005f), end = top - Vector3.UnitY * Math.Min(run, top.Y);
                Gl.glVertex3f(top.X - w, top.Y, top.Z); Gl.glVertex3f(end.X - w * 0.5f, end.Y, end.Z); Gl.glVertex3f(top.X + w, top.Y, top.Z);
                Gl.glVertex3f(top.X + w, top.Y, top.Z); Gl.glVertex3f(end.X - w * 0.5f, end.Y, end.Z); Gl.glVertex3f(end.X + w * 0.5f, end.Y, end.Z);
                Disc(end, w * 1.5f, true);
            }
        }
        if (pool > 0)
        {
            Gl.glColor3f(0.24f, 0.004f, 0.006f);
            for (int i = 0; i < 7; i++)
                Splat(poolAt + new Vector3(MathF.Cos(i * 2.3f), 0.0004f * i, MathF.Sin(i * 2.3f)) * pool * (i == 0 ? 0 : 0.7f),
                    pool * (i == 0 ? 0.9f : 0.22f + i % 3 * 0.12f), false, 0.013f * i, 14);
        }
        // drops in the air are stretched along the way they fly
        Gl.glColor3f(0.42f, 0.008f, 0.008f);
        foreach (Drop d in flying)
        {
            if (d.Chunk) continue;
            Vector3 tail = d.At - d.Speed * 0.014f, side = Vector3.Cross(d.Speed, Vector3.UnitZ);
            if (side.LengthSquared() < 1e-6f) side = Vector3.UnitX;
            side = Vector3.Normalize(side) * d.Size * 0.6f;
            Gl.glVertex3f(d.At.X + side.X, d.At.Y + side.Y, d.At.Z + side.Z);
            Gl.glVertex3f(d.At.X - side.X, d.At.Y - side.Y, d.At.Z - side.Z);
            Gl.glVertex3f(tail.X, tail.Y, tail.Z);
            Disc(d.At, d.Size * 0.55f, true);
        }
        foreach (var list in new[] { flying, pieces })
            foreach (Drop d in list)
            {
                if (!d.Chunk) continue;
                bool still = list == pieces;
                if (d.Bone) Gl.glColor3f(0.72f, 0.62f, 0.5f);
                else { float shade = MathF.Abs(MathF.Sin(d.Size * 4000)); Gl.glColor3f(0.24f + 0.28f * shade, 0.02f + 0.08f * shade, 0.03f + 0.06f * shade); }
                Lump(still ? d.At + Vector3.UnitY * d.Size * 0.5f : d.At, d.Size, still ? d.Size * 900 : time * 14 + d.Size * 900);
                if (still) { Gl.glColor3f(0.27f, 0.004f, 0.005f); Gl.glNormal3f(0, 1, 0); Splat(d.At, d.Size * 2, false, d.At.X * 31, 9); }
            }
        Gl.glEnd();
        if (puff > 0) // a red mist where the bullet came out
        {
            float grown = 1 - puff / 0.45f;
            Gl.glEnable(0x0BE2); Gl.glBlendFunc(0x0302, 0x0303); Gl.glDepthMask(0);
            Gl.glColor4f(0.3f, 0.01f, 0.01f, 0.3f * (1 - grown));
            Gl.glBegin(0x0004);
            for (int i = 0; i < 14; i++)
                Disc(puffAt + new Vector3(MathF.Sin(i * 4.1f), MathF.Sin(i * 2.7f + 1), MathF.Sin(i * 1.9f + 2)) * (0.03f + grown * 0.13f), 0.025f + grown * 0.06f, true);
            Gl.glEnd();
            Gl.glDepthMask(1); Gl.glDisable(0x0BE2);
        }
    }
}
