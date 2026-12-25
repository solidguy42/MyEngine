using Timer = System.Windows.Forms.Timer;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

class EditorWindow : Form
{
    SceneView view = new SceneView();
    ListBox list = new ListBox();
    FlowLayoutPanel props = new FlowLayoutPanel();
    NumericUpDown[] boxes = new NumericUpDown[6];
    ComboBox material = new ComboBox();
    CheckBox physics = new CheckBox();
    CheckBox burning = new CheckBox();
    bool loading;
    int count;

    EditorWindow()
    {
        Text = "My Engine Editor  |  Right mouse: look, WASD: move, Q/E: down/up";
        ClientSize = new Size(1200, 700);

        view.Dock = DockStyle.Fill;
        list.Dock = DockStyle.Left;
        list.Width = 180;
        list.IntegralHeight = false;
        props.Dock = DockStyle.Right;
        props.Width = 200;
        props.FlowDirection = FlowDirection.TopDown;
        props.WrapContents = false;
        Controls.Add(view);
        Controls.Add(list);
        Controls.Add(props);

        Button("Play (Esc to stop)", () => { list.Enabled = props.Enabled = false; view.Play(); view.Focus(); });
        view.Stopped += () => list.Enabled = props.Enabled = true;
        Button("Add Part", () => AddObject("Part" + (++count), 0, 0.5f, 0, 1, 1, 1, Color.Orange));
        Button("Delete", Delete);
        Button("Save...", SaveScene);
        Button("Load...", LoadScene);
        string[] names = { "Position X", "Position Y", "Position Z", "Size X", "Size Y", "Size Z" };
        for (int i = 0; i < 6; i++)
        {
            Label label = new Label();
            label.Text = names[i];
            label.Height = 16;
            props.Controls.Add(label);
            NumericUpDown box = new NumericUpDown();
            box.DecimalPlaces = 1;
            box.Increment = 0.5m;
            box.Minimum = i < 3 ? -1000 : 0.01m;
            box.Maximum = 1000;
            box.ValueChanged += (s, e) => Apply();
            boxes[i] = box;
            props.Controls.Add(box);
        }
        Label materialLabel = new Label();
        materialLabel.Text = "Material";
        materialLabel.Height = 16;
        Label clock = new Label { Text = "Time: 17.3", AutoSize = true };
        TrackBar hours = new TrackBar { Minimum = 0, Maximum = 239, Value = 173, TickFrequency = 30, Width = 180 };
        bool syncing = false;
        CheckBox cycle = new CheckBox { Text = "Day cycle", Checked = true, Width = 180 };
        cycle.CheckedChanged += (s, e) => SkyTime.Running = cycle.Checked;
        CheckBox blurBox = new CheckBox { Text = "Motion blur", Checked = true, Width = 180 };
        blurBox.CheckedChanged += (s, e) => Post.Blur = blurBox.Checked;
        props.Controls.Add(cycle);
        props.Controls.Add(blurBox);
        props.Controls.Add(new Label { Text = "FPS limit", Height = 16 });
        ComboBox limit = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
        limit.Items.AddRange(new object[] { "30", "60", "75", "120", "144", "165", "240", "Unlimited" });
        limit.SelectedItem = "144";
        limit.SelectedIndexChanged += (s, e) => { int n; EngineView.FpsLimit = int.TryParse((string)limit.SelectedItem, out n) ? n : 0; };
        props.Controls.Add(limit);
        Timer follow = new Timer { Interval = 250 }; // moves the slider as time passes
        follow.Tick += (s, e) =>
        {
            syncing = true;
            hours.Value = Math.Min(239, (int)(SkyTime.Hour * 10));
            syncing = false;
            clock.Text = "Time: " + SkyTime.Hour.ToString("0.0");
        };
        follow.Start();
        hours.ValueChanged += (s, e) => { if (syncing) return; SkyTime.Hour = hours.Value / 10f; clock.Text = "Time: " + SkyTime.Hour.ToString("0.0"); };
        props.Controls.Add(clock);
        props.Controls.Add(hours);
        props.Controls.Add(materialLabel);
        material.DropDownStyle = ComboBoxStyle.DropDownList;
        material.Items.AddRange(new object[] { "Plastic", "Grass", "Wood", "Stone", "Sand", "Water" });
        material.Width = 180;
        material.SelectedIndexChanged += (s, a) => SetMaterial();
        props.Controls.Add(material);
        Button("Color...", PickColor);
        Button("Export Game", () =>
        {
            try { MessageBox.Show("Game saved to:\n" + Game.Export(view.Scene)); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Export failed"); }
        });
        Button("Add Beach", AddBeach);
        Button("Add Palm", () => AddPalm(0, 2.5f, 0));
        physics.Text = "Physics (falls)";
        physics.Width = 180;
        physics.CheckedChanged += (s, a) => { if (!loading && view.Scene.Selected != null) view.Scene.Selected.Physics = physics.Checked; };
        props.Controls.Add(physics);
        burning.Text = "On Fire (wood only)";
        burning.Width = 180;
        burning.CheckedChanged += (s, a) =>
        {
            GameObject o = view.Scene.Selected;
            if (!loading && o != null) o.OnFire = burning.Checked && o.Material == 2;
        };
        props.Controls.Add(burning);
        props.AutoScroll = true;

        list.SelectedIndexChanged += (s, e) => Select(list.SelectedItem as GameObject);
        view.Picked += o => { if (o == null) { list.ClearSelected(); Select(null); } else list.SelectedItem = o; };
        view.Moved += Select;
        view.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete && list.Enabled) Delete(); };
        AddObject("Baseplate", 0, -0.5f, 0, 40, 1, 40, Color.FromArgb(90, 160, 70));
        view.Scene.Selected.Material = 1;
        Select(view.Scene.Selected);
    }

    void Button(string text, Action action)
    {
        Button b = new Button();
        b.Text = text;
        b.Width = 180;
        b.Height = 30;
        b.Click += (s, e) => action();
        props.Controls.Add(b);
    }

    void AddObject(string name, float x, float y, float z, float sx, float sy, float sz, Color c)
    {
        GameObject o = view.Scene.Add(name, x, y, z, sx, sy, sz, c);
        list.Items.Add(o);
        list.SelectedItem = o;
    }

    void Scatter(GameObject shore, string kind, float x, float z, float size, float height, int material, Color color, float lift)
    {
        AddObject(kind + (++count), x, shore.TopAt(x, z) + size * lift, z, size, height, size, color);
        view.Scene.Selected.Material = material;
    }

    // A sloped sand shore with the sea in front of it (replaces the Baseplate)
    void AddBeach()
    {
        foreach (GameObject old in view.Scene.Objects.ToArray())
            if (old.Name == "Baseplate" || old.Name == "Shore" || old.Name == "Sea" || old.Name.StartsWith("Palm") || old.Name.StartsWith("Rock") || old.Name.StartsWith("Grass")) { view.Scene.Objects.Remove(old); list.Items.Remove(old); }
        AddObject("Shore", 0, 0.97f, 12, 160, 1, 60, Color.FromArgb(220, 195, 135));
        GameObject shore = view.Scene.Selected;
        shore.Material = 4; shore.Tilt = -7; shore.ResetMotion();
        Select(shore);
        float[,] palms = { { -9, 6 }, { 10, 8 }, { 14, 5 }, { -24, 9 }, { -28, 13 }, { -20, 14 }, { 23, 11 }, { 28, 7 }, { 31, 14 }, { 19, 15 }, { -36, 8 } };
        for (int i = 0; i < palms.GetLength(0); i++)
            AddPalm(palms[i, 0], shore.TopAt(palms[i, 0], palms[i, 1]) + 2.4f, palms[i, 1]);
        Random r = new Random(3);
        // boulders in small groups by the water, with pebbles scattered around them
        float[,] groups = { { -15, -1 }, { -6, -3 }, { 7, -2 }, { 20, 0 }, { -30, 1 } };
        for (int g = 0; g < groups.GetLength(0); g++)
            for (int i = 0; i < 9; i++)
            {
                float size = i == 0 ? 1.8f + (float)r.NextDouble() : i < 3 ? 0.7f + (float)r.NextDouble() * 0.5f : 0.12f + (float)r.NextDouble() * 0.22f;
                float spread = i == 0 ? 0 : i < 3 ? 1.6f : 4;
                Scatter(shore, "Rock", groups[g, 0] + ((float)r.NextDouble() - 0.5f) * spread * 2, groups[g, 1] + ((float)r.NextDouble() - 0.5f) * spread, size, size * 0.65f, 3, Color.FromArgb(112, 102, 92), 0.18f);
            }
        // rocky headlands at both ends: x, z, size
        float[,] cliffs = { { -36, 0, 7 }, { -41, 5, 9 }, { -45, -3, 6 }, { -35, 9, 4 }, { 35, 3, 6 }, { 41, 9, 9 }, { 43, 0, 7 }, { 34, -3, 3 } };
        for (int i = 0; i < cliffs.GetLength(0); i++)
            Scatter(shore, "Rock", cliffs[i, 0], cliffs[i, 1], cliffs[i, 2], cliffs[i, 2] * 0.8f, 3, Color.FromArgb(118, 104, 90), 0.2f);
        // plants grow in clumps higher up, not one by one
        for (int c = 0; c < 18; c++)
        {
            float cx = (float)r.NextDouble() * 64 - 32, cz = 4 + (float)r.NextDouble() * 11;
            for (int i = 0; i < 6; i++)
            {
                float size = 0.4f + (float)r.NextDouble() * (i == 0 ? 0.7f : 0.35f);
                Scatter(shore, "Grass", cx + ((float)r.NextDouble() - 0.5f) * 1.6f, cz + ((float)r.NextDouble() - 0.5f) * 1.6f, size, size, 0,
                    Color.FromArgb(48 + r.Next(30), 74 + r.Next(24), 28), 0.45f);
            }
        }
        AddObject("Sea", 0, -3, -40, 160, 6, 100, Color.FromArgb(28, 88, 98));
        view.Scene.Selected.Material = 5;
        Select(view.Scene.Selected);
    }

    void AddPalm(float x, float y, float z)
    {
        AddObject("Palm" + (++count), x, y, z, 0.5f, 5, 0.5f, Color.FromArgb(160, 105, 55));
        view.Scene.Selected.Material = 2;
        Select(view.Scene.Selected);
    }

    void Delete()
    {
        GameObject o = view.Scene.Selected;
        if (o == null) return;
        view.Scene.Objects.Remove(o);
        list.Items.Remove(o);
        Select(null);
    }

    // Show the selected object's values in the right panel
    void Select(GameObject o)
    {
        view.Scene.Selected = o;
        if (o == null) return;
        loading = true;
        burning.Checked = o.OnFire;
        physics.Checked = o.Physics;
        material.SelectedIndex = o.Material;
        float[] v = { o.X, o.Y, o.Z, o.SizeX, o.SizeY, o.SizeZ };
        for (int i = 0; i < 6; i++) boxes[i].Value = Math.Max(boxes[i].Minimum, Math.Min(boxes[i].Maximum, (decimal)v[i])); // never outside the box limits
        loading = false;
    }

    // Copy the right panel's values back to the object
    void Apply()
    {
        GameObject o = view.Scene.Selected;
        if (loading || o == null) return;
        o.X = (float)boxes[0].Value; o.Y = (float)boxes[1].Value; o.Z = (float)boxes[2].Value;
        o.SizeX = (float)boxes[3].Value; o.SizeY = (float)boxes[4].Value; o.SizeZ = (float)boxes[5].Value;
    }

    // Each material starts with a natural color; Color... can change it afterwards
    void SetMaterial()
    {
        GameObject o = view.Scene.Selected;
        if (loading || o == null) return;
        o.Material = material.SelectedIndex;
        Color[] colors = { Color.Orange, Color.FromArgb(90, 160, 70), Color.FromArgb(160, 105, 55),
            Color.FromArgb(140, 140, 145), Color.FromArgb(220, 195, 135), Color.FromArgb(40, 120, 190) };
        o.Color = colors[o.Material];
    }

    void PickColor()
    {
        GameObject o = view.Scene.Selected;
        if (o == null) return;
        ColorDialog dialog = new ColorDialog();
        dialog.Color = o.Color;
        if (dialog.ShowDialog() == DialogResult.OK) o.Color = dialog.Color;
    }

    void SaveScene()
    {
        SaveFileDialog dialog = new SaveFileDialog();
        dialog.Filter = "Scene|*.scene";
        if (dialog.ShowDialog() != DialogResult.OK) return;
        try { SceneFile.Save(view.Scene, dialog.FileName); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Could not save"); }
    }

    void LoadScene()
    {
        OpenFileDialog dialog = new OpenFileDialog();
        dialog.Filter = "Scene|*.scene";
        if (dialog.ShowDialog() != DialogResult.OK) return;
        try
        {
            List<GameObject> loaded = SceneFile.Load(dialog.FileName);
            view.Scene.Objects.Clear();
            list.Items.Clear();
            Select(null);
            foreach (GameObject o in loaded)
            {
                view.Scene.Objects.Add(o);
                list.Items.Add(o);
            }
            count = loaded.Count;
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Could not load"); }
    }

    [STAThread]
    static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        if (args.Length > 0 && args[0] == "-rulet") Rulet.Run();
        else if (args.Length > 0 && args[0] == "-game") Game.Run();
        else Application.Run(new EditorWindow());
    }
}
