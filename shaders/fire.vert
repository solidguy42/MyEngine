#version 120
varying vec2 uv;
varying vec3 info;
void main()
{
    uv = gl_Normal.xy;
    info = gl_Color.rgb; // age or phase, brightness, ember
    gl_Position = gl_ModelViewProjectionMatrix * gl_Vertex;
}
