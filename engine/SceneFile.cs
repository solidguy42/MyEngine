using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;

// Writes the scene to a text file and reads it back
static class SceneFile
{
    static readonly CultureInfo C = CultureInfo.InvariantCulture; // always use "." for decimals

    public static void Save(Scene scene, string path)
    {
        List<string> lines = new List<string>();
        foreach (GameObject o in scene.Objects)
            lines.Add(string.Join("\t", new string[] { o.Name,
                o.X.ToString(C), o.Y.ToString(C), o.Z.ToString(C),
                o.SizeX.ToString(C), o.SizeY.ToString(C), o.SizeZ.ToString(C),
                o.Color.ToArgb().ToString(C), o.Material.ToString(C), o.Physics ? "1" : "0", o.OnFire ? "1" : "0", o.Tilt.ToString(C) }));
        File.WriteAllLines(path, lines.ToArray());
    }

    public static List<GameObject> Load(string path)
    {
        List<GameObject> result = new List<GameObject>();
        foreach (string line in File.ReadAllLines(path))
        {
            string[] p = line.Split('\t');
            GameObject o = new GameObject();
            o.Name = p[0];
            o.X = float.Parse(p[1], C); o.Y = float.Parse(p[2], C); o.Z = float.Parse(p[3], C);
            o.SizeX = float.Parse(p[4], C); o.SizeY = float.Parse(p[5], C); o.SizeZ = float.Parse(p[6], C);
            o.Color = Color.FromArgb(int.Parse(p[7], C));
            if (p.Length > 7 + 1) o.Material = int.Parse(p[8], C);
            o.Physics = p.Length > 9 && p[9] == "1";
            o.OnFire = p.Length > 10 && p[10] == "1";
            if (p.Length > 11) o.Tilt = float.Parse(p[11], C);
            o.ResetMotion();
            result.Add(o);
        }
        return result;
    }
}
