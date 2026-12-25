using System;
using System.Numerics;
using System.Windows.Forms;

// Loading by hand: take rounds off the table with the free hand and push them into the gun
partial class Rulet
{
    const int OnTableCount = 6;
    bool wasLoading, carrying, keepGrip;
    float open, pitchBefore;
    Vector3 handAt; // where the fingertips of the free hand should be

    bool ByHand { get { return Options.ReloadKind == 1; } }
    bool HandLoading { get { return range && reloading && ByHand && !dead; } }
    int Loaded { get { int n = 0; foreach (int c in chambers) if (c == 1) n++; return n; } }
    Arm FreeArm { get { return gunHand == right ? left : right; } }

    // how the gun is held while loading: the revolver shows the back of its cylinder, the shotgun its belly
    Matrix4x4 LoadingRot(float x)
    {
        if (shotgun) return Matrix4x4.CreateRotationZ(x * 2.0f) * Look(Vector3.Normalize(new Vector3(-x * 0.8f, 0.25f, -0.55f)));
        return Matrix4x4.CreateRotationZ(x * 0.5f) * Look(Vector3.Normalize(new Vector3(-x * 0.45f, 0.35f, -0.82f)));
    }

    // where the round goes in
    Vector3 LoadPoint
    {
        get
        {
            Vector3 local = shotgun ? new Vector3(0, -0.02f, -0.13f) : new Vector3(0, 0.075f, -0.02f);
            return gunAt + Vector3.TransformNormal(local, HeldRot);
        }
    }

    Vector3 TableSpot(int i)
    {
        float side = -Side(gunHand); // on the free hand's side
        return new Vector3(side * (0.14f + i % 3 * 0.075f), 0.758f, 0.12f + i / 3 * 0.09f);
    }

    // where a point of the room shows on the screen
    Vector2 OnScreen(Vector3 p)
    {
        Matrix4x4.Invert(Camera(1), out Matrix4x4 back);
        Vector3 e = Vector3.Transform(p, back);
        float f = Height / 2f / 0.6f / Math.Max(0.05f, -e.Z);
        return new Vector2(Width / 2f + e.X * f, Height / 2f - e.Y * f);
    }

    // the point under the mouse, so far along the view
    Vector3 UnderMouse(float depth)
    {
        float f = Height / 2f / 0.6f;
        var e = new Vector3((ui.Mouse.X - Width / 2f) / f, (Height / 2f - ui.Mouse.Y) / f, -1) * depth;
        return Vector3.Transform(e, Camera(1));
    }

    void StepHandReload(float dt)
    {
        bool now = HandLoading && page == Page.Play;
        if (now && !wasLoading)
        {
            if (!held) { held = true; gunHand = Act; }
            pitchBefore = pitch; carrying = false; open = 0;
            handAt = FreeArm.Wrist;
            // fired cases fall out as soon as the cylinder opens
            for (int i = 0; i < 6; i++)
                if (chambers[i] == 2)
                {
                    chambers[i] = 0;
                    shells.Add(new Shell { At = LoadPoint, Speed = new Vector3(((float)random.NextDouble() - 0.5f) * 0.5f, 0.2f, 0.3f), Brass = true });
                }
            RuletSound.Play("load", 0.5f);
        }
        if (!now)
        {
            if (wasLoading && !reloading)
            {
                wasLoading = carrying = false; keepGrip = held && !dead; pitch = pitchBefore;
                Array.Clear(FreeArm.Curl, 0, 5);
            }
            if (keepGrip && held) for (int i = 0; i < 3; i++) gunHand.Curl[i] = 1;
            return;
        }
        wasLoading = true;
        open = Math.Min(1, open + dt * 6);
        pitch += (-0.72f - pitch) * Math.Min(1, dt * 8); // look down at the table

        bool down = ui.Down;
        if (ui.Click && !carrying)
            for (int i = 0; i < OnTableCount; i++)
                if (Vector2.Distance(ui.Mouse, OnScreen(TableSpot(i))) < 30 * ui.S) { carrying = true; RuletSound.Play("tick"); break; }
        bool atGun = Vector2.Distance(ui.Mouse, OnScreen(LoadPoint)) < 75 * ui.S;
        if (carrying && !down)
        {
            carrying = false;
            if (atGun)
                for (int i = 0; i < 6; i++)
                {
                    int c = (turns + i) % 6;
                    if (chambers[c] != 0) continue;
                    chambers[c] = 1; RuletSound.Play("load");
                    break;
                }
        }
        if (rightClick && atGun)
            for (int i = 5; i >= 0; i--)
            {
                int c = (turns + i) % 6;
                if (chambers[c] != 1) continue;
                chambers[c] = 0; RuletSound.Play("load", 0.6f);
                shells.Add(new Shell { At = LoadPoint, Speed = new Vector3(0, 0.3f, 0.4f), Brass = !shotgun });
                break;
            }
        ui.Click = false;

        // the free hand follows the mouse: low over the table, rising to the gun as it gets near it
        Matrix4x4.Invert(Camera(1), out Matrix4x4 back);
        float gunDepth = -Vector3.Transform(LoadPoint, back).Z;
        float near = Math.Clamp(1 - (Vector2.Distance(ui.Mouse, OnScreen(LoadPoint)) - 60 * ui.S) / (250 * ui.S), 0, 1);
        Vector3 ray = UnderMouse(1) - Eye;
        float tableDepth = ray.Y < -0.05f ? Math.Clamp((0.79f - Eye.Y) / ray.Y, 0.3f, 0.8f) : 0.55f;
        handAt = UnderMouse(tableDepth + (gunDepth - tableDepth) * near);

        for (int i = 0; i < 5; i++)
        {
            gunHand.Curl[i] = i < 3 ? 1 : i == 3 ? 0.2f : 0.6f;
            FreeArm.Curl[i] += Math.Clamp((i >= 3 ? (carrying ? 0.55f : 0.25f) : 0.75f) - FreeArm.Curl[i], -dt * 6, dt * 6);
        }
    }

    // one cartridge or shell lying along a direction
    void RoundAt(Vector3 at, Matrix4x4 turn, bool brass)
    {
        Gl.glPushMatrix();
        Gl.glTranslatef(at.X, at.Y, at.Z);
        Gl.glMultMatrixf(new[] { turn.M11, turn.M12, turn.M13, 0, turn.M21, turn.M22, turn.M23, 0, turn.M31, turn.M32, turn.M33, 0, 0, 0, 0, 1 });
        if (shotgun && !brass)
        {
            Box(0, 0, -0.006f, 0.022f, 0.022f, 0.045f, 0.6f, 0.07f, 0.05f);
            Box(0, 0, 0.022f, 0.024f, 0.024f, 0.012f, 0.78f, 0.58f, 0.2f);
        }
        else
        {
            Box(0, 0, 0.004f, 0.012f, 0.012f, 0.03f, 0.78f, 0.58f, 0.2f);
            Box(0, 0, -0.015f, 0.009f, 0.009f, 0.01f, 0.6f, 0.35f, 0.22f);
        }
        Gl.glPopMatrix();
    }

    void DrawRounds()
    {
        if (!HandLoading) return;
        for (int i = 0; i < OnTableCount; i++)
            RoundAt(TableSpot(i), Matrix4x4.CreateRotationY(0.4f * MathF.Sin(i * 2.7f)), false);
        if (!carrying) return;
        Arm a = FreeArm;
        Vector3 tips = a.Wrist + Vector3.TransformNormal(new Vector3(0, -0.02f, -0.12f), a.HandRot);
        RoundAt(tips, HeldRot, false);
    }

    // the loaded chambers, seen on the back of the open cylinder
    void DrawChambers(Matrix4x4 cylinderPlace)
    {
        Vector3 low = new Vector3(float.MaxValue), high = new Vector3(float.MinValue);
        for (int i = 0; i < gun.Pos.Length; i++)
            if (part[i] == 1) { low = Vector3.Min(low, gun.Pos[i]); high = Vector3.Max(high, gun.Pos[i]); }
        float r = (high.Y - low.Y) * 0.3f, x = high.X + 0.001f, middle = (low.Y + high.Y) / 2;
        Gl.glBegin(0x0004);
        for (int c = 0; c < 6; c++)
        {
            float a = -c * Notch;
            Vector3 at = new Vector3(x, middle + MathF.Cos(a) * r, MathF.Sin(a) * r);
            if (chambers[c] == 1) Gl.glColor3f(0.95f, 0.72f, 0.25f); else Gl.glColor3f(0.03f, 0.03f, 0.03f);
            for (int k = 0; k < 8; k++)
            {
                Vector3 P(int n) { return Vector3.Transform(at + new Vector3(0, MathF.Cos(n * MathF.Tau / 8), MathF.Sin(n * MathF.Tau / 8)) * r * 0.42f, cylinderPlace); }
                Vector3 m = Vector3.Transform(at, cylinderPlace), p = P(k), q = P(k + 1);
                Gl.glVertex3f(m.X, m.Y, m.Z); Gl.glVertex3f(p.X, p.Y, p.Z); Gl.glVertex3f(q.X, q.Y, q.Z);
            }
        }
        Gl.glEnd();
    }
}
