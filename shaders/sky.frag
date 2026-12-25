#version 120
varying vec3 dir;
float hash3(vec3 p) { return fract(sin(dot(p, vec3(12.9898, 78.233, 37.719))) * 43758.5453); }
float fog3(vec3 p)
{
    vec3 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(mix(hash3(i), hash3(i + vec3(1, 0, 0)), f.x), mix(hash3(i + vec3(0, 1, 0)), hash3(i + vec3(1, 1, 0)), f.x), f.y),
               mix(mix(hash3(i + vec3(0, 0, 1)), hash3(i + vec3(1, 0, 1)), f.x), mix(hash3(i + vec3(0, 1, 1)), hash3(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}
float density(vec3 p)
{
    float level = (p.y - 1.0) / 0.6, n = 0.0, size = 0.5;
    vec3 q = p * 1.7 + vec3(gl_LightSource[0].diffuse.r * 0.012, 0.0, 0.0);
    for (int i = 0; i < 4; i++) { n += fog3(q) * size; q = q * 2.6 + 7.3; size *= 0.5; }
    // round tops, flat bottoms
    return clamp((n - 0.63 - 0.25 * level * level) * 3.0, 0.0, 1.0) * smoothstep(0.0, 0.15, level);
}
// rgb = light from the clouds, a = how much of the sky still shows through
vec4 clouds(vec3 d, int steps)
{
    if (d.y < 0.02) return vec4(0.0, 0.0, 0.0, 1.0);
    vec3 sun = gl_LightSource[6].ambient.xyz, light = gl_LightSource[6].diffuse.rgb;
    vec3 ambient = gl_LightSource[7].ambient.rgb * 0.8 + gl_LightSource[6].specular.rgb * 0.45;
    float stride = 0.6 / d.y / float(steps), clear = 1.0;
    stride = min(stride, 0.25);
    float jitter = hash3(d * 913.0);
    vec3 sum = vec3(0.0);
    float silver = 0.22 + 0.9 * pow(max(dot(d, sun), 0.0), 8.0);
    for (int i = 0; i < steps; i++)
    {
        vec3 p = d * (1.0 / d.y + (float(i) + jitter) * stride);
        float k = density(p);
        if (k <= 0.001) continue;
        float shade = exp(-density(p + sun * 0.12) * 2.5);
        float a = 1.0 - exp(-k * stride * 14.0);
        sum += clear * a * (ambient + light * shade * silver);
        clear *= 1.0 - a;
        if (clear < 0.03) break;
    }
    float near = smoothstep(0.02, 0.18, d.y); // fade into the haze at the horizon
    return vec4(sum * near, mix(1.0, clear, near));
}

vec3 sky(vec3 d)
{
    vec3 sun = gl_LightSource[6].ambient.xyz, light = gl_LightSource[6].diffuse.rgb;
    vec3 low = gl_LightSource[6].specular.rgb, high = gl_LightSource[7].ambient.rgb;
    float s = max(dot(d, sun), 0.0), h = max(d.y, 0.0);
    vec3 horizon = mix(low * 0.55, low * 1.35, pow(s, 4.0));
    vec3 c = mix(horizon, high, pow(h, 0.38));
    c += light * (0.05 * pow(s, 25.0) + 0.22 * pow(s, 300.0) + 6.0 * smoothstep(0.99985, 0.99995, s));
    // stars come out when the sky gets dark
    float star = fract(sin(dot(floor(d * 220.0), vec3(12.9898, 78.233, 37.719))) * 43758.5453);
    c += step(0.997, star) * h * clamp(1.0 - high.b * 12.0, 0.0, 1.0);
    vec4 cloud = clouds(d, 32);
    return c * cloud.a + cloud.rgb;
}

void main() { gl_FragColor = vec4(sky(normalize(dir)), 1.0); }
