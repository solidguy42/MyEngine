#version 120
varying vec2 uv;
varying vec3 pos;
varying vec3 sun;
varying float fade;
varying float seed;
uniform int sheet;
float random(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }
float noise(vec2 p)
{
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(random(i), random(i + vec2(1, 0)), f.x), mix(random(i + vec2(0, 1)), random(i + vec2(1, 1)), f.x), f.y);
}
void main()
{
    float r = length(uv);
    if (r > 1.0) discard;
    float glow = pow(max(dot(normalize(pos), normalize(sun)), 0.0), 6.0); // light shining through
    vec3 color = gl_LightSource[6].specular.rgb * 0.7 + gl_LightSource[6].diffuse.rgb * (0.1 + 0.4 * glow);
    float alpha;
    if (sheet == 1)
    {
        // torn water: clumps and holes, breaking apart as it ages
        float n = noise(uv * 3.5 + seed) * 0.6 + noise(uv * 9.0 + seed) * 0.4;
        float torn = 0.45 + (1.0 - fade) * 0.3;
        alpha = smoothstep(torn, torn + 0.18, n) * (1.0 - r * r) * 0.8 * fade;
    }
    else alpha = (1.0 - r * r) * 0.75;
    if (alpha < 0.01) discard;
    gl_FragColor = vec4(color, alpha);
}
