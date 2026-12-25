#version 120
varying vec2 uv;
varying vec3 pos;
varying vec3 sun;
varying float fade;
varying float seed;
uniform int sheet;
void main()
{
    vec4 v = gl_ModelViewMatrix * gl_Vertex;
    vec2 vel = (gl_ModelViewMatrix * vec4(gl_Normal, 0.0)).xy;
    float speed = length(vel);
    vec2 dir = speed > 0.1 ? vel / speed : vec2(0.0, 1.0);
    uv = gl_Color.xy * 2.0 - 1.0;
    float stretch = 1.0 + min(speed * (sheet == 1 ? 0.2 : 0.9), sheet == 1 ? 0.8 : 4.0);
    v.xy += (vec2(dir.y, -dir.x) * uv.x + dir * uv.y * stretch) * gl_Color.z;
    pos = v.xyz;
    sun = (gl_ModelViewMatrix * vec4(gl_LightSource[6].ambient.xyz, 0.0)).xyz;
    fade = gl_Color.a;
    seed = gl_MultiTexCoord0.x;
    gl_Position = gl_ProjectionMatrix * v;
}
