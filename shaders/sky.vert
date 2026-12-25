#version 120
varying vec3 dir;

void main()
{
    dir = gl_Normal;
    gl_Position = vec4(gl_Vertex.xy, 0.0, 1.0);
}
