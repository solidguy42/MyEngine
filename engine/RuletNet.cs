using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Windows.Forms;

// Playing with a friend. The host keeps the secret: where the bullet is.
partial class Rulet
{
    const byte Pose = 1, Pull = 2, Shot = 3, Spun = 4, Round = 5, AskRound = 6, Talk = 7, SwitchGun = 8;

    Online net;
    bool linked, myTurn_, foeDead, foeHolds, waiting;
    string address = "", netNote = "";
    Arm foeRight = new Arm { Side = "r" }, foeLeft = new Arm { Side = "l" };
    Vector3 foeHead = Across(Seat), foeGunAt;
    Matrix4x4 foeGunRot = Matrix4x4.Identity;
    float waited, foeCylinder, foeTwirl, foePull, sendWait, talking, foeTalking;
    int hang;
    bool hostStarts = true; // who has the gun first, swaps every round
    int netGun; // the gun of this online match, the host keeps it
    float foeRack;
    float foeYaw, foePitch; // where the friend is looking

    static readonly Matrix4x4 HalfTurn = Matrix4x4.CreateRotationY(MathF.PI);
    // the friend sits across the table, so everything they send is turned round
    static Vector3 Across(Vector3 p) { return new Vector3(-p.X, p.Y, -0.16f - p.Z); }
    static Vector3 Turned(Vector3 v) { return new Vector3(-v.X, v.Y, -v.Z); }

    bool Net { get { return linked && net != null; } }

    void Leave(string why)
    {
        net?.Close(); net = null; linked = false; netNote = why;
        Mic.Heard = null;
    }

    void Connect(string to)
    {
        Leave("");
        net = new Online(to);
    }

    static void Write(BinaryWriter w, Vector3 v) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
    static Vector3 ReadV(BinaryReader r) { return new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); }
    static void WriteRot(BinaryWriter w, Matrix4x4 m) { var q = Quaternion.CreateFromRotationMatrix(m); w.Write(q.X); w.Write(q.Y); w.Write(q.Z); w.Write(q.W); }
    static Matrix4x4 ReadRot(BinaryReader r) { return Matrix4x4.CreateFromQuaternion(new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle())) * HalfTurn; }

    void SendPose()
    {
        net.Send(Pose, w =>
        {
            Write(w, Eye - Vector3.UnitY * slump * 0.35f);
            foreach (Arm a in new[] { right, left })
            {
                Write(w, a.Shoulder); Write(w, a.Elbow); Write(w, a.Wrist); Write(w, a.UpperFace); Write(w, a.LowerFace);
                WriteRot(w, a.HandRot);
                foreach (float c in a.Curl) w.Write(c);
            }
            w.Write(held);
            Write(w, gunAt);
            WriteRot(w, held ? HeldRot : Matrix4x4.Identity);
            w.Write(cylinder); w.Write(twirl); w.Write(pull);
            w.Write(yaw); w.Write(pitch);
            w.Write(rack);
        });
    }

    void ReadPose(BinaryReader r)
    {
        foeHead = Across(ReadV(r));
        foreach (Arm a in new[] { foeRight, foeLeft })
        {
            a.Shoulder = Across(ReadV(r)); a.Elbow = Across(ReadV(r)); a.Wrist = Across(ReadV(r));
            a.UpperFace = Turned(ReadV(r)); a.LowerFace = Turned(ReadV(r));
            a.HandRot = ReadRot(r);
            for (int i = 0; i < 5; i++) a.Curl[i] = r.ReadSingle();
        }
        foeHolds = r.ReadBoolean();
        foeGunAt = Across(ReadV(r));
        foeGunRot = ReadRot(r);
        foeCylinder = r.ReadSingle(); foeTwirl = r.ReadSingle(); foePull = r.ReadSingle();
        foeYaw = r.ReadSingle(); foePitch = r.ReadSingle();
        foeRack = r.ReadSingle();
    }

    // does a bullet from my gun reach the friend?
    bool HitsFoe(Vector3 from, Vector3 way, out float distance)
    {
        distance = float.MaxValue;
        foreach (var (at, size) in new[] { (foeHead, 0.13f), (new Vector3(foeHead.X, 1.05f, foeHead.Z - 0.08f), 0.18f), (new Vector3(foeHead.X, 0.85f, foeHead.Z - 0.08f), 0.18f) })
        {
            float along = Vector3.Dot(at - from, way);
            float off = (from + way * along - at).LengthSquared();
            if (along > 0 && off < size * size) distance = Math.Min(distance, along - MathF.Sqrt(size * size - off));
        }
        return distance < float.MaxValue;
    }

    void NetTrigger()
    {
        if (waiting) return;
        if (penalty > 0 && !aim) { line.Say("Penalty first: hold [" + Options.Name(2) + "] to put the gun under your chin.", 2); return; }
        Vector3 from = Muzzle(HeldRot), way = Barrel(HeldRot);
        bool hit = !aim && HitsFoe(from, way, out float d) && d < Obstacle(from, way, out _);
        if (net.Host) Resolve(true, aim, hit, from, way);
        else
        {
            waiting = true;
            bool self = aim;
            net.Send(Pull, w => { w.Write(self); w.Write(hit); Write(w, from); Write(w, way); });
        }
    }

    // host only: decide what the trigger did. from and way are in the host's view
    void Resolve(bool byHost, bool self, bool hit, Vector3 from, Vector3 way)
    {
        if (byHost != myTurn_ || dead || foeDead) return;
        bool live = turns % 6 == bullet;
        turns++;
        bool passes = false;
        int left_ = penalty;
        if (live)
        {
            bullet = random.Next(6); turns = 0; left_ = 0;
            passes = !self && !hit;
        }
        else if (!self) left_ = 2;
        else
        {
            if (left_ > 0) left_--;
            passes = left_ == 0;
        }
        bool hostNext = passes ? !byHost : byHost;
        net.Send(Shot, w => { w.Write(byHost); w.Write(live); w.Write(self); w.Write(hit); w.Write(hostNext); w.Write(left_); Write(w, from); Write(w, way); });
        Apply(byHost, live, self, hit, hostNext, left_, from, way);
    }

    void Apply(bool byHost, bool live, bool self, bool hit, bool hostNext, int left_, Vector3 from, Vector3 way)
    {
        bool mine = byHost == net.Host;
        waiting = false;
        penalty = left_;
        bool passed = (hostNext == net.Host) != mine;
        myTurn_ = hostNext == net.Host;
        if (!live)
        {
            RuletSound.Play("click");
            if (shotgun) Rack(false);
            line.Say(!self ? "BLANK! " + (mine ? "You" : "Your friend") + " must shoot twice under the chin." : passed ? "Click... still alive." : "Click. One more.", 3);
        }
        else
        {
            RuletSound.Play(shotgun ? "boom" : "bang"); flash = 0.09f; flashAt = from; shock = 1;
            if (shotgun) Rack(true);
            if (mine) { gunHand.Speed += Vector3.TransformNormal(new Vector3(0, 0.5f, 1.1f), gunHand.HandRot); recoil = 0.55f; }
            tracerFrom = from; tracerTo = from + way * (hit ? Vector3.Distance(from, mine ? foeHead : Eye) : Obstacle(from, way, out _)); tracer = 0.07f;
            bool iDie = self ? mine : hit && !mine, theyDie = self ? !mine : hit && mine;
            if (iDie) Die(way * 1.5f);
            else if (theyDie)
            {
                foeDead = true;
                Vector3 out_ = self ? Vector3.Normalize(new Vector3(0, 1, -0.3f)) : way;
                blood.Burst(foeHead, out_, true);
                if (shotgun) { blood.Burst(foeHead, out_, true); blood.Gib(foeHead, out_, 40); }
                RuletSound.Play("splat"); Splash(shotgun ? 30 : 14);
            }
            else
            {
                holes.Add((tracerTo - way * 0.004f, false));
                if (shotgun)
                    for (int i = 1; i < Pellets; i++)
                    {
                        Vector3 one = Spread(way);
                        float far = Obstacle(from, one, out bool table);
                        holes.Add((from + one * (far - 0.004f), table));
                    }
                TrimHoles();
                line.Say("Missed! A new bullet goes in.", 3);
            }
        }
        if (passed) leaving = 0.8f;
    }

    void StartRound()
    {
        NewRound(false);
        myTurn_ = hostStarts == net.Host;
    }

    void AskNewRound()
    {
        if (!net.Host) { net.Send(AskRound, w => { }); return; }
        hostStarts = !hostStarts;
        SendRound();
        StartRound();
    }

    void SendRound() { net.Send(Round, w => { w.Write(hostStarts); w.Write((byte)netGun); }); }

    // picking another gun starts a fresh round, for both players when online
    void ChooseGun(int which)
    {
        Options.Gun = which; Options.Save();
        if (!Net) { NewRound(range); return; }
        if (!net.Host) { net.Send(SwitchGun, w => w.Write((byte)which)); return; }
        netGun = which;
        SendRound();
        StartRound();
    }

    void Network(float dt)
    {
        talking -= dt; foeTalking -= dt;
        if (!waiting) waited = 0; else if ((waited += dt) > 4) waiting = false; // a lost answer: allow another pull
        pushToTalk = keys.Contains(Keys.V);
        if (net == null) return;
        if (net.Failed)
        {
            string why = linked ? "Connection lost." : "Could not connect: " + net.Error;
            bool was = linked;
            Leave(why);
            if (was) { NewRound(false); Open(Page.Friend); }
            return;
        }
        if (!linked)
        {
            if (!net.Connected) return;
            linked = true; netNote = "";
            hostStarts = true;
            if (net.Host) { netGun = Options.Gun; SendRound(); }
            StartRound(); Open(Page.Play);
            var line_ = net;
            // runs on the microphone's own thread
            Mic.Heard = sound =>
            {
                if (Options.Voice == 0 || dead || foeDead || Options.Voice == 2 && !pushToTalk) return;
                double sum = 0;
                foreach (short v in sound) sum += (double)v * v;
                double loud = Math.Sqrt(sum / sound.Length);
                if (Options.Voice == 1) { if (loud > 2200 - Options.MicLevel * 200) hang = 8; else if (--hang < 0) return; }
                talking = 0.2f;
                line_.Send(Talk, w => { foreach (short v in sound) w.Write((byte)(128 + Math.Sign(v) * (int)(MathF.Sqrt(Math.Abs((int)v) / 32768f) * 127))); });
            };
        }
        if (Options.Voice != 0) Mic.Start();
        for (int n = 0; n < 200 && net != null && net.Inbox.TryDequeue(out var m); n++)
        {
            var r = new BinaryReader(new MemoryStream(m.data));
            try
            {
                if (m.type == Pose) ReadPose(r);
                else if (m.type == Pull && net.Host)
                {
                    bool self = r.ReadBoolean(), hit = r.ReadBoolean();
                    Vector3 from = Across(ReadV(r)), way = Turned(ReadV(r));
                    Resolve(false, self, hit, from, way);
                }
                else if (m.type == Shot && !net.Host)
                {
                    bool byHost = r.ReadBoolean(), live = r.ReadBoolean(), self = r.ReadBoolean(), hit = r.ReadBoolean(), hostNext = r.ReadBoolean();
                    int left_ = r.ReadInt32();
                    Vector3 from = Across(ReadV(r)), way = Turned(ReadV(r));
                    Apply(byHost, live, self, hit, hostNext, left_, from, way);
                }
                else if (m.type == Spun && net.Host && !myTurn_) { bullet = (turns + random.Next(6)) % 6; }
                else if (m.type == Round && !net.Host) { hostStarts = r.ReadBoolean(); netGun = r.ReadByte() == 1 ? 1 : 0; StartRound(); }
                else if (m.type == SwitchGun && net.Host) { netGun = r.ReadByte() == 1 ? 1 : 0; SendRound(); StartRound(); }
                else if (m.type == AskRound && net.Host && (dead || foeDead)) AskNewRound();
                else if (m.type == Talk && !dead && !foeDead)
                {
                    var sound = new short[m.data.Length];
                    for (int i = 0; i < sound.Length; i++) { float v = (m.data[i] - 128) / 127f; sound[i] = (short)(v * Math.Abs(v) * 32000); }
                    foeTalking = 0.2f;
                    RuletSound.Hear(sound);
                }
            }
            catch (EndOfStreamException) { } // a cut off message
        }
        if (net == null) return;
        // the voice comes from where the friend's head is
        Vector3 to = foeHead - Eye;
        Vector3 rightSide = Vector3.TransformNormal(Vector3.UnitX, Camera(1));
        float pan = Vector3.Dot(Vector3.Normalize(to), rightSide), near = Math.Min(1.3f, 1.3f / Math.Max(0.6f, to.Length()));
        float volume = Options.VoiceVolume / 5f * near;
        RuletSound.VoiceLeft = volume * MathF.Sqrt((1 - pan * 0.85f) / 2) * 1.4f;
        RuletSound.VoiceRight = volume * MathF.Sqrt((1 + pan * 0.85f) / 2) * 1.4f;
        if ((sendWait -= dt) <= 0) { sendWait = 1 / 30f; SendPose(); }
    }

    volatile bool pushToTalk; // read by the microphone thread

    // a simple body for the friend; the arms are the same as yours
    void DrawFoe()
    {
        float z = foeHead.Z - 0.1f;
        const float deg = 180 / MathF.PI;
        float turn = foeDead ? 0 : foeYaw * deg, nod = foeDead ? 0 : foePitch * deg;
        // the body follows half of the look, the head all of it
        Gl.glPushMatrix();
        Gl.glTranslatef(foeHead.X, 0, z);
        Gl.glRotatef(turn * 0.5f, 0, 1, 0);
        Box(0, 1.0f, 0, 0.34f, 0.46f, 0.17f, 0.12f, 0.14f, 0.2f);
        Box(0, foeDead ? 1.2f : 1.27f, 0, 0.09f, 0.1f, 0.09f, 0.55f, 0.4f, 0.32f);
        Gl.glPopMatrix();
        Vector3 head = foeDead ? new Vector3(foeHead.X + 0.08f, 1.26f, z - 0.05f) : foeHead;
        Gl.glPushMatrix();
        Gl.glTranslatef(head.X, head.Y, head.Z);
        Gl.glRotatef(turn, 0, 1, 0);
        Gl.glRotatef(-nod, 1, 0, 0);
        Gl.glColor3f(0.6f, 0.44f, 0.35f);
        Ball(Vector3.Zero, 0.105f);
        foreach (float x in new[] { -0.038f, 0.038f }) Box(x, 0.02f, 0.1f, 0.018f, 0.012f, 0.01f, 0.02f, 0.02f, 0.02f);
        Box(0, -0.04f, 0.098f, 0.04f, foeTalking > 0 ? 0.025f : 0.006f, 0.01f, 0.1f, 0.02f, 0.02f);
        if (foeDead && Options.Gore)
        {
            var torn = new Random(7);
            float spread = shotgun ? 0.085f : 0.035f;
            for (int i = 0; i < (shotgun ? 26 : 7); i++)
            {
                Gl.glColor3f(0.1f + (float)torn.NextDouble() * 0.25f, 0.005f, 0.005f);
                Ball(new Vector3(((float)torn.NextDouble() - 0.5f) * spread, 0.03f + ((float)torn.NextDouble() - 0.5f) * spread, 0.085f), 0.012f + (float)torn.NextDouble() * 0.018f);
            }
        }
        Gl.glPopMatrix();
        if (foeRight.Elbow == Vector3.Zero) return; // nothing received yet
        DrawArm(foeRight);
        DrawArm(foeLeft);
    }

    void FriendPage(float x, Action<string, float> title)
    {
        float s = ui.S, y = ui.H * 0.34f;
        title("PLAY WITH A FRIEND", 40);
        if (net == null)
        {
            if (ui.Button("host", "OPEN A ROOM", x, y, 360 * s, 50 * s, age, 0)) Connect(null);
            ui.Text("or type your friend's room code (Ctrl+V pastes):", x, y + 66 * s, 19 * s, 0.85f, 0.82f, 0.78f);
            ui.Text(address + "_", x, y + 100 * s, 34 * s, 1, 0.9f, 0.7f);
            if (ui.Button("join", "JOIN", x, y + 148 * s, 360 * s, 50 * s, age, 1) && address.Length > 0) Connect(address);
        }
        else if (!net.Ready) ui.Text("Connecting...", x, y, 22 * s, 1, 0.9f, 0.7f);
        else if (net.Host)
        {
            ui.Text("Your room code. Send it to your friend:", x, y, 21 * s, 0.85f, 0.82f, 0.78f);
            ui.Text(net.Code, x, y + 56 * s, 52 * s, 1, 0.9f, 0.7f);
            if (ui.Button("copy", "COPY CODE", x, y + 120 * s, 300 * s, 46 * s, age, 1)) Clipboard.SetText(net.Code);
            ui.Text("Waiting for your friend...", x, y + 170 * s, 18 * s, 0.85f, 0.82f, 0.78f);
        }
        else ui.Text("Looking for the room...", x, y, 22 * s, 1, 0.9f, 0.7f);
        ui.Text(netNote, x, y + 205 * s, 18 * s, 1, 0.4f, 0.3f);
        if (ui.Button("fback", "BACK", x, y + 250 * s, 300 * s, 44 * s, age, 2)) { Leave(""); Open(Page.Main); }
    }

    // typing the room code
    void TypeAddress(Keys k)
    {
        if (k == Keys.V && keys.Contains(Keys.ControlKey)) address = Clipboard.GetText().Trim().ToUpperInvariant();
        else if (k >= Keys.A && k <= Keys.Z) address += (char)('A' + (k - Keys.A));
        else if (k >= Keys.D0 && k <= Keys.D9) address += (char)('0' + (k - Keys.D0));
        else if (k >= Keys.NumPad0 && k <= Keys.NumPad9) address += (char)('0' + (k - Keys.NumPad0));
        else if (k == Keys.Back && address.Length > 0) address = address.Substring(0, address.Length - 1);
        if (address.Length > 10) address = address.Substring(0, 10);
    }
}
