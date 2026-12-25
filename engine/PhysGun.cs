using System;

// Garry's Mod style physics gun: grab, carry, rotate, throw and freeze boxes
class PhysGun
{
    public GameObject Held;
    float distance;

    public void Grab(Scene scene, Ray ray)
    {
        float best = 40;
        foreach (GameObject o in scene.Objects)
        {
            float d = ray.Hit(o);
            if (d >= 0 && d < best && o.Material != 5) { Held = o; best = d; }
        }
        if (Held != null && (Held.Name == "Baseplate" || Held.IsBeach || Held.IsGrass)) Held = null; // ground stays put
        if (Held == null) return;
        distance = Math.Max(2, new Vec(Held.X - ray.Start[0], Held.Y - ray.Start[1], Held.Z - ray.Start[2]).Length);
        Held.Physics = true;
        Wake(scene);
    }

    static void Wake(Scene scene) { foreach (GameObject o in scene.Objects) o.Still = 0; }

    public void Scroll(int steps) { distance = Math.Max(2, Math.Min(30, distance + steps)); }

    // The box is pulled by its speed, so it still collides with things on the way
    public void Step(Scene scene, Ray ray, bool rotateY, bool rotateX)
    {
        if (Held == null) return;
        if (!scene.Objects.Contains(Held)) { Held = null; return; } // burned away
        Vec aim = new Vec(ray.Dir[0], ray.Dir[1], ray.Dir[2]).Unit;
        Vec target = new Vec(ray.Start[0], ray.Start[1], ray.Start[2]) + aim * distance;
        Vec v = (target - new Vec(Held.X, Held.Y, Held.Z)) * 12;
        if (v.Length > 18) v = v.Unit * 18;
        Held.VX = v.X; Held.VY = v.Y; Held.VZ = v.Z;
        Vec right = aim.Cross(new Vec(0, 1, 0)).Unit;
        Held.W = rotateY ? new Vec(0, 2, 0) : rotateX ? right * 2 : Held.W * 0.85f;
        Held.Still = 0;
    }

    public void Release(Scene scene) { Held = null; Wake(scene); }

    public void Throw(Scene scene, float[] dir)
    {
        if (Held == null) return;
        Vec v = new Vec(dir[0], dir[1], dir[2]).Unit * 22;
        Held.VX = v.X; Held.VY = v.Y; Held.VZ = v.Z;
        Release(scene);
    }

    // Frozen boxes hang in the air until you grab them again
    public void Freeze(Scene scene)
    {
        if (Held == null) return;
        Held.Physics = false;
        Held.VX = Held.VY = Held.VZ = 0;
        Held.W = new Vec();
        Release(scene);
    }
}
