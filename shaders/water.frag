#version 120
varying vec3 world;
varying vec3 eye;
varying float crest;
varying vec3 tint;
varying vec3 view;
varying vec3 ax;
varying vec3 ay;
uniform sampler2D sceneColor;
uniform sampler2D sceneDepth;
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
    vec4 cloud = clouds(d, 8);
    return c * cloud.a + cloud.rgb;
}

float random(vec2 p) { return fract(sin(dot(mod(p, 289.0), vec2(12.9898, 78.233))) * 43758.5453); }

float noise(vec2 p)
{
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(random(i), random(i + vec2(1, 0)), f.x), mix(random(i + vec2(0, 1)), random(i + vec2(1, 1)), f.x), f.y);
}

// Directional swell field matching water.vert. Two additional noise scales
// break up the regularity and supply fine normal detail at close range.
float directionalWave(vec2 p, vec2 direction, float wavelength, float amplitude, float t, float speed)
{
    vec2 d = normalize(direction);
    float phase = dot(p, d) * (6.2831853 / wavelength) + t * speed;
    float s = sin(phase);
    return amplitude * (0.72 * s + 0.28 * s * abs(s));
}

float height(vec2 p, float t, float far)
{
    float broad =
          directionalWave(p, vec2(1.0, 0.18), 19.0, 0.19, t, 1.05)
        + directionalWave(p, vec2(0.32, 1.0), 11.0, 0.105, t, 1.42)
        + directionalWave(p, vec2(-0.72, 0.48), 6.2, 0.048, t, 1.9)
        + directionalWave(p, vec2(0.88, -0.46), 3.1, 0.018, t, 2.55);
    float detailFade = clamp(1.35 - far * 0.012, 0.0, 1.0);
    float detail =
          directionalWave(p, vec2(0.7, 0.9), 1.75, 0.009, t, 3.1)
        + directionalWave(p, vec2(-0.9, 0.25), 1.15, 0.0045, t, 3.8);
    float breakup = (noise(p * 0.34 + vec2(t * 0.035, -t * 0.025)) - 0.5) * 0.025;
    return broad + detail * detailFade + breakup * detailFade;
}

uniform sampler2D rippleMap;
uniform sampler2D foamMap;

// walk along the reflected ray until it goes behind something already drawn
vec4 reflection(vec3 r)
{
    vec3 dir = r.x * ax + r.y * ay + r.z * cross(ax, ay);
    vec3 p = view;
    float stride = 0.15;
    for (int i = 0; i < 40; i++)
    {
        p += dir * stride;
        stride *= 1.12;
        vec4 c = gl_ProjectionMatrix * vec4(p, 1.0);
        if (c.w <= 0.0) break;
        vec2 uv = c.xy / c.w * 0.5 + 0.5;
        if (uv != clamp(uv, 0.0, 1.0)) break;
        float d = texture2D(sceneDepth, uv).r;
        if (d >= 0.99999) continue;
        float behind = -gl_ProjectionMatrix[3][2] / (2.0 * d - 1.0 + gl_ProjectionMatrix[2][2]) - p.z;
        if (behind > 0.0 && behind < stride * 1.5 + 0.3) {
            vec2 side = min(uv, 1.0 - uv); // fade out at the screen's border
            return vec4(texture2D(sceneColor, uv).rgb, clamp(min(side.x, side.y) * 12.0, 0.0, 1.0));
        }
    }
    return vec4(0.0);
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
    float t = gl_LightSource[0].diffuse.r, far = length(eye);
    vec2 p = world.xz;
    float h = height(p, t, far);
    // Derivatives use a wider footprint at distance to avoid sparkling normals.
    float normalStep = mix(0.055, 0.16, clamp(far / 90.0, 0.0, 1.0));
    vec3 n = normalize(vec3(
        (h - height(p + vec2(normalStep, 0), t, far)) * 1.65,
        0.24,
        (h - height(p + vec2(0, normalStep), t, far)) * 1.65));
    vec4 area = gl_LightSource[5].diffuse;
    vec2 st = (p - area.xy) / area.z;
    vec3 sim = texture2D(rippleMap, st).rgb; // height, foam, depth
    vec2 ripple = sim.rg;
    float depth = sim.b;
    float dx = texture2D(rippleMap, st + vec2(1.0 / 256.0, 0.0)).r - ripple.r;
    float dz = texture2D(rippleMap, st + vec2(0.0, 1.0 / 256.0)).r - ripple.r;
    n = normalize(n - vec3(dx, 0.0, dz) * 5.0);
    // A moving, irregular swash band creates a shoreline that advances and
    // retreats in sections instead of clipping at a uniform depth threshold.
    float shoreShape = noise(p * 0.105 + vec2(t * 0.025, -t * 0.018));
    float shoreDetail = noise(p * 0.43 - vec2(t * 0.045, t * 0.031));
    float swash = 0.5 + 0.5 * sin(t * 0.72 + shoreShape * 5.2 + shoreDetail * 1.7);
    float shorelineReach = (0.13 + swash * 0.23 + shoreShape * 0.12 + shoreDetail * 0.045);
    depth -= shorelineReach * clamp(1.0 - depth / 1.35, 0.0, 1.0);
    if (depth < 0.012) discard; // dry land: no water here
    n = normalize(vec3(n.x * mix(0.55, 1.0, clamp(depth / 2.0, 0.0, 1.0)), n.y, n.z * mix(0.55, 1.0, clamp(depth / 2.0, 0.0, 1.0))));
    float phase = sim.b * 3.2 + t * 1.6 + sin(p.x * 0.15) * 1.5;
    float band = smoothstep(0.25, 0.7, sim.b) * smoothstep(2.2, 1.0, sim.b);
    n = normalize(n + vec3(0.0, 0.0, cos(phase) * band * 0.14));
    float roll = surf(sim.b, p, t);
    float sx = surf(texture2D(rippleMap, st + vec2(1.0 / 256.0, 0.0)).b, p + vec2(0.25, 0.0), t) - roll;
    float sz = surf(texture2D(rippleMap, st + vec2(0.0, 1.0 / 256.0)).b, p + vec2(0.0, 0.25), t) - roll;
    n = normalize(n - vec3(sx, 0.0, sz) * 3.0);
    vec3 v = normalize(eye);
    if (v.y < 0.0) n.y = -n.y; // seen from below
    float facing = max(dot(n, v), 0.0);
    float mirror = 0.02 + 0.98 * pow(1.0 - facing, 5.0);
    vec3 r = reflect(-v, n);
    r.y = abs(r.y);
    // water color comes from the object's color: lighter in the shallows, dark in the deep
    vec3 base = pow(tint, vec3(2.2));
    float shallow = exp(-depth * 0.8) * clamp(1.0 - depth / 2.0, 0.0, 1.0);
    vec3 deep = mix(base * 0.22, base * 0.5 + vec3(0.055, 0.04, 0.022), shallow);
    vec3 result = mix(deep * clamp(dot(gl_LightSource[6].specular.rgb + gl_LightSource[7].ambient.rgb, vec3(0.45)), 0.04, 1.0), sky(r) * 0.72, mirror * 0.85);
    // objects mirror on a calmer surface, so their shape stays readable
    vec3 calm = reflect(-v, normalize(vec3(n.x * 0.35, n.y, n.z * 0.35)));
    calm.y = abs(calm.y);
    vec4 hit = v.y > 0.0 ? reflection(calm) : vec4(0.0);
    float shine = hit.a * clamp(mirror + 0.1, 0.0, 0.7);
    result = mix(result, hit.rgb * 0.85, shine);
    float glint = max(dot(r, gl_LightSource[6].ambient.xyz), 0.0);
    result += gl_LightSource[6].diffuse.rgb * 0.25 * (pow(glint, 350.0) * 8.0 + pow(glint, 60.0) * 0.035);
    // STEP 34.1: foam lace overhaul.
    // The texture is a grayscale, seamless foam mask: bright filaments and
    // bubble rims are foam; dark gaps remain visible water.
    vec2 flowA = p * 0.145 + vec2(t * 0.052, t * 0.031);
    vec2 flowB = p * 0.285 + vec2(-t * 0.037, t * 0.046);
    vec2 flowC = p * 0.51 + vec2(t * 0.021, -t * 0.028);

    float broadNoise = noise(p * 0.095 + vec2(t * 0.018, -t * 0.014));
    float fineNoise = noise(p * 0.37 + vec2(-t * 0.032, t * 0.027));
    float patches = broadNoise * 0.62 + fineNoise * 0.38;

    // Foam is generated where the shoreline swash is active, on breaking
    // crests, and around recent object impacts from the ripple simulation.
    float crestMask = smoothstep(0.045, 0.145, crest)
                    * smoothstep(0.36, 0.76, patches);
    float shoreBand = 1.0 - smoothstep(0.025, 0.62, depth);
    float shorePulse = 0.5 + 0.5 * sin(t * 0.92 + shoreShape * 6.1
                                      + fineNoise * 2.2);
    float shoreBreak = shoreBand * smoothstep(0.20, 0.76, shorePulse);
    float recedingRills = shoreBand
                        * smoothstep(0.42, 0.84,
                          noise(p * 0.62 + vec2(-t * 0.085, t * 0.052)));
    float impactFoam = clamp(ripple.g * 1.45, 0.0, 1.0);
    float shoreSource = clamp(shoreBand * (0.30 + shoreBreak * 0.70)
                            + recedingRills * 0.20 + impactFoam * 0.85, 0.0, 1.0);
    float foamSource = max(shoreSource, crestMask * 0.78);

    // Three differently advected samples break up visible tiling. The first
    // carries the main lace, the second adds smaller branches, the third adds
    // sparse bubble rims without turning the whole surface white.
    float laceA = texture2D(foamMap, flowA).r;
    float laceB = texture2D(foamMap, flowB).r;
    float laceC = texture2D(foamMap, flowC).r;
    float lace = laceA * 0.56 + laceB * 0.30 + laceC * 0.14;
    lace *= 0.82 + patches * 0.30;

    // Higher swash intensity reveals more of the texture, but keeps thin dark
    // channels between foam strands. This is the key to avoiding white blobs.
    float lineThreshold = mix(0.58, 0.31, clamp(foamSource, 0.0, 1.0));
    float laceLines = smoothstep(lineThreshold, lineThreshold + 0.16, lace);
    float foam = laceLines * smoothstep(0.055, 0.30, foamSource);
    foam *= mix(0.58, 0.92, clamp(foamSource, 0.0, 1.0));

    // A very restrained soft body under the lace makes dense surf read as
    // connected foam while retaining the fine edge pattern.
    float foamBody = shoreBand * shoreBreak * 0.10;
    foam = clamp(max(foam, foamBody), 0.0, 0.88);

    // rolling shore wave: thick white lip, lace trailing behind it
    float lip = smoothstep(0.17, 0.36, roll);
    float trail = exp(-mod(surfPhase(sim.b, p, t), 6.2831853) * 0.8)
                * smoothstep(0.15, 0.5, sim.b) * (1.0 - smoothstep(1.1, 2.1, sim.b));
    foam = max(foam, lip * (0.55 + 0.45 * smoothstep(0.2, 0.6, laceB)));
    foam = max(foam, trail * smoothstep(0.30, 0.52, lace) * 0.85);
    vec3 foamLit = gl_LightSource[6].specular.rgb * 0.76
                 + gl_LightSource[6].diffuse.rgb * 0.10;
    vec3 foamColor = mix(vec3(0.72, 0.75, 0.73), foamLit, 0.38);
    result = mix(result, foamColor, foam * 0.88);
    float fog = 1.0 - exp(-far * 0.0025);
    gl_FragColor = vec4(mix(result, sky(normalize(vec3(-v.x, 0.01, -v.z))) + gl_LightSource[6].diffuse.rgb * 0.1 * pow(max(dot(-v, gl_LightSource[6].ambient.xyz), 0.0), 8.0) * fog, fog), max(mix(0.15, 1.0, 1.0 - shallow), max(max(max(mirror, shine), fog), foam * 0.95)));
}
