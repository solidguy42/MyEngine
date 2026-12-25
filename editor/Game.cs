using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Windows.Forms;

// The exported game: no editor, just a start menu and full-window play
static class Game
{
    public static void Run()
    {
        string level = Path.Combine(Application.StartupPath, "level.scene");
        Directory.SetCurrentDirectory(Application.StartupPath);

        Form menu = new Form { Text = "My Game", ClientSize = new Size(320, 190), StartPosition = FormStartPosition.CenterScreen };
        TextBox ip = new TextBox { Left = 20, Top = 120, Width = 280 };
        bool start = false;
        Action<string, int, Action> button = (text, top, act) =>
        {
            Button b = new Button { Text = text, Left = 20, Top = top, Width = 280, Height = 35 };
            b.Click += (s, e) =>
            {
                try { act(); start = true; menu.Close(); }
                catch (Exception ex) { MessageBox.Show(ex.Message, "Connection failed"); }
            };
            menu.Controls.Add(b);
        };
        button("Play alone", 15, () => { });
        string title = "My Game  |  Esc: quit";
        button("Host (online)", 60, () =>
        {
            string code = Net.Host();
            title += "  |  Room: " + code;
            Clipboard.SetText(code);
            MessageBox.Show("Room code (copied): " + code + "\nSend it to your friend.");
        });
        button("Join the room code below", 145, () => Net.Join(ip.Text));
        menu.Controls.Add(ip);
        Application.Run(menu);
        if (!start) return;

        Form window = new Form { Text = title, WindowState = FormWindowState.Maximized };
        SceneView view = new SceneView { GameMode = true, Dock = DockStyle.Fill };
        window.Controls.Add(view);
        view.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) window.Close(); };
        window.Shown += (s, e) =>
        {
            foreach (GameObject o in SceneFile.Load(level)) view.Scene.Objects.Add(o);
            view.Focus();
            view.Play();
        };
        Application.Run(window);
    }

    // Makes a folder on the Desktop that runs on any Windows PC
    public static string Export(Scene scene)
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "MyGame");
        Directory.CreateDirectory(folder);
        foreach (string sub in new string[] { "shaders", "textures", "sounds", "models/palm", "models/car", "models/world" })
        {
            Directory.CreateDirectory(Path.Combine(folder, sub));
            foreach (string file in Directory.GetFiles(sub))
                File.Copy(file, Path.Combine(folder, sub, Path.GetFileName(file)), true);
        }
        File.Copy(Application.ExecutablePath, Path.Combine(folder, "game.exe"), true);
        SceneFile.Save(scene, Path.Combine(folder, "level.scene"));
        File.WriteAllText(Path.Combine(folder, "run.bat"), "@echo off\r\ncd /d \"%~dp0\"\r\nstart \"\" game.exe -game\r\n");
        return folder;
    }
}
