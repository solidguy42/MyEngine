using System;
using System.Windows.Forms;

// Free camera, like in Roblox Studio
class Camera
{
    public float X = 0, Y = 5, Z = 14, Yaw = 0, Pitch = -18;

    public void Turn(float dx, float dy)
    {
        Yaw += dx * 0.3f;
        Pitch = Math.Max(-89, Math.Min(89, Pitch - dy * 0.3f));
    }

    public void Move(Input input, float seconds)
    {
        float speed = (input.Down(Keys.ShiftKey) ? 24 : 8) * seconds;
        float up = (float)Math.Sin(Pitch * Math.PI / 180), flat = (float)Math.Cos(Pitch * Math.PI / 180);
        float sin = (float)Math.Sin(Yaw * Math.PI / 180), cos = (float)Math.Cos(Yaw * Math.PI / 180);
        if (input.Down(Keys.W)) { X += sin * flat * speed; Y += up * speed; Z -= cos * flat * speed; }
        if (input.Down(Keys.S)) { X -= sin * flat * speed; Y -= up * speed; Z += cos * flat * speed; }
        if (input.Down(Keys.D)) { X += cos * speed; Z += sin * speed; }
        if (input.Down(Keys.A)) { X -= cos * speed; Z -= sin * speed; }
        if (input.Down(Keys.E)) Y += speed;
        if (input.Down(Keys.Q)) Y -= speed;
    }

    public void Apply()
    {
        Gl.glRotatef(-Pitch, 1, 0, 0);
        Gl.glRotatef(Yaw, 0, 1, 0);
        Gl.glTranslatef(-X, -Y, -Z);
    }
}
