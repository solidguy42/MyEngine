using System.Collections.Generic;
using System.Windows.Forms;

// Remembers which keys are held down
class Input
{
    HashSet<Keys> keys = new HashSet<Keys>();

    public Input(Control control)
    {
        control.KeyDown += (s, e) => keys.Add(e.KeyCode);
        control.KeyUp += (s, e) => keys.Remove(e.KeyCode);
        control.LostFocus += (s, e) => keys.Clear();
    }

    public bool Down(Keys key) { return keys.Contains(key); }
}
