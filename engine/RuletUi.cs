using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Numerics;
using System.Runtime.InteropServices;

// Flat drawing on top of the 3D picture: text, boxes, animated buttons
class Ui
{
    public float W, H, S = 1; // screen size, and how much bigger than a 720p screen it is
    public Vector2 Mouse;
    public bool Click, Down;
    uint font;
    float dt;
    Dictionary<string, float> glow = new Dictionary<string, float>();

    public void Load()
    {
        using var map = new Bitmap(16 * 32, 6 * 48, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(map))
        using (Font f = new Font("Consolas", 34, FontStyle.Bold, GraphicsUnit.Pixel))
        {
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            for (int c = 32; c < 127; c++)
                g.DrawString(((char)c).ToString(), f, Brushes.White, (c - 32) % 16 * 32 + 1, (c - 32) / 16 * 48 + 4, StringFormat.GenericTypographic);
        }
        BitmapData d = map.LockBits(new Rectangle(0, 0, map.Width, map.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        Gl.glGenTextures(1, out font);
        Gl.glBindTexture(0x0DE1, font);
        Gl.glTexImage2D(0x0DE1, 0, 0x8058, map.Width, map.Height, 0, 0x80E1, 0x1401, d.Scan0);
        map.UnlockBits(d);
        Gl.glTexParameteri(0x0DE1, 0x2801, 0x2601);
        Gl.glTexParameteri(0x0DE1, 0x2800, 0x2601);
        Gl.glBindTexture(0x0DE1, 0);
    }

    public void Begin(int width, int height, float seconds)
    {
        W = width; H = height; S = Math.Max(0.6f, height / 720f); dt = seconds;
        Gl.glMatrixMode(0x1701); Gl.glLoadIdentity(); Gl.glOrtho(0, W, H, 0, -1, 1);
        Gl.glMatrixMode(0x1700); Gl.glLoadIdentity();
        Gl.glDisable(0x0B71); Gl.glDisable(0x0B50);
        Gl.glEnable(0x0BE2); Gl.glBlendFunc(0x0302, 0x0303);
    }

    public void End()
    {
        Gl.glDisable(0x0BE2); Gl.glEnable(0x0B71);
        Click = false;
    }

    public void Rect(float x, float y, float w, float h, float r, float g, float b, float a)
    {
        Gl.glColor4f(r, g, b, a);
        Gl.glBegin(0x0007);
        Gl.glVertex3f(x, y, 0); Gl.glVertex3f(x + w, y, 0); Gl.glVertex3f(x + w, y + h, 0); Gl.glVertex3f(x, y + h, 0);
        Gl.glEnd();
    }

    public void Circle(float x, float y, float radius, float r, float g, float b, float a)
    {
        Gl.glColor4f(r, g, b, a);
        Gl.glBegin(0x0006);
        Gl.glVertex3f(x, y, 0);
        for (int i = 0; i <= 24; i++) Gl.glVertex3f(x + MathF.Cos(i * MathF.Tau / 24) * radius, y + MathF.Sin(i * MathF.Tau / 24) * radius, 0);
        Gl.glEnd();
    }

    // darkens the edges of the screen (or colours them red)
    public void Vignette(float r, float a)
    {
        float e = H * 0.3f;
        void Side(Vector2 o1, Vector2 o2, Vector2 i2, Vector2 i1)
        {
            Gl.glColor4f(r, 0, 0, a); Gl.glVertex3f(o1.X, o1.Y, 0); Gl.glVertex3f(o2.X, o2.Y, 0);
            Gl.glColor4f(r, 0, 0, 0); Gl.glVertex3f(i2.X, i2.Y, 0); Gl.glVertex3f(i1.X, i1.Y, 0);
        }
        Gl.glBegin(0x0007);
        Side(new(0, 0), new(W, 0), new(W - e, e), new(e, e));
        Side(new(W, 0), new(W, H), new(W - e, H - e), new(W - e, e));
        Side(new(W, H), new(0, H), new(e, H - e), new(W - e, H - e));
        Side(new(0, H), new(0, 0), new(e, e), new(e, H - e));
        Gl.glEnd();
    }

    public float Width(string text, float size) { return text.Length * size * 0.56f; }

    // align: 0 left, 0.5 centre, 1 right
    public void Text(string text, float x, float y, float size, float r, float g, float b, float a = 1, float align = 0.5f)
    {
        x -= Width(text, size) * align;
        float k = size / 34;
        Gl.glEnable(0x0DE1); Gl.glBindTexture(0x0DE1, font);
        for (int pass = 0; pass < 2; pass++) // first a shadow, then the letters
        {
            float off = pass == 0 ? Math.Max(1, size / 14) : 0;
            if (pass == 0) Gl.glColor4f(0, 0, 0, a * 0.8f); else Gl.glColor4f(r, g, b, a);
            Gl.glBegin(0x0007);
            float at = x + off;
            foreach (char letter in text)
            {
                int c = letter < 32 || letter > 126 ? '?' - 32 : letter - 32;
                float u = c % 16 / 16f, v = c / 16 / 6f, w = 22 * k, h = 48 * k, top = y + off - h / 2;
                Gl.glTexCoord2f(u, v); Gl.glVertex3f(at, top, 0);
                Gl.glTexCoord2f(u + 22 / 512f, v); Gl.glVertex3f(at + w, top, 0);
                Gl.glTexCoord2f(u + 22 / 512f, v + 1 / 6f); Gl.glVertex3f(at + w, top + h, 0);
                Gl.glTexCoord2f(u, v + 1 / 6f); Gl.glVertex3f(at, top + h, 0);
                at += size * 0.56f;
            }
            Gl.glEnd();
        }
        Gl.glBindTexture(0x0DE1, 0); Gl.glDisable(0x0DE1);
    }

    public bool Over(float x, float y, float w, float h) { return Mouse.X >= x && Mouse.X <= x + w && Mouse.Y >= y && Mouse.Y <= y + h; }

    // slides in when the screen opens, lights up and grows under the mouse
    public bool Button(string id, string text, float cx, float cy, float w, float h, float age, int order)
    {
        float appear = Math.Clamp(age * 3.5f - order * 0.25f, 0, 1);
        appear = 1 - (1 - appear) * (1 - appear) * (1 - appear);
        bool over = appear > 0.9f && Over(cx - w / 2, cy - h / 2, w, h);
        glow.TryGetValue(id, out float g);
        if (over && g == 0) RuletSound.Play("hover", 0.7f);
        g = over ? Math.Min(1, g + dt * 8 + 0.001f) : Math.Max(0, g - dt * 6);
        glow[id] = g;
        float x = cx - (1 - appear) * 260 * S, grow = 1 + g * 0.06f;
        Rect(x - w * grow / 2, cy - h * grow / 2, w * grow, h * grow, 0.05f + g * 0.35f, 0.04f, 0.04f, (0.75f + g * 0.2f) * appear);
        Rect(x - w * grow / 2, cy - h * grow / 2, (3 + g * 8) * S, h * grow, 0.8f, 0.12f, 0.1f, appear);
        Text(text, x, cy, h * 0.5f * grow, 0.85f + g * 0.15f, 0.82f + g * 0.18f, 0.78f + g * 0.22f, appear);
        if (over && Click) { Click = false; RuletSound.Play("select"); return true; }
        return false;
    }
}

// The line at the bottom that types itself out
class Subtitle
{
    string text = "";
    float shown, hold, age;
    int ticked;

    public void Clear() { text = ""; shown = hold = 0; ticked = 0; }

    // important lines stay for a while, the standing hints wait for them
    public void Say(string line, float keep = 0)
    {
        if (keep == 0 && hold > 0 || line == text) return;
        text = line; shown = 0; ticked = 0; hold = keep; age = 0;
    }

    public void Draw(Ui ui, float dt)
    {
        hold = Math.Max(0, hold - dt); age += dt;
        shown = Math.Min(text.Length, shown + dt * 45);
        int n = (int)shown;
        if (n / 3 > ticked && n <= text.Length) { ticked = n / 3; RuletSound.Play("type", 0.5f); }
        if (text.Length == 0) return;
        float size = 22 * ui.S;
        size = Math.Min(size, ui.W * 0.94f / (text.Length * 0.56f));
        float full = ui.Width(text, size), y = ui.H - 54 * ui.S, left = (ui.W - full) / 2;
        ui.Rect(left - 18 * ui.S, y - size, full + 36 * ui.S, size * 2, 0, 0, 0, 0.6f * Math.Min(1, age * 6));
        string part = text.Substring(0, n);
        ui.Text(part, left, y, size, 0.95f, 0.92f, 0.85f, 1, 0);
        if (n < text.Length || (int)(age * 3) % 2 == 0) ui.Rect(left + ui.Width(part, size) + 3, y - size * 0.45f, size * 0.45f, size * 0.9f, 0.8f, 0.15f, 0.1f, 0.9f);
    }
}
