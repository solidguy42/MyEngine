using System;
using System.Windows.Forms;

// The character you control in Play mode: walking, gravity, jumping, collision
class Player
{
    public float X, Y, Z; // Y is where the feet are
    float speedY;
    bool onGround;
    Scene scene;

    public Player(Scene s) { scene = s; Respawn(); }

    void Respawn()
    {
        X = 0; Z = 8; speedY = 0; Y = 0;
        foreach (GameObject o in scene.Objects)
            if (Overlaps(o, X, o.Y - o.HalfY, Z)) Y = Math.Max(Y, o.TopAt(X, Z));
    }

    // Would a player standing at this spot be inside the object?
    static bool Overlaps(GameObject o, float x, float y, float z)
    {
        if (o.Material == 5 || o.IsGrass) return false; // you can walk into water and grass
        const float r = 0.3f, height = 1.8f;
        return Math.Abs(x - o.X) < o.HalfX + r && Math.Abs(z - o.Z) < o.HalfZ + r
            && y < o.TopAt(x, z) - 0.001f && y + height > o.Y - o.HalfY;
    }

    GameObject Blocker(float x, float y, float z)
    {
        GameObject hit = null;
        foreach (GameObject o in scene.Objects)
            if (Overlaps(o, x, y, z) && (hit == null || o.TopAt(x, z) > hit.TopAt(x, z))) hit = o;
        return hit;
    }

    public void Step(Input input, float yaw, float seconds)
    {
        for (float left = seconds; left > 0; left -= 0.02f) Small(input, yaw, Math.Min(left, 0.02f));
    }

    void Small(Input input, float yaw, float t)
    {
        float sin = (float)Math.Sin(yaw * Math.PI / 180), cos = (float)Math.Cos(yaw * Math.PI / 180);
        float forward = (input.Down(Keys.W) ? 1 : 0) - (input.Down(Keys.S) ? 1 : 0);
        float side = (input.Down(Keys.D) ? 1 : 0) - (input.Down(Keys.A) ? 1 : 0);
        float speed = (input.Down(Keys.ShiftKey) ? 10 : 6) * t;
        if (Water() != null) speed *= 0.6f;
        Walk((sin * forward + cos * side) * speed, 0);
        Walk(0, (-cos * forward + sin * side) * speed);

        GameObject water = Water();
        if (water != null) // swimming
        {
            bool nearTop = Y + 1.3f > water.Y + water.SizeY / 2;
            if (input.Down(Keys.Space) && nearTop) speedY = 6; // hop out
            else speedY += ((input.Down(Keys.Space) ? 3.5f : -1.2f) - speedY) * Math.Min(1, 6 * t);
        }
        else
        {
            if (onGround && input.Down(Keys.Space)) speedY = 8;
            speedY = Math.Max(-30, speedY - 22 * t);
        }
        float next = Y + speedY * t;
        GameObject hit = Blocker(X, next, Z);
        onGround = false;
        if (hit == null) Y = next;
        else
        {
            if (speedY < 0) { Y = hit.TopAt(X, Z); onGround = true; }
            speedY = 0;
        }
        if (Y < -30) Respawn(); // fell off the map
    }

    // Water that reaches at least up to the player's waist
    GameObject Water()
    {
        foreach (GameObject w in scene.Objects)
            if (w.Material == 5 && Math.Abs(X - w.X) < w.SizeX / 2 && Math.Abs(Z - w.Z) < w.SizeZ / 2
                && Y + 0.9f < w.Y + w.SizeY / 2 && Y + 1.8f > w.Y - w.SizeY / 2) return w;
        return null;
    }

    void Walk(float dx, float dz)
    {
        GameObject hit = Blocker(X + dx, Y, Z + dz);
        if (hit != null && Blocker(X, Y, Z) == null) // if something fell on us, we can still walk out
        {
            if (hit.Physics && hit.Y + hit.HalfY - Y > 0.55f) // push it, at hand height so tall things tip over
            {
                Vec way = new Vec(dx, 0, dz).Unit;
                float mass = Physics.Density(hit) * hit.SizeX * hit.SizeY * hit.SizeZ;
                float along = hit.VX * way.X + hit.VZ * way.Z;
                if (along < 2.5f)
                    Physics.Push(hit, new Vec(hit.X, Math.Min(Y + 1.2f, hit.Y + hit.HalfY), hit.Z), way * Math.Min(mass * (2.5f - along), 4));
            }
            float top = hit.TopAt(X + dx, Z + dz); // small steps are climbed like stairs
            if (!onGround || top - Y > 0.55f || Blocker(X + dx, top, Z + dz) != null) return;
            Y = top;
        }
        X += dx;
        Z += dz;
    }
}
