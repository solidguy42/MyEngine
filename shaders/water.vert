#version 120
varying vec3 world;
varying vec3 eye;
uniform sampler2D rippleMap;
varying float crest;
varying vec3 tint;
varying vec3 view;
varying vec3 ax;
varying vec3 ay;

float wave(vec2 p, vec2 direction, float wavelength, float amplitude, float speed)
{
    vec2 d = normalize(direction);
    float phase = dot(p, d) * (6.2831853 / wavelength) + gl_LightSource[0].diffuse.r * speed;
    // A slightly sharpened crest gives long swells a readable silhouette without
    // turning the surface into a regular sine-wave grid.
    float s = sin(phase);
    return amplitude * (0.72 * s + 0.28 * s * abs(s));
}

float oceanHeight(vec2 p, float depth)
{
    float fade = smoothstep(0.08, 2.4, depth);
    float broad =
          wave(p, vec2(1.0, 0.18), 19.0, 0.19, 1.05)
        + wave(p, vec2(0.32, 1.0), 11.0, 0.105, 1.42)
        + wave(p, vec2(-0.72, 0.48), 6.2, 0.048, 1.9)
        + wave(p, vec2(0.88, -0.46), 3.1, 0.018, 2.55);
    float detail =
          wave(p, vec2(0.7, 0.9), 1.75, 0.009, 3.1)
        + wave(p, vec2(-0.9, 0.25), 1.15, 0.0045, 3.8);
    return (broad + detail) * fade;
}

float vary(vec2 p)
{
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    vec4 h = fract(sin(vec4(0.0, 1.0, 57.0, 58.0) + mod(dot(i, vec2(1.0, 57.0)), 289.0)) * 43758.5453);
    return mix(mix(h.x, h.y, f.x), mix(h.z, h.w, f.x), f.y);
}
float surfPhase(float d, vec2 p, float t)
{
    float q = d * 3.6 + t * 1.5 + sin(p.x * 0.11) * 1.3 + sin(p.x * 0.31 + t * 0.2) * 0.5
              + (vary(vec2(p.x * 0.07, t * 0.11)) - 0.5) * 3.5;
    return q + 0.75 * sin(q); // steep front, long back
}
float surf(float d, vec2 p, float t)
{
    float size = smoothstep(0.12, 0.7, d) * (1.0 - smoothstep(2.4, 4.5, d));
    size *= 0.75 + 0.25 * sin(p.x * 0.23 - t * 0.31);
    float number = floor(surfPhase(d, p, t) / 6.2831853 + 0.5); // changes only between waves
    size *= mix(0.2, 1.4, vary(vec2(p.x * 0.09, mod(number, 97.0) * 7.31)));
    return 0.65 * size * pow(0.5 + 0.5 * cos(surfPhase(d, p, t)), 5.0);
}

void main()
{
    // The engine supplies the water patch origin and its world-space basis in
    // fixed-function light slots. Keep this interface unchanged for GLSL 1.20.
    vec3 o = gl_LightSource[3].position.xyz;
    vec3 x = gl_LightSource[4].position.xyz;
    vec3 y = gl_LightSource[2].position.xyz;
    vec3 z = cross(x, y);
    vec4 v = gl_ModelViewMatrix * gl_Vertex;
    world = vec3(dot(v.xyz - o, x), dot(v.xyz - o, y), dot(v.xyz - o, z));

    float t = gl_LightSource[0].diffuse.r;
    crest = 0.0;
    tint = gl_Color.rgb;
    if (gl_Vertex.y > 0.49)
    {
        vec4 area = gl_LightSource[5].diffuse;
        vec2 st = (world.xz - area.xy) / area.z;
        vec3 sim = texture2D(rippleMap, st).rgb; // simulated height, foam, depth
        float depth = sim.b;

        float broad = oceanHeight(world.xz, depth);
        float longSwell = sin(dot(world.xz, normalize(vec2(0.94, 0.34))) * 0.34 - t * 1.15
                         + sin(world.x * 0.055) * 0.7) * 0.075 * smoothstep(0.1, 2.0, depth);

        // Crest is exported to the fragment shader for breaking-wave foam.
        crest = max(0.0, broad * 0.55 + longSwell * 0.35 + sim.r * 0.5);
        float roll = surf(depth, world.xz, t);
        float h = roll + broad + longSwell + sim.r * clamp(depth * 2.5, 0.0, 1.0);

        v.xyz += y * h;
        world.y += h;
    }
    view = v.xyz;
    ax = x;
    ay = y;
    vec3 rel = v.xyz;
    eye = -vec3(dot(rel, x), dot(rel, y), dot(rel, z));
    gl_Position = gl_ProjectionMatrix * v;
}
