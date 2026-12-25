using System;
using System.IO;
using System.Text;

// Loads a small program that runs on the graphics card
class Shader
{
    uint program;

    public Shader(string vertexFile, string fragmentFile)
    {
        program = Gl.CreateProgram();
        Add(0x8B31, vertexFile);
        Add(0x8B30, fragmentFile);
        Gl.LinkProgram(program);
        int ok;
        Gl.GetProgramiv(program, 0x8B82, out ok);
        if (ok == 0)
        {
            StringBuilder log = new StringBuilder(2000);
            Gl.GetProgramLog(program, 2000, IntPtr.Zero, log);
            throw new Exception("Shader link error: " + log);
        }
    }

    void Add(uint type, string file)
    {
        uint shader = Gl.CreateShader(type);
        Gl.ShaderSource(shader, 1, new string[] { File.ReadAllText(file) }, null);
        Gl.CompileShader(shader);
        int ok;
        Gl.GetShaderiv(shader, 0x8B81, out ok);
        if (ok == 0)
        {
            StringBuilder log = new StringBuilder(2000);
            Gl.GetShaderLog(shader, 2000, IntPtr.Zero, log);
            throw new Exception(file + ": " + log);
        }
        Gl.AttachShader(program, shader);
    }

    public void Set(string name, int value) { Gl.Uniform1i(Gl.GetUniformLocation(program, name), value); }

    public void Use() { Gl.UseProgram(program); }
}
