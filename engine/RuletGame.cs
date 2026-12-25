using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Numerics;
using System.Windows.Forms;

partial class Rulet : EngineView
{
    enum Page { Main, Play, Pause, Settings, Controls, Friend }

    Glb arms, gun;
    Arm right = new Arm { Side = "r" }, left = new Arm { Side = "l" };
    static readonly Vector3 Seat = new Vector3(0, 1.35f, 0.55f);
    public static Vector3 Eye = Seat;
    static readonly Vector3 Home = new Vector3(0.17f, -0.22f, -0.42f);
    public static readonly Vector3 GripOffset = new Vector3(0, -0.035f, -0.065f);
    static readonly Vector3 MySpot = new Vector3(0.12f, 0.775f, 0.2f), BotSpot = new Vector3(-0.02f, 0.775f, -0.12f);
    const float Notch = MathF.PI / 3;
    float yaw, pitch = -0.6f, slump, recoil;
    bool held, triggerWas, spinWas, reloadWas, dead, locked, hidden, switchWas, useLeft;
    Arm gunHand;
    Arm Act { get { return useLeft ? left : right; } }
    static float Side(Arm a) { return a.Side == "r" ? 1 : -1; }
    bool Walking { get { return range && page == Page.Play && !reloading && !dead && keys.Contains(Keys.ShiftKey); } }
    Matrix4x4 HeldRot { get { return Matrix4x4.CreateRotationZ(Side(gunHand) * MathF.PI / 2) * gunHand.HandRot; } }
    static Matrix4x4 Upright(Matrix4x4 hand) { return Matrix4x4.CreateRotationZ(MathF.PI / 2) * hand; }
    Vector3 gunAt = MySpot, gunVel;
    Random random = new Random();
    Bot bot;
    Blood blood = new Blood();
    int[] part; // 0 frame, 1 cylinder, 2 hammer, 3 trigger
    float scale, bleed, flash;
    static readonly string[] Fingers = { "pinky", "ring", "middle", "index", "thumb" };
    Matrix4x4 gunFit;
    HashSet<Keys> keys = new HashSet<Keys>();
    int wheel;

    // the revolver and the match
    int bullet, turns, ticked, known, penalty, botPenalty;
    float cylinder, spinVel, pull, twirl, leaving = -1;
    bool aim, played, spun;

    // menus
    Ui ui = new Ui();
    Subtitle line = new Subtitle();
    Page page = Page.Main, back = Page.Main;
    float age, clock, frame;
    int rebind = -1;

    public static void Run()
    {
        Directory.SetCurrentDirectory(Application.StartupPath);
        Options.Load();
        Form window = new Form { Text = "Russian Roulette", WindowState = FormWindowState.Maximized, BackColor = Color.Black };
        Rulet view = new Rulet { Dock = DockStyle.Fill };
        window.Controls.Add(view);
        window.Shown += (s, e) => { view.Apply(); view.Focus(); };
        Application.Run(window);
        view.Pointer(true);
    }

    // puts the settings into effect
    void Apply()
    {
        FpsLimit = Options.FpsSteps[Options.Fps];
        Blood.On = Options.Gore;
        Blood.Amount = new[] { 0.35f, 0.7f, 1f }[Options.Quality];
        Form f = FindForm();
        if (f == null) return;
        var border = Options.Fullscreen ? FormBorderStyle.None : FormBorderStyle.Sizable;
        if (f.FormBorderStyle != border) { f.WindowState = FormWindowState.Normal; f.FormBorderStyle = border; f.WindowState = FormWindowState.Maximized; }
    }

    void Pointer(bool show)
    {
        if (show != hidden) return;
        if (show) Cursor.Show(); else Cursor.Hide();
        hidden = !show;
    }

    public static Matrix4x4 Look(Vector3 way) { return Matrix4x4.CreateRotationX(MathF.Asin(Math.Clamp(way.Y, -1, 1))) * Matrix4x4.CreateRotationY(MathF.Atan2(-way.X, -way.Z)); }

    int Node(string start, string side)
    {
        for (int i = 0; i < arms.Names.Length; i++)
            if (arms.Names[i].StartsWith(start + "_" + side)) return i;
        throw new Exception("Bone not found: " + start + "_" + side);
    }

    Vector3 At(string name, Arm a) { return arms.Global[Node(name, a.Side)].Translation; }

    Matrix4x4 Camera(float pitchPart)
    {
        return Matrix4x4.CreateRotationX(pitch * pitchPart) * Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(Eye);
    }

    protected override void Start()
    {
        arms = new Glb("models/rulet/rigged_arms.glb");
        gun = new Glb("models/rulet/revolver.glb");
        bot = new Bot("models/rulet/bot.bin");
        ui.Load();
        LoadRoom();
        scale = 0.095f / Vector3.Distance(At("middle_01", right), At("hand", right));
        foreach (Arm a in new[] { right, left })
        {
            a.Upper = Vector3.Distance(At("upperarm", a), At("lowerarm", a)) * scale;
            a.Lower = Vector3.Distance(At("lowerarm", a), At("hand", a)) * scale;
        }
        LoadShotgun();
        FindParts();
        Vector3 min = gun.Pos[0], max = gun.Pos[0];
        foreach (var p in gun.Pos) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
        float low = 0; int count = 0;
        foreach (var p in gun.Pos) if (p.Y < min.Y + (max.Y - min.Y) * 0.2f) { low += p.X; count++; }
        float gripSide = low / count > (min.X + max.X) / 2 ? 1 : -1;
        Vector3 grip = new Vector3(low / count, min.Y + (max.Y - min.Y) * 0.3f, (min.Z + max.Z) / 2);
        gunFit = Matrix4x4.CreateTranslation(-grip) * Matrix4x4.CreateScale(0.28f / (max.X - min.X))
            * Matrix4x4.CreateRotationY(-gripSide * MathF.PI / 2);
        NewRound(false);
        RuletSound.Loop("ambient", 0.35f);
    }

    // ---------------------------------------------------------------- input

    bool Held(int action) { return keys.Contains(Options.Bind[action]); }

    void Press(Keys k)
    {
        if (rebind >= 0)
        {
            if (k != Keys.Escape) { Options.Bind[rebind] = k; Options.Save(); RuletSound.Play("select"); }
            rebind = -1;
            return;
        }
        keys.Add(k);
        if (page == Page.Friend && net == null) TypeAddress(k);
        if (k == Keys.Escape) Escape();
    }

    static Keys Button(MouseButtons b) { return b == MouseButtons.Left ? Keys.LButton : b == MouseButtons.Right ? Keys.RButton : Keys.MButton; }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        ui.Mouse = new Vector2(e.X, e.Y);
        if (rebind < 0 && e.Button == MouseButtons.Left) { ui.Click = true; ui.Down = true; }
        if (rebind < 0 && e.Button == MouseButtons.Right) rightClick = true;
        Press(Button(e.Button));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) ui.Down = false;
        keys.Remove(Button(e.Button));
    }

    protected override void OnMouseMove(MouseEventArgs e) { ui.Mouse = new Vector2(e.X, e.Y); }
    protected override bool IsInputKey(Keys key) { return true; }
    protected override void OnKeyDown(KeyEventArgs e) { if (!keys.Contains(e.KeyCode)) Press(e.KeyCode); }
    protected override void OnKeyUp(KeyEventArgs e) { keys.Remove(e.KeyCode); }
    protected override void OnLostFocus(EventArgs e) { keys.Clear(); ui.Down = false; }
    protected override void OnMouseWheel(MouseEventArgs e) { wheel += e.Delta; }

    void Open(Page p)
    {
        page = p; age = 0; rebind = -1; locked = false; keys.Clear(); ui.Click = false;
        if (p == Page.Play) line.Clear();
    }

    void Escape()
    {
        if (reloading) reloading = false;
        else if (page == Page.Play) Open(Page.Pause);
        else if (page == Page.Pause) Open(Page.Play);
        else if (page == Page.Controls) Open(Page.Settings);
        else if (page == Page.Friend) { Leave(""); Open(Page.Main); }
        else if (page == Page.Settings) Open(back);
        keys.Remove(Keys.Escape);
    }

    void Look()
    {
        if (!Focused || FindForm() != Form.ActiveForm) { locked = false; keys.Clear(); Pointer(true); return; }
        bool free = page != Page.Play || reloading;
        Pointer(free);
        if (free) { locked = false; return; }
        Point middle = PointToScreen(new Point(Width / 2, Height / 2));
        float speed = Options.Mouse / 10f;
        float dx = (Cursor.Position.X - middle.X) * speed, dy = (Cursor.Position.Y - middle.Y) * speed;
        Cursor.Position = middle;
        if (!locked || dead && !Net) { locked = true; return; } // the dead still watch the others
        Arm h = Act;
        if (Held(1)) { h.Roll = Math.Clamp(h.Roll + dx * 0.006f, -2f, 2f); h.Bend = Math.Clamp(h.Bend - dy * 0.006f, -1f, 1f); }
        else if (Held(0))
        {
            float x = Side(h);
            h.Reach.X = x * Math.Clamp(x * (h.Reach.X + dx * 0.0012f), -0.3f, 0.45f);
            h.Reach.Y = Math.Clamp(h.Reach.Y - dy * 0.0012f, -0.5f, 0.1f);
        }
        else
        {
            yaw = Math.Clamp(yaw - dx * 0.0025f, -1.4f, 1.4f);
            pitch = Math.Clamp(pitch - dy * 0.0025f, -1.2f, 0.5f);
        }
    }

    // ---------------------------------------------------------------- rules

    public void NewRound(bool training)
    {
        range = training; reloading = false;
        shotgun = (Net ? netGun : Options.Gun) == 1;
        foreach (Peer p in peers.Values) p.Has = p.Holds = false;
        lastDead = 0;
        bot.Long = shotgun; rack = 0; rackTime = -1; shells.Clear(); waiting = false;
        dead = held = played = spun = false; slump = 0; penalty = botPenalty = known = turns = ticked = 0; leaving = -1;
        cylinder = spinVel = pull = recoil = 0;
        bullet = random.Next(6); Eye = Seat; useLeft = false; gunHand = right; pitch = training ? -0.15f : -0.45f; yaw = 0;
        gunAt = MySpot; gunVel = Vector3.Zero; bot.Reset(); blood.Clear(); splats.Clear(); holes.Clear();
        Blood.Wall = training ? -9.9f : -1.945f;
        ResetRange();
        line.Clear();
        foreach (Arm a in new[] { right, left })
        {
            float x = a == right ? 1 : -1;
            a.Shoulder = Vector3.Transform(new Vector3(0.2f * x, -0.3f, -0.08f), Camera(0.4f));
            a.Wrist = Vector3.Transform(new Vector3(Home.X * x, Home.Y, Home.Z), Camera(1));
            a.Speed = Vector3.Zero;
            a.Reach = new Vector3(Home.X * x, Home.Y - (x < 0 ? 0.08f : 0), Home.Z);
            a.Roll = a.Bend = 0; Array.Clear(a.Curl, 0, 5);
        }
    }

    bool Over { get { return Net ? RoundOver : dead || bot.Dead; } }

    static readonly Vector3 Bore = new Vector3(0, 0.0877f, -0.253f); // centre of the barrel tip, from the grip

    // the twirl turns the gun round the trigger guard, so the barrel moves with it
    Matrix4x4 Whirled()
    {
        Matrix4x4.Invert(gunFit, out Matrix4x4 back);
        return back * Around(0.042f, 0.12f, Matrix4x4.CreateRotationZ(twirl)) * gunFit;
    }

    // rot is the upright rotation of the gun itself
    Vector3 Muzzle(Matrix4x4 rot) { return gunAt + Vector3.TransformNormal(shotgun ? longBore : Vector3.Transform(Bore, Whirled()), rot); }
    Vector3 Barrel(Matrix4x4 rot) { return shotgun ? Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, rot)) : Vector3.Normalize(Vector3.TransformNormal(Vector3.TransformNormal(-Vector3.UnitZ, Whirled()), rot)); }

    void Bang(Matrix4x4 rot)
    {
        RuletSound.Play(shotgun ? "boom" : "bang"); flash = 0.09f; shock = 1; flashAt = Muzzle(Upright(rot));
    }

    void Die(Vector3 way)
    {
        dead = true; held = false; reloading = false;
        gunVel = way; RuletSound.Play("ring", 0.8f); RuletSound.Play("splat");
        // the bullet goes in under the chin and leaves upwards
        blood.Burst(Vector3.Transform(new Vector3(0, -0.12f, -0.12f), Camera(1)), Vector3.Normalize(Vector3.TransformNormal(new Vector3(0, 1, -0.45f), Camera(1))), true);
        if (shotgun) blood.Burst(Vector3.Transform(new Vector3(0, -0.08f, -0.12f), Camera(1)), Vector3.Normalize(Vector3.TransformNormal(new Vector3(0, 1, -0.2f), Camera(1))), true);
        Splash(shotgun ? 110 : 60);
    }

    void Kill(Vector3 way, Vector3 hit, bool head)
    {
        bot.Die(way, hit); bleed = 0;
        bot.Wound(hit, shotgun ? 0.15f : 0.065f);
        if (head && shotgun) blood.Gib(hit, way, 40);
        blood.Burst(hit, way, head); RuletSound.Play("splat");
        if (shotgun) blood.Burst(hit, way, head);
        if (head) Splash(shotgun ? 30 : 14);
    }

    // a bullet really flies from the barrel: it can hit the bot, a target, the table or the wall
    void Fly(Vector3 from, Vector3 way)
    {
        float far = Obstacle(from, way, out bool table);
        bool hitBot = false;
        if (!range && bot.Ray(from, way, out float d, out bool lethal) && d < far)
        {
            hitBot = true; far = d;
            Vector3 hit = from + way * d;
            if (lethal) Kill(way, hit, hit.Y > 1.15f);
            else { bot.Wound(hit, 0.05f); blood.Burst(hit, way, false); RuletSound.Play("splat"); line.Say("Flesh wound. The bot is still breathing.", 3); }
        }
        if (range) hitBot = HitTarget(from, way, ref far);
        if (!hitBot) { holes.Add((from + way * (far - 0.004f), table)); if (holes.Count > (shotgun ? 90 : 40)) holes.RemoveAt(0); }
        tracerFrom = from; tracerTo = from + way * far; tracer = 0.07f;
    }

    void Shoot()
    {
        // a tube magazine has no gaps: the shotgun always takes the next shell there is
        if (range && shotgun)
            for (int i = 0; i < 6; i++)
                if (chambers[(turns + i) % 6] == 1) { turns += i; break; }
        int at = turns % 6;
        bool live = range ? chambers[at] == 1 : at == bullet;
        if (!range && penalty > 0 && !aim) { line.Say("Penalty first: hold [" + Options.Name(2) + "] to put the gun under your chin.", 2); return; }
        // pump after a shot; in a match also after a click, to move on (nothing comes out)
        if (shotgun && (live || !range)) Rack(live);
        turns++;
        if (range && live) chambers[at] = shotgun ? 0 : 2; // the pump throws the shell out
        Vector3 way = Barrel(HeldRot);
        if (live)
        {
            Bang(Matrix4x4.CreateRotationZ(-MathF.PI / 2) * HeldRot);
            gunHand.Speed += Vector3.TransformNormal(new Vector3(0, 0.5f, 1.1f), gunHand.HandRot);
            recoil = 0.55f;
            if (aim) { Die(way * 1.5f); return; }
            Blast(Muzzle(HeldRot), way);
            if (range || bot.Dead) return;
            bullet = random.Next(6); turns = 0; cylinder = 0; ticked = 0; known = 0;
            EndTurn();
            line.Say(shotgun ? "The shell is spent. A new one goes in." : "The bullet is spent. A new one goes in, the cylinder is spun.", 3);
            return;
        }
        RuletSound.Play("click");
        known++;
        if (range) return;
        if (!aim) { penalty = 2; line.Say("BLANK! Penalty: shoot yourself twice. Hold [" + Options.Name(2) + "] and pull the trigger.", 3); return; }
        if (penalty > 0 && --penalty > 0) { line.Say("Click. One more.", 1.5f); return; }
        EndTurn();
        line.Say("Click... you live.", 2);
    }

    void EndTurn() { played = true; penalty = 0; leaving = 0.8f; }

    // the bot only knows what you know: how many blanks since the last spin
    void BotTurn()
    {
        float chance = 1f / Math.Max(1, 6 - known);
        bool spin = false, atYou = false;
        if (botPenalty == 0)
        {
            if (chance >= 0.5f) { if (random.NextDouble() < 0.1) spin = true; else atYou = true; }
            else if (chance >= 0.25f) { if (random.NextDouble() < 0.6) spin = true; else atYou = random.NextDouble() < 0.6; }
            else atYou = random.NextDouble() < 0.12; // a bluff now and then
            if (spin) atYou = random.NextDouble() < 0.15;
            if (spin && shotgun) { spin = false; atYou = chance >= 0.3f; }
        }
        bot.Begin(0.7f + (float)random.NextDouble() * (chance > 0.3f ? 2.2f : 1), spin, atYou);
        if (spin) line.Say("The bot spins the cylinder.", 2);
        else if (atYou) line.Say("The bot is pointing it at YOU.", 2.5f);
    }

    void BotShoots()
    {
        bool live = turns % 6 == bullet;
        turns++;
        Vector3 way = Barrel(Upright(bot.GunRot));
        if (shotgun) Rack(live);
        if (!live)
        {
            RuletSound.Play("click"); known++;
            if (bot.AtPlayer) { botPenalty = 2; line.Say("Blank! The bot must shoot itself twice.", 3); }
            else if (botPenalty > 0) botPenalty--;
            return;
        }
        Bang(bot.GunRot); known = 0;
        if (bot.AtPlayer)
        {
            if (random.NextDouble() < 0.88) Die(way);
            else
            {
                Blast(Muzzle(Upright(bot.GunRot)), Vector3.Normalize(way + new Vector3(0.3f, 0.1f, 0)));
                bullet = random.Next(6); turns = 0; cylinder = 0; ticked = 0;
                line.Say("It missed! A new bullet goes in.", 3);
            }
        }
        else
        {
            gunVel = new Vector3(-1.2f, 0.8f, 0.2f);
            Kill(new Vector3(1, 0.1f, -0.2f), bot.Head, true);
        }
        bullet = bot.Dead || dead ? -1 : bullet;
        botPenalty = 0;
    }

    // ---------------------------------------------------------------- every frame

    protected override void Step(float seconds)
    {
        frame = seconds; clock += seconds; age += seconds;
        Matrix4x4 before = Camera(1);
        Look();
        Carry(before);
        Network(seconds);
        if (page == Page.Pause || page == Page.Settings && back == Page.Pause || page == Page.Controls && back == Page.Pause) return;
        bool playing = page == Page.Play;

        bool switchKey = playing && !dead && !reloading && !(held && shotgun) && Held(11);
        if (switchKey && !switchWas) { useLeft = !useLeft; RuletSound.Play("hover"); }
        switchWas = switchKey;
        Arm h = Act;
        if (Walking) Walk(seconds);
        else // the other hand stays exactly as you left it
            for (int i = 0; i < 5; i++)
                h.Curl[i] += Math.Clamp((playing && !dead && !reloading && Held(3 + i) ? 1 : 0) - h.Curl[i], -seconds * 6, seconds * 6);
        if (wheel != 0) { h.Reach.Z = Math.Clamp(h.Reach.Z - wheel / 2400f, -0.6f, -0.2f); wheel = 0; }

        bool myTurn = !Over && !dead && (range || (Net ? myTurn_ && me.Seated && Holder == null : !bot.Busy && !played && botPenalty == 0));
        int closed = 0;
        for (int i = 0; i < 3; i++) if (h.Curl[i] > 0.6f) closed++;
        Vector3 palm = h.Wrist + Vector3.TransformNormal(GripOffset, h.HandRot);
        if ((!held || gunHand != h) && playing && myTurn && leaving < 0 && closed >= 2 && Vector3.Distance(palm, gunAt) < 0.11f) { held = true; gunHand = h; }
        if (Held(3) || Held(4) || Held(5)) keepGrip = false; // your own fingers take over
        if (held && gunHand == h && closed == 0 && leaving < 0 && !reloading && !keepGrip) held = false;

        StepHandReload(seconds);
        Support(seconds);
        aim = held && !reloading && Held(2);
        bool spinKey = playing && !shotgun && Held(8); // nothing to spin on a pump
        if (held && spinKey && !spinWas && !reloading)
        {
            if (range || (!Net || myTurn_) && !spun && penalty == 0)
            {
                spinVel = 25 + (float)random.NextDouble() * 25; known = 0;
                if (!range) spun = true;
                if (Net) { if (net.Host) bullet = (turns + random.Next(6)) % 6; else net.Send(Spun, w => { }); }
            }
            else line.Say(penalty > 0 ? "No spinning during a penalty." : "Only one spin per turn.", 1.5f);
        }
        spinWas = spinKey;
        bool reloadKey = playing && Held(10);
        if (reloadKey && !reloadWas && range && !dead) { reloading = !reloading; keys.Clear(); reloadKey = false; }
        reloadWas = reloadKey;

        if (bot.Spinning && spinVel == 0 && !botSpun) { spinVel = 30 + (float)random.NextDouble() * 20; known = 0; botSpun = true; }
        if (!bot.Busy) botSpun = false;
        if (spinVel > 3) { cylinder += spinVel * seconds; spinVel *= MathF.Exp(-1.6f * seconds); turns = (int)MathF.Ceiling(cylinder / Notch); }
        else { spinVel = 0; cylinder += (turns * Notch - cylinder) * Math.Min(1, 14 * seconds); }
        int notch = (int)(cylinder / Notch);
        if (notch != ticked) { ticked = notch; if (!shotgun) RuletSound.Play("tick"); }
        StepPump(seconds);

        pull = held ? Math.Clamp((gunHand.Curl[3] - 0.15f) / 0.8f, 0, 1) : 0;
        bool trigger = pull > 0.95f;
        if (trigger && !triggerWas && held && spinVel == 0 && rackTime < 0 && leaving < 0 && !played && !reloading && !dead && (!Net || myTurn_ && me.Seated && !RoundOver)) { if (Net) NetTrigger(); else Shoot(); }
        triggerWas = trigger;
        if (leaving >= 0 && (leaving -= seconds) < 0) held = false;
        flash = Math.Max(0, flash - seconds); tracer -= seconds; recoil *= MathF.Exp(-9 * seconds);

        if (held && playing && !shotgun && Held(9)) twirl += seconds * 16;
        else twirl += (MathF.Round(twirl / MathF.Tau) * MathF.Tau - twirl) * Math.Min(1, 10 * seconds);

        if (Net && leaving >= 0) spun = false;
        if (!Net && !range && !Over && !bot.Busy && !held && (played || botPenalty > 0)) { played = false; spun = false; BotTurn(); }
        if (!Net && bot.Update(seconds)) BotShoots();
        Peer holder = Holder;
        if (holder != null && !held) { gunAt = Where(holder, holder.GunAt); gunVel = Vector3.Zero; }
        else if (!Net && bot.Holds) { gunAt = bot.GunAt(GripOffset); gunVel = Vector3.Zero; }

        // the gun slides to whoever has the turn
        loose = held || (Net ? holder != null : bot.Holds) || Over ? 0 : loose + seconds;
        if (loose > (range ? 4 : 0.6f) && (!range || Vector3.Distance(gunAt, MySpot) > 0.3f || gunAt.Y < 0.7f))
        {
            gunAt = Vector3.Lerp(gunAt, Net ? TurnSpot : bot.Busy || botPenalty > 0 ? BotSpot : MySpot, Math.Min(1, seconds * 7));
            gunVel = Vector3.Zero;
        }

        if (dead) slump = Math.Min(1, slump + seconds * 1.5f);
        if (Net && peers.TryGetValue(lastDead, out var fallen)) blood.Follow(Where(fallen, fallen.Head), seconds);
        if (bot.Dead)
        {
            blood.Follow(bot.Head, seconds);
            if ((bleed += seconds) > 0.9f) blood.Pool(bot.Head, seconds);
        }
        blood.Update(seconds);
        StepRange(seconds);
        Feel(seconds);

        // how far away is the thing in the middle of the screen
        Vector3 ahead = Vector3.TransformNormal(-Vector3.UnitZ, Camera(1));
        float near = range ? 6 : Obstacle(Eye, ahead, out _);
        if (Net && HitsPeer(Eye, ahead, 0, out _, out float onFoe)) near = Math.Min(near, onFoe);
        if (!Net && !range && bot.Ray(Eye, ahead, out float onBot, out _)) near = Math.Min(near, onBot);
        // eased, so the gun does not jump when the middle of the screen passes an edge
        sight += (Math.Max(0.7f, near) - sight) * (1 - MathF.Exp(-10 * seconds));
        

        int steps = Math.Clamp((int)MathF.Ceiling(seconds * 240), 1, 30);
        for (int i = 0; i < steps; i++) Tick(Math.Min(seconds, 0.1f) / steps);
        if (playing) Hints(myTurn);
    }

    // Shift + WASD in the training range
    void Walk(float dt)
    {
        float f = (keys.Contains(Keys.W) ? 1 : 0) - (keys.Contains(Keys.S) ? 1 : 0);
        float s = (keys.Contains(Keys.D) ? 1 : 0) - (keys.Contains(Keys.A) ? 1 : 0);
        if (f == 0 && s == 0) return;
        Vector3 step = Vector3.Normalize(Vector3.TransformNormal(new Vector3(s, 0, -f), Matrix4x4.CreateRotationY(yaw))) * 1.5f * dt;
        bool Table(Vector3 p) { return Math.Abs(p.X) < 0.95f && p.Z > -0.8f && p.Z < 0.52f; }
        Vector3 to = Eye;
        if (!Table(to + new Vector3(step.X, 0, 0))) to.X = Math.Clamp(to.X + step.X, -2.3f, 2.3f);
        if (!Table(to + new Vector3(0, 0, step.Z))) to.Z = Math.Clamp(to.Z + step.Z, -3f, 1.75f);
        Vector3 moved = to - Eye;
        Eye = to;
        right.Wrist += moved; left.Wrist += moved;
        if (held) gunAt += moved;
    }

    void Carry(Matrix4x4 before)
    {
        Matrix4x4 now = Camera(1);
        if (dead || page != Page.Play || now == before || !Matrix4x4.Invert(before, out Matrix4x4 back)) return;
        Matrix4x4 change = back * now;
        foreach (Arm a in new[] { right, left })
        {
            a.Wrist = Vector3.Transform(a.Wrist, change);
            a.Speed = Vector3.TransformNormal(a.Speed, change);
            Matrix4x4 turned = a.HandRot * change; turned.Translation = Vector3.Zero;
            a.HandRot = turned;
        }
        if (held) gunAt = Vector3.Transform(gunAt, change);
    }

    // fear while the gun is under your chin, shock just after a shot (0..1)
    float fear, shock, beat;

    void Feel(float dt)
    {
        bool scared = page == Page.Play && aim && !dead;
        fear += Math.Clamp((scared ? 1 : 0) - fear, -dt * 0.7f, dt * 1.2f);
        shock *= MathF.Exp(-1.3f * dt);
        RuletSound.Muffle = Math.Clamp(Math.Max(fear * 0.85f, Math.Max(shock * 0.55f, dead ? 0.8f : 0)), 0, 1);
        RuletSound.Echo = range ? 0.55f : 0.3f; // the long range hall echoes more than the small room
        if (fear > 0.05f && (beat -= dt) <= 0) { beat = 0.85f - fear * 0.25f; RuletSound.Play("heart", fear); }
    }

    float loose, sight = 1.7f;
    bool botSpun;

    void Hints(bool myTurn)
    {
        string grab = "Hold [" + Options.Name(3) + " " + Options.Name(4) + " " + Options.Name(5) + "]";
        if (RoundOver) line.Say((Winner == me ? "YOU WIN." : (Winner == null ? "Nobody" : Names[Winner.Slot]) + " WINS.") + "   Click to play again.");
        else if (Spectating) line.Say("Watching. You join the next round.");
        else if (Net && dead) line.Say("YOU DIED.   Watching the rest...");
        else if (dead) line.Say("YOU DIED.   Click to play again.");
        else if (!Net && bot.Dead) line.Say("YOU WIN.   Click to play again.");
        else if (range)
        {
            if (reloading && ByHand) line.Say("Drag " + (shotgun ? "a shell" : "a bullet") + " from the table into the gun. Right click takes one out. [" + Options.Name(10) + "] done");
            else if (reloading) line.Say(shotgun ? "Drag shells into the tube. Right click takes one out." : "Drag bullets into the chambers. Right click empties one.");
            else if (!held) line.Say("Bring your hand right to the " + GunName + ", then " + grab + ".   [Shift + WASD] walk");
            else line.Say("[" + Options.Name(6) + "] fire   [" + Options.Name(10) + "] reload" + (shotgun ? "" : "   [" + Options.Name(8) + "] spin"));
        }
        else if (!myTurn) line.Say(Net ? NameOf(turnId) + "'s turn..." : "The bot's turn...");
        else if (!held) line.Say((penalty > 0 ? "PENALTY. " : "YOUR TURN. ") + grab + " on the " + GunName + ".");
        else if (penalty > 0) line.Say("PENALTY x" + penalty + ": hold [" + Options.Name(2) + "] (chin), then [" + Options.Name(6) + "].");
        else if (aim) line.Say("[" + Options.Name(6) + "] pull the trigger.");
        else line.Say("[" + Options.Name(2) + "] your chin   or aim at your opponent, then [" + Options.Name(6) + "].   [" + Options.Name(8) + "]" + (shotgun ? "" : " spin   [" + Options.Name(11) + "] other hand"));
    }

    // the revolver is one mesh, but its moving pieces are separate islands of triangles
    void FindParts()
    {
        var root = new int[gun.Pos.Length];
        for (int i = 0; i < root.Length; i++) root[i] = i;
        int Find(int x) { while (root[x] != x) x = root[x] = root[root[x]]; return x; }
        var seen = new Dictionary<(int, int, int), int>();
        for (int i = 0; i < root.Length; i++)
        {
            var p = gun.Pos[i] * 100000;
            var key = ((int)MathF.Round(p.X), (int)MathF.Round(p.Y), (int)MathF.Round(p.Z));
            if (seen.TryGetValue(key, out int other)) root[Find(i)] = Find(other); else seen[key] = i;
        }
        for (int t = 0; t < gun.Index.Length; t += 3)
            for (int c = 1; c < 3; c++) root[Find(gun.Index[t + c])] = Find(gun.Index[t]);
        var low = new Dictionary<int, Vector3>();
        var high = new Dictionary<int, Vector3>();
        for (int i = 0; i < root.Length; i++)
        {
            int r = Find(i);
            low[r] = low.TryGetValue(r, out var a) ? Vector3.Min(a, gun.Pos[i]) : gun.Pos[i];
            high[r] = high.TryGetValue(r, out var b) ? Vector3.Max(b, gun.Pos[i]) : gun.Pos[i];
        }
        bool Near(Vector3 v, float x, float y) { return Vector3.Distance(v, new Vector3(x, y, 0)) < 0.004f; }
        part = new int[root.Length];
        for (int i = 0; i < root.Length; i++)
        {
            Vector3 c = (low[Find(i)] + high[Find(i)]) / 2;
            part[i] = Near(c, -0.0285f, 0.198f) || Near(c, 0.0557f, 0.198f) ? 1 : Near(c, 0.0965f, 0.2075f) ? 2 : Near(c, 0.042f, 0.1205f) ? 3 : 0;
        }
    }

    static Matrix4x4 Around(float x, float y, Matrix4x4 turn)
    {
        return Matrix4x4.CreateTranslation(-x, -y, 0) * turn * Matrix4x4.CreateTranslation(x, y, 0);
    }

    void Tick(float dt)
    {
        Matrix4x4 eyes = Camera(1), body = Camera(0.4f);
        foreach (Arm a in new[] { right, left })
        {
            float x = Side(a);
            bool holds = held && a == gunHand;
            bool supports = shotgun && held && !holds && !dead;
            Matrix4x4 want;
            Matrix4x4 turnY = Matrix4x4.CreateRotationY(yaw);
            // under the chin: barrel up and back towards you, grip held from the front
            Matrix4x4 chin = Matrix4x4.CreateRotationZ(MathF.PI) * Look(shotgun ? new Vector3(0, 0.7f, 0.71f) : new Vector3(0, 0.83f, 0.55f)) * turnY;
            if (HandLoading && holds) want = Matrix4x4.CreateRotationZ(-x * MathF.PI / 2) * LoadingRot(x) * Matrix4x4.CreateRotationY(yaw);
            else if (HandLoading && !holds) want = Matrix4x4.CreateRotationZ(x * -MathF.PI / 2 * 0.3f) * Matrix4x4.CreateRotationX(-0.6f) * turnY;
            else if (supports) want = SupportRot(Side(gunHand)) * HeldRot;
            else if (holds && aim) want = Matrix4x4.CreateRotationZ(-x * MathF.PI / 2) * chin;
            else if (holds)
            {
                // the barrel points at what is in the middle of the screen; the wrist can still twist it
                // worked out from the grip, not from where the muzzle is now: that fed back into itself
                // and made the arms shake when looking at something near
                Vector3 ahead = Vector3.TransformNormal(-Vector3.UnitZ, eyes), bore = shotgun ? longBore : Bore;
                float depth = Math.Max(sight, Vector3.Dot(gunAt - Eye, ahead) - bore.Z + 0.25f); // never short of the muzzle
                Vector3 look = Eye + ahead * depth, way = Vector3.Normalize(look - gunAt);
                for (int i = 0; i < 3; i++) way = Vector3.Normalize(look - gunAt - Vector3.TransformNormal(bore, Look(way)));
                want = Matrix4x4.CreateRotationZ(-x * MathF.PI / 2 + a.Roll) * Matrix4x4.CreateRotationX(a.Bend + recoil) * Look(way);
            }
            else
                want = Matrix4x4.CreateRotationZ(x * -MathF.PI / 2 + a.Roll) * Matrix4x4.CreateRotationX(a.Bend)
                    * Matrix4x4.CreateRotationX(pitch + 0.27f) * turnY;
            if (!dead)
                // Normalize: without it the matrix slowly stops being a pure turn and the hand trembles
                a.HandRot = Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(Quaternion.Slerp(
                    Quaternion.CreateFromRotationMatrix(a.HandRot), Quaternion.CreateFromRotationMatrix(want), 1 - MathF.Exp(-15 * dt))));

            // a long gun is held closer to the body, so the other hand can reach the forend
            Vector3 reach = shotgun && holds ? a.Reach + new Vector3(-x * 0.07f, -0.01f, 0.19f) : a.Reach;
            Vector3 target = Vector3.Transform(reach, eyes);
            Vector3 grip = Vector3.TransformNormal(GripOffset, a.HandRot);
            if (HandLoading)
                target = holds ? Vector3.Transform(new Vector3(x * (shotgun ? 0.11f : 0.06f), shotgun ? -0.09f : -0.13f, shotgun ? -0.34f : -0.38f), eyes)
                    : handAt - Vector3.TransformNormal(new Vector3(0, -0.02f, -0.12f), a.HandRot); // fingertips on the spot
            else if (supports)
            {
                target = gunAt + Vector3.TransformNormal(forend + new Vector3(0, 0, rack * PumpTravel), HeldRot) - grip;
                if (Vector3.Distance(a.Wrist, target) < 0.07f) { a.Wrist = target; a.Speed = Vector3.Zero; }
            }
            else if (holds && aim)
            {
                Vector3 muzzle = Eye + Vector3.TransformNormal(new Vector3(0, -0.17f, -0.13f), turnY);
                target = muzzle - Vector3.TransformNormal(shotgun ? longBore : Bore, chin) - grip;
            }
            // only when the hand is already right by the gun and closing does it settle onto the grip
            else if (!holds && a == Act && !bot.Busy && Holder == null && a.Curl[0] + a.Curl[1] + a.Curl[2] > 0.6f
                && Vector3.Distance(target + grip, gunAt) < 0.2f)
                target = gunAt - grip;
            // holding a long gun, the free side's shoulder comes forward
            Vector3 shoulder = new Vector3(0.2f * x, -0.3f - slump * 0.3f, -0.08f);
            if (a != gunHand) shoulder += new Vector3(-0.07f * x, 0.02f, -0.15f) * stance;
            a.Move(dt, Vector3.Transform(shoulder, body), target,
                Vector3.Transform(new Vector3(0.6f * x, -0.7f, 0), body), dead, 0.76f);
        }

        if (held)
        {
            Vector3 grip = gunHand.Wrist + Vector3.TransformNormal(GripOffset, gunHand.HandRot);
            // settles into the hand, then stays locked to it so it cannot shake
            gunAt = Vector3.Distance(gunAt, grip) < 0.04f ? grip : Vector3.Lerp(gunAt, grip, 30 * dt);
        }
        else if (!bot.Holds)
        {
            gunVel.Y -= 9.8f * dt;
            gunAt += gunVel * dt;
            Vector3 floor = OnTable(gunAt, 0.775f);
            if (floor.Y < 0.02f) floor.Y = 0.02f;
            if (floor.Y > gunAt.Y) { gunAt = floor; gunVel = new Vector3(gunVel.X * 0.9f, gunVel.Y < -0.6f ? -gunVel.Y * 0.25f : 0, gunVel.Z * 0.9f); }
        }
    }

    // the table top: the old rectangle (TableR = 0) or the big round one
    public static float TableR, TableZ = -0.08f;
    public static bool OverTable(float x, float z)
    {
        if (TableR > 0) return x * x + (z - TableZ) * (z - TableZ) < TableR * TableR;
        return x > -0.8f && x < 0.8f && z > -0.64f && z < 0.48f;
    }

    public static Vector3 OnTable(Vector3 p, float height)
    {
        if (OverTable(p.X, p.Z) && p.Y < height) p.Y = height;
        return p;
    }

    public static Matrix4x4 Frame(Vector3 along, Vector3 face)
    {
        Vector3 x = Vector3.Normalize(along);
        Vector3 y = Vector3.Normalize(face - x * Vector3.Dot(face, x));
        Vector3 z = Vector3.Cross(x, y);
        return new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1);
    }

    // carries a bone from its resting place to where the ragdoll has it
    Matrix4x4 Carry(Vector3 from, Vector3 fromAlong, Vector3 fromFace, Vector3 to, Vector3 toAlong, Vector3 toFace)
    {
        return Matrix4x4.CreateTranslation(-from) * Matrix4x4.Transpose(Frame(fromAlong, fromFace))
            * Matrix4x4.CreateScale(scale) * Frame(toAlong, toFace) * Matrix4x4.CreateTranslation(to);
    }

    void DrawArm(Arm a)
    {
        Vector3 shoulder = At("upperarm", a), elbow = At("lowerarm", a), wrist = At("hand", a);
        Vector3 f = Vector3.Normalize(At("middle_01", a) - wrist);
        Vector3 s = At("pinky_01", a) - At("index_01", a);
        s = Vector3.Normalize(s - f * Vector3.Dot(s, f));
        Vector3 palm = Vector3.Cross(f, s) * (a == right ? 1 : -1);
        Vector3 palmNow = Vector3.TransformNormal(-Vector3.UnitY, a.HandRot);

        Matrix4x4 upper = Carry(shoulder, elbow - shoulder, palm, a.Shoulder, a.Elbow - a.Shoulder, a.UpperFace);
        Matrix4x4 lower = Carry(elbow, wrist - elbow, palm, a.Elbow, a.Wrist - a.Elbow, a.LowerFace);
        Matrix4x4 hand = Carry(wrist, f, palm, a.Wrist, Vector3.TransformNormal(-Vector3.UnitZ, a.HandRot), palmNow);

        var delta = new Dictionary<int, Matrix4x4>();
        for (int k = 0; k < 5; k++)
        {
            Matrix4x4 chain = Matrix4x4.Identity;
            for (int j = 1; j <= 3; j++)
            {
                int node = Node(Fingers[k] + "_0" + j, a.Side);
                Vector3 pivot = arms.Global[node].Translation;
                Vector3 next = arms.Global[Array.IndexOf(arms.Parent, node)].Translation;
                Vector3 toward = k == 4 ? Vector3.Normalize(palm + s * 0.7f) : palm;
                Vector3 axis = Vector3.Normalize(Vector3.Cross(Vector3.Normalize(next - pivot), toward));
                float angle = a.Curl[k] * (k == 4 ? 0.6f : 1.35f) + (k == 4 ? 0 : 0.12f);
                chain = Matrix4x4.CreateTranslation(-pivot) * Matrix4x4.CreateFromAxisAngle(axis, angle)
                    * Matrix4x4.CreateTranslation(pivot) * chain;
                delta[node] = chain;
            }
        }

        var skin = new Matrix4x4[arms.Skin.Length];
        var mine = new bool[arms.Skin.Length];
        for (int i = 0; i < skin.Length; i++)
        {
            int node = arms.Skin[i];
            string name = arms.Names[node];
            mine[i] = name.Contains("_" + a.Side + "_");
            Matrix4x4 bone = name.StartsWith("clavicle") || name.StartsWith("upperarm") ? upper : name.StartsWith("lowerarm") ? lower : hand;
            skin[i] = arms.InverseBind[i] * arms.Global[node];
            if (delta.TryGetValue(node, out var d)) skin[i] *= d;
            skin[i] *= bone;
        }

        var pos = new Vector3[arms.Pos.Length];
        var nor = new Vector3[arms.Pos.Length];
        var show = new bool[arms.Pos.Length];
        for (int v = 0; v < pos.Length; v++)
        {
            Matrix4x4 m = new Matrix4x4();
            float best = 0;
            for (int k = 0; k < 4; k++)
            {
                float w = arms.Weights[v * 4 + k];
                if (w == 0) continue;
                int j = arms.Joints[v * 4 + k];
                m += skin[j] * w;
                if (w > best) { best = w; show[v] = mine[j]; }
            }
            pos[v] = Vector3.Transform(arms.Pos[v], m);
            nor[v] = Vector3.TransformNormal(arms.Nor[v], m);
        }
        Gl.glColor3f(1, 1, 1);
        Mesh(arms, pos, nor, show);
    }

    static void Mesh(Glb g, Vector3[] pos, Vector3[] nor, bool[] show)
    {
        Gl.glBindTexture(0x0DE1, g.Texture);
        Gl.glEnable(0x0DE1);
        Gl.glBegin(0x0004);
        for (int t = 0; t < g.Index.Length; t += 3)
        {
            if (show != null && !show[g.Index[t]]) continue;
            for (int c = 0; c < 3; c++)
            {
                int i = g.Index[t + c];
                Gl.glNormal3f(nor[i].X, nor[i].Y, nor[i].Z);
                Gl.glTexCoord2f(g.Uv[i].X, g.Uv[i].Y);
                Gl.glVertex3f(pos[i].X, pos[i].Y, pos[i].Z);
            }
        }
        Gl.glEnd();
        Gl.glDisable(0x0DE1);
        Gl.glBindTexture(0x0DE1, 0);
    }
}
