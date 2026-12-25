#version 120
varying vec3 normal;
varying vec3 position;
varying vec3 color;
varying vec4 shadowPos;
varying vec2 uv;
varying float material;
varying vec3 tangent;
varying vec3 bitangent;

void main()
{
    normal = gl_NormalMatrix * gl_Normal;
    position = vec3(gl_ModelViewMatrix * gl_Vertex);
    color = gl_Color.rgb;
    material = floor(gl_Color.a * 10.0 + 0.5);
    vec3 size = vec3(length(gl_ModelViewMatrix[0].xyz), length(gl_ModelViewMatrix[1].xyz), length(gl_ModelViewMatrix[2].xyz));
    vec4 v = gl_Vertex;
    if (material > 8.5 && material < 9.5) // wind in the grass
    {
        float t = gl_LightSource[0].diffuse.r, phase = v.x * 1.3 + v.z * 0.9;
        float sway = sin(t * 1.8 + phase) + 0.4 * sin(t * 4.1 + phase * 2.7);
        v.xz += vec2(0.1, 0.06) * sway * gl_MultiTexCoord0.x;
        position = vec3(gl_ModelViewMatrix * v);
    }
    vec3 p = gl_Vertex.xyz * size;
    uv = abs(gl_Normal.y) > 0.5 ? p.xz : (abs(gl_Normal.x) > 0.5 ? p.zy : p.xy);
    if (material > 5.5 && material < 7.5) uv = gl_MultiTexCoord0.xy;
    vec3 t = abs(gl_Normal.x) > 0.5 ? vec3(0, 0, 1) : vec3(1, 0, 0);
    vec3 b = abs(gl_Normal.y) > 0.5 ? vec3(0, 0, 1) : vec3(0, 1, 0);
    tangent = normalize(mat3(gl_ModelViewMatrix) * t);
    bitangent = normalize(mat3(gl_ModelViewMatrix) * b);
    shadowPos = gl_TextureMatrix[0] * vec4(position, 1.0);
    gl_Position = gl_ModelViewProjectionMatrix * v;
}
