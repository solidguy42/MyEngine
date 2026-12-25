using System;

// Finds what is under the mouse by shooting an invisible ray from the camera
class Ray
{
    public float[] Start, Dir;

    public Ray(Camera c, int mx, int my, int width, int height)
    {
        double nx = (2.0 * mx / width - 1) * 0.6 * width / height;
        double ny = (1 - 2.0 * my / height) * 0.6;
        double yaw = c.Yaw * Math.PI / 180, pitch = c.Pitch * Math.PI / 180;
        double y = ny * Math.Cos(pitch) + Math.Sin(pitch);
        double z = ny * Math.Sin(pitch) - Math.Cos(pitch);
        Start = new float[] { c.X, c.Y, c.Z };
        Dir = new float[] {
            (float)(nx * Math.Cos(yaw) - z * Math.Sin(yaw)),
            (float)y,
            (float)(nx * Math.Sin(yaw) + z * Math.Cos(yaw)) };
    }

    // Distance to the object, or -1 if the ray misses it
    public float Hit(GameObject o)
    {
        // look at the ray from the box's own point of view, so rotated boxes work
        Vec from = new Vec(Start[0] - o.X, Start[1] - o.Y, Start[2] - o.Z), to = new Vec(Dir[0], Dir[1], Dir[2]);
        float[] start = { from.Dot(o.AxisX), from.Dot(o.AxisY), from.Dot(o.AxisZ) };
        float[] dir = { to.Dot(o.AxisX), to.Dot(o.AxisY), to.Dot(o.AxisZ) };
        float[] size = { o.SizeX, o.SizeY, o.SizeZ };
        float near = 0, far = 10000;
        for (int i = 0; i < 3; i++)
        {
            float a = (-size[i] / 2 - start[i]) / dir[i];
            float b = (size[i] / 2 - start[i]) / dir[i];
            near = Math.Max(near, Math.Min(a, b));
            far = Math.Min(far, Math.Max(a, b));
        }
        return near <= far ? near : -1;
    }
}
