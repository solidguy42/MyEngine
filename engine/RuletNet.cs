using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Windows.Forms;

// Playing with friends, 2 to 8. The host keeps the secret (where the bullet is) and is the referee.
// Everybody sees themself at the usual seat; the others are turned round the middle of the table.
partial class Rulet
{
    const byte Pose = 1, Pull = 2, Shot = 3, Spun = 4, State = 5, AskRound = 6, Talk = 7, SwitchGun = 8;

    static readonly string[] Names = { "RED", "BLUE", "GREEN", "YELLOW", "PURPLE", "ORANGE", "CYAN", "PINK" };
    static readonly float[,] Shirts = { { 0.45f, 0.06f, 0.05f }, { 0.07f, 0.13f, 0.45f }, { 0.07f, 0.32f, 0.1f }, { 0.55f, 0.45f, 0.05f },
        { 0.28f, 0.08f, 0.38f }, { 0.6f, 0.25f, 0.03f }, { 0.05f, 0.35f, 0.4f }, { 0.6f, 0.2f, 0.35f } };

    class Peer
    {
        public uint Id;
        public int Slot, Order; // Slot: name and colour; Order: place at the table this round
        public bool Seated, Alive;
        public bool Has, Holds; // a pose has arrived; it has the gun in its hand
        // as sent, in the sender's own view
        public Arm Right = new Arm { Side = "r" }, Left = new Arm { Side = "l" };
        public Vector3 Head = Seat, GunAt;
        public Quaternion GunRot = Quaternion.Identity;
        public float Pull, Rack, Yaw, Pitch, Talking;
        // the newest message; the values above glide towards it so nothing jitters
        public Arm NewRight = new Arm { Side = "r" }, NewLeft = new Arm { Side = "l" };
        public Vector3 NewHead = Seat, NewGunAt;
        public Quaternion NewGunRot = Quaternion.Identity;
        public float NewYaw, NewPitch;
    }

    Online net;
    bool linked, myTurn_, waiting;
    string address = "", netNote = "";
    readonly Dictionary<uint, Peer> peers = new Dictionary<uint, Peer>(); // everybody but me
    readonly Peer me = new Peer();
    int round, seats = 2; // round 0: still in the lobby
    uint turnId, lastDead;
    float waited, sendWait, stateWait, talking;
    int hang;
    int netGun; // the gun of this online match, the host keeps it

    bool Net { get { return linked && net != null && round > 0; } }
    bool Spectating { get { return Net && !me.Seated; } }

    void Leave(string why)
    {
        bool was = round > 0;
        net?.Close(); net = null; linked = false; netNote = why;
        Mic.Heard = null;
        peers.Clear(); round = 0; seats = 2; turnId = lastDead = 0; myTurn_ = false;
        me.Seated = me.Alive = false; me.Order = me.Slot = 0;
        SetTable(2);
        RuletSound.Forget();
        if (was) NewRound(false);
    }

    void Connect(string to)
    {
        Leave("");
        net = new Online(to);
    }

    // ------------------------------------------------------------ the table and the seats

    // two play at the old table, more get a round one
    static void SetTable(int n)
    {
        TableR = n <= 2 ? 0 : n <= 4 ? 0.75f : 0.95f;
        TableZ = n <= 2 ? -0.08f : 0.48f - TableR;
    }

    float Angle(Peer p) { return p.Order * MathF.Tau / seats; }
    float MyAngle { get { return me.Seated ? Angle(me) : MathF.PI / seats; } } // a watcher sits in a gap

    // takes a point from somebody's own view into mine
    Matrix4x4 Place(Peer p)
    {
        var middle = new Vector3(0, 0, TableZ);
        return Matrix4x4.CreateTranslation(-middle) * Matrix4x4.CreateRotationY(Angle(p) - MyAngle) * Matrix4x4.CreateTranslation(middle);
    }

    Vector3 Where(Peer p, Vector3 v) { return Vector3.Transform(v, Place(p)); }

    Peer Find(uint id)
    {
        if (net != null && id == net.Me) return me;
        return peers.TryGetValue(id, out var p) ? p : null;
    }

    string NameOf(uint id) { var p = Find(id); return p == null ? "Somebody" : Names[p.Slot]; }

    IEnumerable<Peer> Everybody() { yield return me; foreach (var p in peers.Values) yield return p; }

    int AliveCount { get { int n = 0; foreach (var p in Everybody()) if (p.Seated && p.Alive) n++; return n; } }
    bool RoundOver { get { return Net && AliveCount <= 1; } }
    Peer Winner { get { foreach (var p in Everybody()) if (p.Seated && p.Alive) return p; return null; } }

    // the one whose hand has the gun, if it is not me
    Peer Holder
    {
        get
        {
            if (!Net) return null;
            if (peers.TryGetValue(turnId, out var t) && t.Seated && t.Holds) return t;
            foreach (var p in peers.Values) if (p.Seated && p.Holds) return p;
            return null;
        }
    }

    Matrix4x4 HolderRot(Peer p) { return Matrix4x4.CreateFromQuaternion(p.GunRot) * Matrix4x4.CreateRotationY(Angle(p) - MyAngle); }

    // where the gun waits for whoever has the turn
    Vector3 TurnSpot { get { var p = Find(turnId); return p == null || p == me ? MySpot : Where(p, MySpot); } }

    // ------------------------------------------------------------ messages

    // half size numbers: exact to about a millimetre, and eight players fill the line much less
    static void Write(BinaryWriter w, float v) { w.Write((Half)v); }
    static float ReadF(BinaryReader r) { return (float)r.ReadHalf(); }
    static void Write(BinaryWriter w, Vector3 v) { Write(w, v.X); Write(w, v.Y); Write(w, v.Z); }
    static Vector3 ReadV(BinaryReader r) { return new Vector3(ReadF(r), ReadF(r), ReadF(r)); }
    static void WriteRot(BinaryWriter w, Matrix4x4 m) { var q = Quaternion.CreateFromRotationMatrix(m); Write(w, q.X); Write(w, q.Y); Write(w, q.Z); Write(w, q.W); }
    static Quaternion ReadRot(BinaryReader r) { return Quaternion.Normalize(new Quaternion(ReadF(r), ReadF(r), ReadF(r), ReadF(r))); }

    void SendPose()
    {
        net.Send(Pose, w =>
        {
            Write(w, Eye - Vector3.UnitY * slump * 0.35f);
            foreach (Arm a in new[] { right, left })
            {
                Write(w, a.Shoulder); Write(w, a.Elbow); Write(w, a.Wrist); Write(w, a.UpperFace); Write(w, a.LowerFace);
                WriteRot(w, a.HandRot);
                foreach (float c in a.Curl) Write(w, c);
            }
            w.Write(held);
            Write(w, gunAt);
            WriteRot(w, held ? HeldRot : Matrix4x4.Identity);
            Write(w, pull); Write(w, yaw); Write(w, pitch); Write(w, rack);
        });
    }

    void ReadPose(Peer p, BinaryReader r)
    {
        p.NewHead = ReadV(r);
        foreach (Arm a in new[] { p.NewRight, p.NewLeft })
        {
            a.Shoulder = ReadV(r); a.Elbow = ReadV(r); a.Wrist = ReadV(r);
            a.UpperFace = ReadV(r); a.LowerFace = ReadV(r);
            a.HandRot = Matrix4x4.CreateFromQuaternion(ReadRot(r));
            for (int i = 0; i < 5; i++) a.Curl[i] = ReadF(r);
        }
        bool holds = r.ReadBoolean();
        p.NewGunAt = ReadV(r);
        p.NewGunRot = ReadRot(r);
        p.Pull = ReadF(r); p.NewYaw = ReadF(r); p.NewPitch = ReadF(r);
        p.Rack = ReadF(r);
        bool jump = !p.Has, grabbed = holds && !p.Holds;
        p.Has = true; p.Holds = holds;
        if (grabbed) { p.GunAt = p.NewGunAt; p.GunRot = p.NewGunRot; }
        if (jump) Glide(p, 1);
    }

    // moves the drawn pose towards the newest one; k = 1 jumps there
    static void Glide(Peer p, float k)
    {
        Vector3 Dir(Vector3 a, Vector3 b) { Vector3 v = Vector3.Lerp(a, b, k); return v.LengthSquared() < 1e-6f ? b : Vector3.Normalize(v); }
        void One(Arm a, Arm to)
        {
            a.Shoulder = Vector3.Lerp(a.Shoulder, to.Shoulder, k); a.Elbow = Vector3.Lerp(a.Elbow, to.Elbow, k); a.Wrist = Vector3.Lerp(a.Wrist, to.Wrist, k);
            a.UpperFace = Dir(a.UpperFace, to.UpperFace); a.LowerFace = Dir(a.LowerFace, to.LowerFace);
            a.HandRot = Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(Quaternion.Slerp(
                Quaternion.CreateFromRotationMatrix(a.HandRot), Quaternion.CreateFromRotationMatrix(to.HandRot), k)));
            for (int i = 0; i < 5; i++) a.Curl[i] += (to.Curl[i] - a.Curl[i]) * k;
        }
        One(p.Right, p.NewRight); One(p.Left, p.NewLeft);
        p.Head = Vector3.Lerp(p.Head, p.NewHead, k);
        p.GunAt = Vector3.Lerp(p.GunAt, p.NewGunAt, k);
        p.GunRot = Quaternion.Normalize(Quaternion.Slerp(p.GunRot, p.NewGunRot, k));
        p.Yaw += (p.NewYaw - p.Yaw) * k; p.Pitch += (p.NewPitch - p.Pitch) * k;
    }

    // ------------------------------------------------------------ shooting

    // whom does a bullet reach? back: how far behind the muzzle the ray starts, for point blank shots
    bool HitsPeer(Vector3 from, Vector3 way, float back, out uint who, out float distance)
    {
        who = 0; distance = float.MaxValue;
        foreach (Peer p in peers.Values)
        {
            if (!p.Seated || !p.Alive || !Matrix4x4.Invert(Place(p), out var into)) continue;
            Vector3 w = Vector3.TransformNormal(way, into), f = Vector3.Transform(from, into) - w * back, h = p.Head;
            foreach (var (at, size) in new[] { (h, 0.13f), (new Vector3(h.X, 1.05f, h.Z + 0.08f), 0.18f), (new Vector3(h.X, 0.85f, h.Z + 0.08f), 0.18f) })
            {
                float along = Vector3.Dot(at - f, w);
                float off = (f + w * along - at).LengthSquared();
                if (along <= 0 || off >= size * size) continue;
                float d = Math.Max(0, along - MathF.Sqrt(size * size - off) - back);
                if (d < distance) { distance = d; who = p.Id; }
            }
        }
        return who != 0;
    }

    float Reach { get { return shotgun ? 0.55f : 0.25f; } }

    void NetTrigger()
    {
        if (waiting) return;
        if (penalty > 0 && !aim) { line.Say("Penalty first: hold [" + Options.Name(2) + "] to put the gun under your chin.", 2); return; }
        Vector3 from = Muzzle(HeldRot), way = Barrel(HeldRot);
        uint victim = 0;
        if (!aim && HitsPeer(from, way, Reach, out uint who, out float d) && d < Obstacle(from, way, out _)) victim = who;
        if (net.Host) Resolve(net.Me, aim, victim, from, way);
        else
        {
            waiting = true;
            bool self = aim;
            net.Send(Pull, w => { w.Write(self); w.Write(victim); Write(w, from); Write(w, way); });
        }
    }

    // the next one alive, going round the table
    uint NextAlive(uint after, uint dying)
    {
        var from = Find(after);
        int start = from == null ? 0 : from.Order;
        for (int i = 1; i <= seats; i++)
            foreach (Peer p in Everybody())
                if (p.Seated && p.Alive && p.Id != dying && p.Order == (start + i) % seats) return p.Id;
        return after;
    }

    // host only: decide what the trigger did. from and way are in the shooter's view
    void Resolve(uint shooter, bool self, uint victim, Vector3 from, Vector3 way)
    {
        var s = Find(shooter);
        if (!Net || shooter != turnId || s == null || !s.Alive || RoundOver) return;
        bool live = turns % 6 == bullet;
        turns++;
        bool passes = false;
        int left_ = penalty;
        uint dies = 0;
        if (live)
        {
            bullet = random.Next(6); turns = 0; left_ = 0;
            passes = true;
            if (self) dies = shooter;
            else if (Find(victim) is Peer v && v.Seated && v.Alive) dies = victim;
        }
        else if (!self) left_ = 2;
        else
        {
            if (left_ > 0) left_--;
            passes = left_ == 0;
        }
        uint next = passes ? NextAlive(shooter, dies) : shooter;
        net.Send(Shot, w => { w.Write(shooter); w.Write(live); w.Write(self); w.Write(dies); w.Write(next); w.Write(left_); Write(w, from); Write(w, way); });
        Apply(shooter, live, self, dies, next, left_, from, way);
        SendState();
    }

    void Apply(uint shooter, bool live, bool self, uint dies, uint next, int left_, Vector3 from, Vector3 way)
    {
        var s = Find(shooter);
        if (s == null) return;
        bool mine = s == me;
        if (!mine) { Matrix4x4 m = Place(s); from = Vector3.Transform(from, m); way = Vector3.TransformNormal(way, m); }
        waiting = false;
        penalty = left_;
        turnId = next;
        myTurn_ = next == net.Me;
        if (!live)
        {
            RuletSound.Play("click");
            if (shotgun) Rack(false);
            line.Say(!self ? "BLANK! " + (mine ? "You" : Names[s.Slot]) + " must shoot twice under the chin."
                : next != shooter ? "Click... still alive." : "Click. One more.", 3);
        }
        else
        {
            RuletSound.Play(shotgun ? "boom" : "bang"); flash = 0.09f; flashAt = from; shock = 1;
            if (shotgun) Rack(true);
            if (mine) { gunHand.Speed += Vector3.TransformNormal(new Vector3(0, 0.5f, 1.1f), gunHand.HandRot); recoil = 0.55f; }
            var v = Find(dies);
            Vector3 head = v == null ? Vector3.Zero : v == me ? Eye : Where(v, v.Head);
            tracerFrom = from; tracerTo = from + way * (v != null && !self ? Vector3.Distance(from, head) : Obstacle(from, way, out _)); tracer = 0.07f;
            if (v != null)
            {
                v.Alive = false;
                if (v == me) { Vector3 keep = gunVel; Die(way * 1.5f); if (!mine) gunVel = keep; }
                else
                {
                    lastDead = v.Id; v.Holds = false;
                    Vector3 out_ = self ? Vector3.Normalize(new Vector3(0, 1, 0)) : way;
                    blood.Burst(head, out_, true);
                    if (shotgun) { blood.Burst(head, out_, true); blood.Gib(head, out_, 40); }
                    RuletSound.Play("splat");
                    if (Vector3.Distance(head, Eye) < 1.4f) Splash(shotgun ? 30 : 14);
                    line.Say(Names[v.Slot] + " is dead.", 3);
                }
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
        if (next != shooter) leaving = 0.8f;
    }

    // ------------------------------------------------------------ rounds, only the host decides

    // host: seat everybody who is here and start
    void StartMatch()
    {
        var all = new List<Peer>(Everybody());
        if (all.Count < 2) return;
        all.Sort((a, b) => a.Slot.CompareTo(b.Slot));
        seats = all.Count;
        for (int i = 0; i < all.Count; i++) { all[i].Order = i; all[i].Seated = all[i].Alive = true; }
        turnId = all[round % all.Count].Id; // somebody else starts every round
        round++;
        BeginRound();
        SendState();
    }

    void BeginRound()
    {
        SetTable(seats);
        NewRound(false);
        myTurn_ = turnId == net.Me;
        gunAt = TurnSpot;
    }

    void SendState()
    {
        stateWait = 1;
        net.Send(State, w =>
        {
            w.Write(round); w.Write((byte)netGun); w.Write((byte)seats); w.Write(turnId); w.Write(penalty);
            var all = new List<Peer>(Everybody());
            w.Write((byte)all.Count);
            foreach (Peer p in all) { w.Write(p.Id); w.Write((byte)p.Slot); w.Write((byte)p.Order); w.Write(p.Seated); w.Write(p.Alive); }
        });
    }

    // guest: take over what the host says
    void ReadState(BinaryReader r)
    {
        int newRound = r.ReadInt32(), gunKind = r.ReadByte() == 1 ? 1 : 0, newSeats = Math.Clamp((int)r.ReadByte(), 2, Online.MaxPlayers);
        uint turn = r.ReadUInt32();
        int left_ = r.ReadInt32(), count = r.ReadByte();
        var here = new HashSet<uint>();
        bool iDie = false;
        for (int i = 0; i < count; i++)
        {
            uint id = r.ReadUInt32();
            int slot = r.ReadByte() % Online.MaxPlayers, order = r.ReadByte();
            bool seated = r.ReadBoolean(), alive = r.ReadBoolean();
            Peer p;
            if (id == net.Me) { p = me; iDie = seated && !alive; }
            else if (!peers.TryGetValue(id, out p)) peers[id] = p = new Peer { Id = id };
            p.Id = id; p.Slot = slot; p.Order = order; p.Seated = seated; p.Alive = alive;
            here.Add(id);
        }
        foreach (uint id in new List<uint>(peers.Keys)) if (!here.Contains(id)) peers.Remove(id);
        netGun = gunKind; seats = newSeats; turnId = turn;
        if (newRound != round)
        {
            int before = round;
            round = newRound;
            if (round == 0) { SetTable(2); NewRound(false); Open(Page.Friend); return; }
            BeginRound();
            if (before == 0) Open(Page.Play);
        }
        if (round == 0) return;
        penalty = left_; myTurn_ = turn == net.Me;
        if (iDie && !dead) Die(Vector3.Zero); // the shot itself got lost on the way
    }

    void Join(uint id)
    {
        var used = new bool[Online.MaxPlayers];
        foreach (Peer p in Everybody()) used[p.Slot] = true;
        int slot = Array.IndexOf(used, false);
        if (slot < 0) return;
        peers[id] = new Peer { Id = id, Slot = slot }; // watches until the next round
        line.Say(Names[slot] + " joined.", 3);
        SendState();
    }

    void Gone(uint id)
    {
        if (!peers.TryGetValue(id, out var p)) return;
        uint next = turnId == id ? NextAlive(id, id) : turnId;
        peers.Remove(id);
        RuletSound.Forget(id);
        line.Say(Names[p.Slot] + " left.", 3);
        if (round > 0 && peers.Count == 0) { round = 0; seats = 2; SetTable(2); NewRound(false); Open(Page.Friend); }
        else if (round > 0 && next != turnId) { turnId = next; myTurn_ = next == net.Me; penalty = 0; leaving = -1; }
        SendState();
    }

    void AskNewRound()
    {
        if (!net.Host) { net.Send(AskRound, w => { }); return; }
        StartMatch();
    }

    // picking another gun starts a fresh round, for everybody when online
    void ChooseGun(int which)
    {
        Options.Gun = which; Options.Save();
        if (!Net) { NewRound(range); return; }
        if (!net.Host) { net.Send(SwitchGun, w => w.Write((byte)which)); return; }
        netGun = which;
        StartMatch();
    }

    // ------------------------------------------------------------ every frame

    void Network(float dt)
    {
        talking -= dt;
        foreach (Peer p in peers.Values) p.Talking -= dt;
        if (!waiting) waited = 0; else if ((waited += dt) > 4) waiting = false; // a lost answer: allow another pull
        pushToTalk = keys.Contains(Keys.V);
        if (net == null) return;
        if (net.Failed)
        {
            bool was = linked;
            string why = !was ? "Could not connect: " + net.Error : net.Error != "" ? net.Error : "Connection lost.";
            Leave(why);
            if (was) Open(Page.Friend);
            return;
        }
        if (!linked)
        {
            if (!net.Connected) return;
            linked = true; netNote = "";
            me.Id = net.Me; me.Slot = 0;
            var line_ = net;
            // runs on the microphone's own thread
            Mic.Heard = sound =>
            {
                if (Options.Voice == 0 || Options.Voice == 2 && !pushToTalk) return;
                double sum = 0;
                foreach (short v in sound) sum += (double)v * v;
                double loud = Math.Sqrt(sum / sound.Length);
                if (Options.Voice == 1) { if (loud > 2200 - Options.MicLevel * 200) hang = 8; else if (--hang < 0) return; }
                talking = 0.2f;
                line_.Send(Talk, w => { foreach (short v in sound) w.Write((byte)(128 + Math.Sign(v) * (int)(MathF.Sqrt(Math.Abs((int)v) / 32768f) * 127))); });
            };
        }
        if (Options.Voice != 0) Mic.Start();
        for (int n = 0; n < 500 && net != null && net.Inbox.TryDequeue(out var m); n++)
        {
            var r = new BinaryReader(new MemoryStream(m.data));
            peers.TryGetValue(m.from, out Peer p);
            bool fromHost = !net.Host && m.from == net.HostId;
            try
            {
                if (net.Host && m.type == Online.Joined) Join(m.from);
                else if (net.Host && m.type == Online.Left) Gone(m.from);
                else if (fromHost && m.type == State) ReadState(r);
                else if (p == null) continue; // not on the list (yet)
                else if (m.type == Pose) { if (p.Seated) ReadPose(p, r); }
                else if (m.type == Pull && net.Host)
                {
                    bool self = r.ReadBoolean();
                    uint victim = r.ReadUInt32();
                    Vector3 from = ReadV(r), way = ReadV(r);
                    Resolve(m.from, self, victim, from, way);
                }
                else if (m.type == Shot && fromHost && round > 0)
                {
                    uint shooter = r.ReadUInt32();
                    bool live = r.ReadBoolean(), self = r.ReadBoolean();
                    uint dies = r.ReadUInt32(), next = r.ReadUInt32();
                    int left_ = r.ReadInt32();
                    Vector3 from = ReadV(r), way = ReadV(r);
                    Apply(shooter, live, self, dies, next, left_, from, way);
                }
                else if (m.type == Spun && net.Host && m.from == turnId) { bullet = (turns + random.Next(6)) % 6; }
                // with more than two, a guest cannot throw away a round that is still going
                else if (m.type == SwitchGun && net.Host && round > 0 && (RoundOver || peers.Count == 1)) { netGun = r.ReadByte() == 1 ? 1 : 0; StartMatch(); }
                else if (m.type == AskRound && net.Host && RoundOver) StartMatch();
                else if (m.type == Talk)
                {
                    var sound = new short[m.data.Length];
                    for (int i = 0; i < sound.Length; i++) { float v = (m.data[i] - 128) / 127f; sound[i] = (short)(v * Math.Abs(v) * 32000); }
                    p.Talking = 0.2f;
                    RuletSound.Hear(m.from, sound);
                }
            }
            catch (EndOfStreamException) { } // a cut off message
        }
        if (net == null) return;
        float k = 1 - MathF.Exp(-18 * dt);
        Vector3 rightSide = Vector3.TransformNormal(Vector3.UnitX, Camera(1));
        foreach (Peer p in peers.Values)
        {
            if (p.Has) Glide(p, k);
            // each voice comes from where that head is
            Vector3 to = (p.Seated && Net ? Where(p, p.Head) : Eye - Vector3.UnitZ) - Eye;
            float pan = Vector3.Dot(Vector3.Normalize(to), rightSide), near = Math.Min(1.3f, 1.3f / Math.Max(0.6f, to.Length() * 0.7f));
            float volume = Options.VoiceVolume / 5f * near;
            RuletSound.Aim(p.Id, volume * MathF.Sqrt((1 - pan * 0.85f) / 2) * 1.4f, volume * MathF.Sqrt((1 + pan * 0.85f) / 2) * 1.4f);
        }
        if (net.Host && (stateWait -= dt) <= 0) SendState();
        if (Net && me.Seated && (sendWait -= dt) <= 0) { sendWait = seats <= 2 ? 1 / 30f : seats <= 4 ? 1 / 20f : 1 / 15f; SendPose(); }
    }

    volatile bool pushToTalk; // read by the microphone thread

    // ------------------------------------------------------------ drawing the others

    void DrawPeers()
    {
        foreach (Peer p in peers.Values)
        {
            if (!p.Seated) continue;
            Matrix4x4 m = Place(p);
            Gl.glPushMatrix();
            Gl.glMultMatrixf(new[] { m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44 });
            DrawPeer(p);
            Gl.glPopMatrix();
        }
    }

    // a simple body, drawn in that player's own view (facing -Z); the arms are the same as yours
    void DrawPeer(Peer p)
    {
        if (TableR > 0) // the old table already has its chair in the room
        {
            Box(0, 0.4f, 0.77f, 0.46f, 0.06f, 0.4f, 0.16f, 0.1f, 0.06f);
            Box(0, 1.03f, 0.97f, 0.46f, 0.12f, 0.05f, 0.16f, 0.1f, 0.06f);
            Box(0, 0.83f, 0.97f, 0.46f, 0.07f, 0.04f, 0.16f, 0.1f, 0.06f);
            foreach (float x in new[] { -0.2f, 0.2f })
            {
                Box(x, 0.55f, 0.97f, 0.05f, 1.1f, 0.05f, 0.14f, 0.09f, 0.05f);
                Box(x, 0.19f, 0.6f, 0.05f, 0.38f, 0.05f, 0.14f, 0.09f, 0.05f);
            }
        }
        bool gone = !p.Alive;
        float z = p.Head.Z + 0.1f;
        const float deg = 180 / MathF.PI;
        float turn = gone ? 0 : p.Yaw * deg, nod = gone ? 0 : p.Pitch * deg;
        // the body follows half of the look, the head all of it
        Gl.glPushMatrix();
        Gl.glTranslatef(p.Head.X, 0, z);
        Gl.glRotatef(turn * 0.5f, 0, 1, 0);
        Box(0, 1.0f, 0, 0.34f, 0.46f, 0.17f, Shirts[p.Slot, 0], Shirts[p.Slot, 1], Shirts[p.Slot, 2]);
        Box(0, gone ? 1.2f : 1.27f, 0, 0.09f, 0.1f, 0.09f, 0.55f, 0.4f, 0.32f);
        Gl.glPopMatrix();
        Vector3 head = gone ? new Vector3(p.Head.X - 0.08f, 1.26f, z + 0.05f) : p.Head;
        Gl.glPushMatrix();
        Gl.glTranslatef(head.X, head.Y, head.Z);
        Gl.glRotatef(turn, 0, 1, 0);
        Gl.glRotatef(nod, 1, 0, 0);
        Gl.glColor3f(0.6f, 0.44f, 0.35f);
        Ball(Vector3.Zero, 0.105f);
        foreach (float x in new[] { -0.038f, 0.038f }) Box(x, 0.02f, -0.1f, 0.018f, 0.012f, 0.01f, 0.02f, 0.02f, 0.02f);
        Box(0, -0.04f, -0.098f, 0.04f, p.Talking > 0 ? 0.025f : 0.006f, 0.01f, 0.1f, 0.02f, 0.02f);
        if (gone && Options.Gore)
        {
            var torn = new Random(7);
            float spread = shotgun ? 0.085f : 0.035f;
            for (int i = 0; i < (shotgun ? 26 : 7); i++)
            {
                Gl.glColor3f(0.1f + (float)torn.NextDouble() * 0.25f, 0.005f, 0.005f);
                Ball(new Vector3(((float)torn.NextDouble() - 0.5f) * spread, 0.03f + ((float)torn.NextDouble() - 0.5f) * spread, -0.085f), 0.012f + (float)torn.NextDouble() * 0.018f);
            }
        }
        Gl.glPopMatrix();
        if (!p.Has) return; // nothing received yet
        DrawArm(p.Right);
        DrawArm(p.Left);
    }

    // ------------------------------------------------------------ the menu page

    void FriendPage(float x, Action<string, float> title)
    {
        float s = ui.S, y = ui.H * 0.28f;
        title("PLAY WITH FRIENDS", 40);
        if (net == null)
        {
            if (ui.Button("host", "OPEN A ROOM", x, y, 360 * s, 50 * s, age, 0)) Connect(null);
            ui.Text("or type your friend's room code (Ctrl+V pastes):", x, y + 66 * s, 19 * s, 0.85f, 0.82f, 0.78f);
            ui.Text(address + "_", x, y + 100 * s, 34 * s, 1, 0.9f, 0.7f);
            if (ui.Button("join", "JOIN", x, y + 148 * s, 360 * s, 50 * s, age, 1) && address.Length > 0) Connect(address);
        }
        else if (!linked) ui.Text(!net.Ready ? "Connecting..." : "Looking for the room...", x, y, 22 * s, 1, 0.9f, 0.7f);
        else
        {
            var all = new List<Peer>(Everybody());
            all.Sort((a, b) => a.Slot.CompareTo(b.Slot));
            if (net.Host)
            {
                ui.Text("Room code. Send it to your friends:", x, y, 21 * s, 0.85f, 0.82f, 0.78f);
                ui.Text(net.Code, x, y + 46 * s, 48 * s, 1, 0.9f, 0.7f);
                if (ui.Button("copy", "COPY CODE", x, y + 100 * s, 300 * s, 42 * s, age, 1)) Clipboard.SetText(net.Code);
            }
            else ui.Text("You are in. Waiting for the host to start...", x, y + 46 * s, 21 * s, 0.85f, 0.82f, 0.78f);
            ui.Text("PLAYERS " + all.Count + " / " + Online.MaxPlayers, x, y + 148 * s, 20 * s, 0.85f, 0.82f, 0.78f);
            for (int i = 0; i < all.Count; i++)
            {
                int c = all[i].Slot;
                ui.Text(Names[c] + (all[i] == me ? " (you)" : ""), x + (i % 2 == 0 ? -90 : 90) * s, y + (178 + i / 2 * 26) * s, 20 * s,
                    Shirts[c, 0] + 0.35f, Shirts[c, 1] + 0.35f, Shirts[c, 2] + 0.35f);
            }
            if (net.Host && all.Count >= 2 && ui.Button("start", "START", x, y + 300 * s, 360 * s, 48 * s, age, 0)) { netGun = Options.Gun; StartMatch(); Open(Page.Play); }
        }
        ui.Text(netNote, x, y + 340 * s, 18 * s, 1, 0.4f, 0.3f);
        if (ui.Button("fback", "BACK", x, y + 380 * s, 300 * s, 42 * s, age, 2)) { Leave(""); Open(Page.Main); }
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
