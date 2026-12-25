using System;

// Time of day: where the sun (or moon) is and what colors the light has
static class SkyTime
{
    public static float Hour = 17.3f;
    public static bool Running = true;

    // daylight (05:30-18:30) takes about 16 minutes, the night about 3
    public static void Advance(float seconds)
    {
        if (!Running) return;
        bool day = Hour > 5.5f && Hour < 18.5f;
        Hour = (Hour + seconds / (day ? 75f : 16f)) % 24;
    }

    public static float[] LightDir
    {
        get
        {
            double a = (Hour - 6) / 12 * Math.PI;
            double x = Math.Cos(a) * 0.8, y = Math.Sin(a) * 0.85, z = -0.55;
            if (y < 0) { x = -x; y = -y; } // at night the moon takes over
            y = Math.Max(y, 0.08);
            double l = Math.Sqrt(x * x + y * y + z * z);
            return new float[] { (float)(x / l), (float)(y / l), (float)(z / l), 0 };
        }
    }

    static float Clamp(double v) { return (float)Math.Max(0, Math.Min(1, v)); }

    static float[] Blend(float day, float noon, float[] night, float[] low, float[] high)
    {
        float[] c = new float[] { 0, 0, 0, 1 };
        for (int i = 0; i < 3; i++)
        {
            float lit = low[i] + (high[i] - low[i]) * noon;
            c[i] = night[i] + (lit - night[i]) * day;
        }
        return c;
    }

    // Hands the colors to every shader through two unused light slots
    public static void Apply()
    {
        double height = Math.Sin((Hour - 6) / 12 * Math.PI);
        float day = Clamp((height + 0.15) / 0.3), noon = Clamp(height / 0.6);
        float fade = Clamp(Math.Abs(height) * 6 + 0.15);
        float[] sun = height > 0 ? Blend(1, noon, new float[3], new float[] { 5f, 2.1f, 0.6f }, new float[] { 3.6f, 3.3f, 2.9f })
                                 : new float[] { 0.12f, 0.18f, 0.35f, 1 };
        for (int i = 0; i < 3; i++) sun[i] *= fade;
        Gl.glLightfv(0x4006, 0x1200, LightDir);
        Gl.glLightfv(0x4006, 0x1201, sun);
        Gl.glLightfv(0x4006, 0x1202, Blend(day, noon, new float[] { 0.012f, 0.02f, 0.045f }, new float[] { 0.8f, 0.36f, 0.15f }, new float[] { 0.5f, 0.66f, 0.85f }));
        Gl.glLightfv(0x4007, 0x1200, Blend(day, noon, new float[] { 0.003f, 0.006f, 0.02f }, new float[] { 0.08f, 0.13f, 0.27f }, new float[] { 0.1f, 0.26f, 0.65f }));
    }

    // Where the sun is on the screen (for the light shafts)
    public static void SunOnScreen(Camera c, int width, int height)
    {
        float[] s = LightDir;
        double yaw = c.Yaw * Math.PI / 180, pitch = c.Pitch * Math.PI / 180;
        double side = s[0] * Math.Cos(yaw) + s[2] * Math.Sin(yaw);
        double flat = s[0] * Math.Sin(yaw) - s[2] * Math.Cos(yaw);
        double depth = flat * Math.Cos(pitch) + s[1] * Math.Sin(pitch), up = s[1] * Math.Cos(pitch) - flat * Math.Sin(pitch);
        bool seen = depth > 0.2 && Math.Sin((Hour - 6) / 12 * Math.PI) > -0.05;
        float x = seen ? (float)(0.5 + side / depth * 0.1 / 0.12 * height / width) : 0;
        float y = seen ? (float)(0.5 + up / depth * 0.1 / 0.12) : 0;
        Gl.glLightfv(0x4007, 0x1201, new float[] { x, y, seen ? Clamp((depth - 0.2) * 2) : 0, 1 });
    }
}
