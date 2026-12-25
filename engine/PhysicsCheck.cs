using System;
using System.IO;
using JoltPhysicsSharp;

static class PhysicsCheck
{
    static string status;
    public static string Status
    {
        get
        {
            if (status != null) return status;
            try { status = Foundation.Init() ? "Jolt OK" : "Jolt BASLAMADI"; }
            catch (Exception ex) { status = "Jolt HATA: " + ex.Message; }
            return status;
        }
    }

    public static void Fail(Exception ex)
    {
        File.WriteAllText("jolt_hata.txt", ex.ToString());
        status = "Jolt HATA (jolt_hata.txt)";
    }
}
