using System;
using System.Collections.Generic;
using System.Drawing;

// One thing in the world
class GameObject
{
    public string Name;
    public float X, Y, Z;
    public bool Physics, OnFire;
    public float BurnTime;
    public float VX, VY, VZ;
    public int Material; // 0 plastic, 1 grass, 2 wood, 3 stone, 4 sand, 5 water
    public float SizeX = 1, SizeY = 1, SizeZ = 1;
    public Color Color = Color.Gray;
    public float Tilt; // degrees, used for sloped ground
    public Vec W; // spin
    public float Still; // seconds without moving (then it sleeps)
    public Vec AxisX = new Vec(1, 0, 0), AxisY = new Vec(0, 1, 0), AxisZ = new Vec(0, 0, 1);

    public void ResetMotion()
    {
        AxisX = new Vec(1, 0, 0); AxisY = new Vec(0, 1, 0); AxisZ = new Vec(0, 0, 1);
        float c = (float)Math.Cos(Tilt * Math.PI / 180), s = (float)Math.Sin(Tilt * Math.PI / 180);
        AxisY = new Vec(0, c, s); AxisZ = new Vec(0, -s, c);
        W = new Vec(); Still = 0; VX = VY = VZ = 0;
    }

    // Half size of the straight box that surrounds the rotated one
    public float HalfX { get { return (Math.Abs(AxisX.X) * SizeX + Math.Abs(AxisY.X) * SizeY + Math.Abs(AxisZ.X) * SizeZ) / 2; } }
    public float HalfY { get { return (Math.Abs(AxisX.Y) * SizeX + Math.Abs(AxisY.Y) * SizeY + Math.Abs(AxisZ.Y) * SizeZ) / 2; } }
    public float HalfZ { get { return (Math.Abs(AxisX.Z) * SizeX + Math.Abs(AxisY.Z) * SizeY + Math.Abs(AxisZ.Z) * SizeZ) / 2; } }

    // Height of the top surface at a spot (follows the slope)
    public float TopAt(float x, float z)
    {
        if (Tilt == 0) return Y + HalfY;
        float cx = X + AxisY.X * SizeY / 2, cy = Y + AxisY.Y * SizeY / 2, cz = Z + AxisY.Z * SizeY / 2;
        float bend = IsBeach ? Coast(x) : 0; // bays and points along the shore
        float top = cy - (AxisY.X * (x - cx) + AxisY.Z * (z + bend - cz)) / AxisY.Y;
        top = Math.Min(top, Y + HalfY);
        return IsBeach ? top + Dune(x, z, top) + Hill(x, z) : top;
    }

    public bool IsCar { get { return Name != null && Name.StartsWith("Car "); } }

    public bool IsGrass { get { return Name != null && Name.StartsWith("Grass"); } } // you walk through it

    public bool IsBeach { get { return Material == 4 && Tilt != 0 && SizeX > 20 && SizeZ > 20; } }

    public static float Coast(float x)
    {
        return (float)(3.2 * Math.Sin(x * 0.11 + 0.6) + 1.3 * Math.Sin(x * 0.29 + 2.1) + 0.35 * Math.Sin(x * 0.83));
    }

    static float Rise(float from, float to, float v)
    {
        float t = Math.Max(0, Math.Min(1, (v - from) / (to - from)));
        return t * t * (3 - 2 * t);
    }

    // Rolling hills behind the beach and higher headlands at both ends
    public static float Hill(float x, float z)
    {
        float back = (float)(2.3 + 1.6 * Math.Sin(x * 0.085 + 1.2) * Math.Cos(x * 0.031) + 0.5 * Math.Sin(x * 0.21 + z * 0.17));
        return Rise(8, 27, z) * back + Rise(30, 60, Math.Abs(x)) * Rise(-2, 16, z) * 2.8f;
    }

    // Soft bumps in the dry sand, fading out toward the water
    public static float Dune(float x, float z, float height)
    {
        float amount = Math.Max(0, Math.Min(1, (height - 0.15f) / 0.9f));
        return amount * (float)(0.22 + 0.22 * Math.Sin(x * 0.23 + 2 * Math.Sin(z * 0.19)) * Math.Sin(z * 0.41 + x * 0.09) + 0.05 * Math.Sin(x * 1.1 + z * 0.8));
    }

    public Vec Corner(int i, float scale)
    {
        return new Vec(X, Y, Z) + AxisX * (((i & 1) == 0 ? -0.5f : 0.5f) * SizeX * scale)
            + AxisY * (((i & 2) == 0 ? -0.5f : 0.5f) * SizeY * scale)
            + AxisZ * (((i & 4) == 0 ? -0.5f : 0.5f) * SizeZ * scale);
    }

    public override string ToString() { return Name; }
}

// All things in the world
class Scene
{
    public List<GameObject> Objects = new List<GameObject>();

    public GameObject Selected;

    public GameObject Add(string name, float x, float y, float z, float sx, float sy, float sz, Color color)
    {
        GameObject o = new GameObject();
        o.Name = name; o.X = x; o.Y = y; o.Z = z;
        o.SizeX = sx; o.SizeY = sy; o.SizeZ = sz; o.Color = color;
        Objects.Add(o);
        return o;
    }

    // Water is see-through, so it must be drawn after everything solid
    public void Draw(bool includeWater)
    {
        groundPass = false;
        shadowPass = !includeWater;
        DrawOnly(false);
        if (!includeWater) return; // shadows: the big ground only receives them
        if (BeforeWater != null) BeforeWater();
        groundPass = true;
        DrawOnly(false);
        groundPass = false;
        if (BeforeWater != null) BeforeWater();
        Gl.glEnable(0x0BE2);
        Gl.glBlendFunc(0x0302, 0x0303);
        if (WaterShader != null) WaterShader.Use();
        DrawOnly(true);
        Gl.glDisable(0x0BE2);
    }

    public Shader WaterShader;
    bool groundPass, shadowPass;
    public Action BeforeWater;

    void DrawOnly(bool water)
    {
        if (!water && !groundPass && Objects.Exists(o => o.IsBeach)) Scenery.Draw(shadowPass);
        foreach (GameObject o in Objects)
        {
            if ((o.Material == 5) != water) continue;
            bool ground = !water && o.SizeX > 20 && o.SizeZ > 20;
            if (ground != groundPass) continue;
            float shine = o == Selected ? 0.6f : 0;
            if (o.IsBeach)
            {
                Gl.glColor4f(o.Color.R / 255f + shine, o.Color.G / 255f + shine, o.Color.B / 255f + shine, 0.4f);
                Textures.Use(4);
                Shapes.Beach(o); // already in world coordinates
                continue;
            }
            Gl.glPushMatrix();
            Gl.glTranslatef(o.X, o.Y, o.Z);
            Gl.glMultMatrixf(new float[] { o.AxisX.X, o.AxisX.Y, o.AxisX.Z, 0, o.AxisY.X, o.AxisY.Y, o.AxisY.Z, 0,
                o.AxisZ.X, o.AxisZ.Y, o.AxisZ.Z, 0, 0, 0, 0, 1 });
            if (o.IsCar) // the meshes are already in meters
            {
                CarModel.Draw(o.Name.StartsWith("Car wheel"), o.Color, o == Selected ? 0.3f : 0);
                Gl.glPopMatrix();
                continue;
            }
            Gl.glScalef(o.SizeX, o.SizeY, o.SizeZ);
            float glow = o == Selected ? 0.6f : 0; // selected object looks brighter
            Gl.glColor4f(o.Color.R / 255f + glow, o.Color.G / 255f + glow, o.Color.B / 255f + glow, o.Name.StartsWith("Palm") ? 0.6f : o.Name.StartsWith("Rock") ? 0.8f : o.IsGrass ? 0.9f : o.Material / 10f);
            Textures.Use(o.Material);
            if (water) Shapes.Water(); else if (o.Name.StartsWith("Palm")) Model.Draw(shadowPass); else if (o.Name.StartsWith("Rock")) Nature.Rock(o.Name); else if (o.IsGrass) Nature.Grass(o.Name); else Shapes.Cube();
            Gl.glPopMatrix();
        }
    }
}
