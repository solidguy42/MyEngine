#version 120
#extension GL_ARB_shader_texture_lod : enable
varying vec2 uv;
uniform sampler2D picture;
uniform int width;
uniform int height;
uniform int exposure;
uniform sampler2D depth;
uniform int camHeight;
uniform int camYaw;
uniform int camPitch;
uniform int clock;
uniform int prevYaw;
uniform int prevPitch;
uniform int moveX;
uniform int moveY;
uniform int moveZ;
uniform int blur;

float meters(vec2 p) { return 50.0 / (500.0 - texture2D(depth, p).r * 499.9); }

// soft darkening in corners and where things touch, found from the depth picture
float occlusion()
{
    float z = meters(uv), sum = 0.0;
    if (z > 60.0) return 1.0;
    vec2 reach = vec2(float(height) / float(width), 1.0) * min(0.25 / z, 0.05);
    for (int i = 0; i < 8; i++)
    {
        float a = float(i) * 0.3927;
        vec2 o = vec2(cos(a), sin(a)) * reach * (i / 2 * 2 == i ? 1.0 : 0.5);
        float one = meters(uv + o), two = meters(uv - o);
        sum += clamp((z - (one + two) * 0.5) / (0.01 * z + 0.04), 0.0, 1.0) * step(z - min(one, two), 0.8);
    }
    return 1.0 - 0.42 * sum / 8.0;
}

// light shafts: walk toward the sun and count how much open sky is on the way
float shafts()
{
    vec4 sun = gl_LightSource[7].diffuse;
    if (sun.z <= 0.0) return 0.0;
    vec2 stride = (sun.xy - uv) / 48.0;
    vec2 p = uv + stride * fract(sin(dot(gl_FragCoord.xy, vec2(12.9898, 78.233))) * 43758.5453);
    float sum = 0.0, weight = 1.0;
    for (int i = 0; i < 48; i++)
    {
        p += stride;
        vec2 d = (p - sun.xy) * vec2(float(width) / float(height), 1.0);
        sum += step(0.99999, texture2D(depth, p).r) * smoothstep(0.3, 0.0, length(d)) * weight;
        weight *= 0.97;
    }
    return sum / 25.0 * sun.z;
}

// blurred bright parts, taken from the smaller copies of the picture
vec3 glow(float level)
{
    vec2 screen = vec2(width, height);
    vec2 d = exp2(level) / screen;
    vec3 sum = vec3(0.0);
    float total = 0.0;
    for (int x = -2; x <= 2; x++)
        for (int y = -2; y <= 2; y++)
        {
            float weight = exp(-float(x * x + y * y) * 0.45); // round halo, not a square one
            sum += max(texture2DLod(picture, uv + vec2(x, y) * d * 0.7, level).rgb - 1.0, 0.0) * weight;
            total += weight;
        }
    return sum / total;
}

// fog that drifts in 3D, lit by the sun and by the nearest fire
vec3 mist(vec3 c)
{
    float aspect = float(width) / float(height), time = float(clock) * 0.001;
    vec2 q = (uv - 0.5) * vec2(aspect * 1.2, 1.2);
    float yaw = float(camYaw) * 0.001, pitch = float(camPitch) * 0.001;
    float up = q.y * cos(pitch) + sin(pitch), z = q.y * sin(pitch) - cos(pitch);
    vec3 way = vec3(q.x * cos(yaw) - z * sin(yaw), up, q.x * sin(yaw) + z * cos(yaw));
    vec3 eyeWay = vec3(q, -1.0);
    float far = min(meters(uv), 70.0 / length(eyeWay)), stride = far / 16.0;
    float at = stride * fract(sin(dot(gl_FragCoord.xy, vec2(12.9898, 78.233))) * 43758.5453);
    vec4 sun = gl_LightSource[7].diffuse;
    float toSun = sun.z > 0.0 ? sun.z * exp(-3.0 * length((uv - sun.xy) * vec2(aspect, 1.0))) : 0.0;
    vec3 air = vec3(0.25, 0.29, 0.36) * (0.15 + gl_LightSource[6].ambient.y) + gl_LightSource[6].diffuse.rgb * toSun * 0.5;
    float through = 1.0, power = gl_LightSource[1].diffuse.r;
    vec3 light = vec3(0.0);
    for (int i = 0; i < 16; i++)
    {
        vec3 w = way * at + vec3(0.0, float(camHeight) * 0.01, 0.0);
        float drift = 1.0 + 0.6 * sin(w.x * 0.21 + time * 0.3 + sin(w.z * 0.17)) * sin(w.z * 0.26 - time * 0.2);
        float thick = 0.009 * exp(-max(w.y, 0.0) * 0.45) * drift * stride * length(eyeWay);
        vec3 near = eyeWay * at - gl_LightSource[1].position.xyz;
        light += through * thick * air;
        light += vec3(1.0, 0.36, 0.08) * power * exp(-dot(near, near) * 0.25) * stride * 0.025;
        through *= exp(-thick);
        at += stride;
    }
    return c * through + light;
}

// hot air above a fire bends what is behind it
vec2 haze()
{
    vec3 p = gl_LightSource[1].position.xyz;
    if (gl_LightSource[1].diffuse.r <= 0.0 || p.z > -0.5 || meters(uv) < -p.z - 0.8) return uv;
    float aspect = float(width) / float(height), size = 1.0 / (-p.z * 1.2), time = float(clock) * 0.001;
    vec2 fire = 0.5 + p.xy / -p.z / vec2(aspect * 1.2, 1.2);
    vec2 rel = (uv - fire) * vec2(aspect, 1.0) / size;
    float mask = exp(-rel.x * rel.x * 2.5) * smoothstep(-0.3, 0.2, rel.y) * smoothstep(2.6, 0.4, rel.y);
    vec2 wobble = vec2(sin(rel.y * 17.0 - time * 11.0 + rel.x * 5.0), sin(rel.x * 13.0 + rel.y * 9.0 - time * 8.0));
    return uv + wobble * mask * min(size * 0.05, 0.008);
}

// smear each pixel along the way it moved on screen since the last frame
vec3 smeared(vec2 at)
{
    if (blur == 0) return texture2D(picture, at).rgb;
    float aspect = float(width) / float(height);
    vec2 size = vec2(aspect * 1.2, 1.2), q = (uv - 0.5) * size;
    float yaw = float(camYaw) * 0.001, pitch = float(camPitch) * 0.001;
    float up = q.y * cos(pitch) + sin(pitch), z = q.y * sin(pitch) - cos(pitch);
    vec3 world = vec3(q.x * cos(yaw) - z * sin(yaw), up, q.x * sin(yaw) + z * cos(yaw)) * meters(uv)
               + vec3(float(moveX), float(moveY), float(moveZ)) * 0.0001;
    float a = float(prevYaw) * 0.001, b = float(prevPitch) * 0.001;
    float side = world.x * cos(a) + world.z * sin(a), ahead = -world.x * sin(a) + world.z * cos(a);
    float high = world.y * cos(b) + ahead * sin(b), deep = world.y * sin(b) - ahead * cos(b);
    if (deep < 0.1) return texture2D(picture, at).rgb;
    vec2 move = (uv - (0.5 + vec2(side, high) / deep / size)) * float(blur) * 0.001;
    move *= min(1.0, 0.035 / max(length(move), 0.0001));
    vec3 sum = vec3(0.0);
    for (int i = 0; i < 9; i++) sum += texture2D(picture, at + move * (float(i) / 8.0 - 0.5)).rgb;
    return sum / 9.0;
}

// ---- cinema rendering (F2 in the game switches it off to compare) ----
uniform int cinema;
uniform sampler2D shadowNear;
uniform sampler2D shadowFar;

// a calm, even noise pattern: much less grainy than random numbers
float dither() { return fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715)))); }

// the point a pixel shows, relative to the camera
vec3 spot(vec2 p)
{
    return vec3((p - 0.5) * vec2(float(width) / float(height), 1.0) * 1.2, -1.0) * meters(p);
}

// ambient occlusion: how much of the surroundings block the light from each point
float corners(vec3 p, vec3 n)
{
    float z = -p.z;
    if (z > 70.0) return 1.0;
    float radius = 0.8, spin = dither() * 6.283, sum = 0.0;
    vec2 reach = vec2(float(height) / float(width), 1.0) * min(radius / (z * 1.2), 0.12);
    for (int i = 0; i < 24; i++)
    {
        float t = (float(i) + 0.5) / 24.0, a = spin + float(i) * 2.39996;
        vec3 v = spot(uv + vec2(cos(a), sin(a)) * reach * sqrt(t)) - p;
        float d = dot(v, v);
        sum += max(dot(n, v) / sqrt(d + 0.0001) - 0.08, 0.0) * clamp(1.0 - d / (radius * radius * 2.0), 0.0, 1.0);
    }
    return clamp(1.0 - sum / 24.0 * 2.1, 0.25, 1.0);
}

// contact shadows: the small, sharp shadows right where two things meet
float contact(vec3 p, vec3 n, vec3 sun)
{
    if (-p.z > 30.0 || dot(n, sun) <= 0.05) return 1.0;
    float aspect = float(width) / float(height);
    vec3 at = p + n * (0.012 - p.z * 0.002);
    vec3 stride = sun * 0.035;
    at += stride * dither();
    for (int i = 0; i < 14; i++)
    {
        at += stride;
        vec2 s = at.xy / -at.z / vec2(aspect * 1.2, 1.2) + 0.5;
        if (s != clamp(s, 0.0, 1.0)) break;
        float behind = -at.z - meters(s);
        if (behind > 0.02 && behind < 0.25) return 0.62 + 0.38 * float(i) / 14.0;
    }
    return 1.0;
}

// is this point in the air reached by the sun? Looked up in the shadow maps
float sunlit(vec3 p)
{
    vec3 s = (gl_TextureMatrix[0] * vec4(p, 1.0)).xyz;
    if (max(abs(s.x - 0.5), abs(s.y - 0.5)) < 0.49) return step(s.z - 0.001, texture2D(shadowNear, s.xy).r);
    vec2 wide = 0.5 + (s.xy - 0.5) * (22.0 / 80.0);
    if (wide != clamp(wide, 0.0, 1.0)) return 1.0;
    return step(s.z - 0.002, texture2D(shadowFar, wide).r);
}

// sunlight scattering in the sea air: visible beams between palms, leaves and buildings
vec3 volume(vec3 c, vec3 p, vec3 sun, vec3 up)
{
    float length_ = length(p), far = min(length_, 60.0), stride = far / 48.0;
    vec3 way = p / length_;
    float cosine = dot(way, sun), g = 0.62;
    float phase = (1.0 - g * g) / pow(1.0 + g * g - 2.0 * g * cosine, 1.5) * 0.25;
    float height_ = float(camHeight) * 0.01, at = stride * dither(), lit = 0.0, through = 1.0;
    for (int i = 0; i < 48; i++)
    {
        vec3 q = way * at;
        float thick = 0.0030 * exp(-max(height_ + dot(q, up), 0.0) * 0.16) * stride;
        lit += through * thick * sunlit(q);
        through *= exp(-thick);
        at += stride;
    }
    vec3 sunColor = gl_LightSource[6].diffuse.rgb, skyColor = gl_LightSource[7].ambient.rgb;
    // open sky already contains this light, so it gets only a little more
    float open_ = length_ > 200.0 ? 0.35 : 1.0;
    return c * mix(1.0, through, open_) + (sunColor * lit * (0.04 + phase * 1.35) + skyColor * (1.0 - through) * 0.25) * open_;
}

// wide, soft glow around very bright things (lens bloom)
vec3 bloom()
{
    vec3 sum = vec3(0.0);
    vec2 screen = vec2(width, height);
    for (int k = 1; k <= 6; k++)
    {
        float level = float(k);
        vec2 d = exp2(level) / screen;
        vec3 s = vec3(0.0);
        for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
            {
                float w = (x == 0 ? 2.0 : 1.0) * (y == 0 ? 2.0 : 1.0);
                s += max(texture2DLod(picture, uv + vec2(x, y) * d * 0.8, level).rgb - 1.1, 0.0) * w;
            }
        sum += s / 16.0;
    }
    return sum / 6.0;
}

// brings back fine detail (sand grain, bark, leaves) without halos
vec3 sharp(vec2 at, vec3 c)
{
    if (blur != 0 && length(c - texture2D(picture, at).rgb) > 0.02) return c;
    vec2 d = 1.0 / vec2(width, height);
    vec3 a = texture2D(picture, at + vec2(d.x, 0.0)).rgb, b = texture2D(picture, at - vec2(d.x, 0.0)).rgb;
    vec3 e = texture2D(picture, at + vec2(0.0, d.y)).rgb, f = texture2D(picture, at - vec2(0.0, d.y)).rgb;
    vec3 low = min(c, min(min(a, b), min(e, f))), high = max(c, max(max(a, b), max(e, f)));
    return clamp(c + (c * 4.0 - a - b - e - f) * 0.16, low, high);
}

vec4 film(vec3 c)
{
    c *= float(exposure) * 0.001 * mix(0.78, 0.95, smoothstep(0.18, 0.6, gl_LightSource[6].ambient.y));
    c = (c * (2.51 * c + 0.03)) / (c * (2.43 * c + 0.59) + 0.14);
    c = pow(clamp(c, 0.0, 1.0), vec3(1.0 / 2.2));
    c = mix(c, c * c * (3.0 - 2.0 * c), 0.3);
    float grey = dot(c, vec3(0.2126, 0.7152, 0.0722));
    c = mix(vec3(grey), c, 1.12) * mix(vec3(0.94, 0.99, 1.06), vec3(1.045, 1.0, 0.95), smoothstep(0.08, 0.75, grey));
    c *= 1.0 - 0.3 * dot(uv - 0.5, uv - 0.5);
    return vec4(c + (dither() - 0.5) / 255.0, 1.0);
}

vec4 cinematic()
{
    vec2 at = haze();
    vec3 c = sharp(at, smeared(at));
    vec3 sun = normalize(gl_LightSource[0].position.xyz), up = normalize(gl_LightSource[2].position.xyz);
    vec3 p = spot(uv);
    if (texture2D(depth, uv).r < 0.99999)
    {
        vec2 d = 1.0 / vec2(width, height);
        // the surface direction, from the neighbours on the same surface
        vec3 r = spot(uv + vec2(d.x, 0.0)) - p, l = p - spot(uv - vec2(d.x, 0.0));
        vec3 t = spot(uv + vec2(0.0, d.y)) - p, b = p - spot(uv - vec2(0.0, d.y));
        vec3 n = normalize(cross(abs(r.z) < abs(l.z) ? r : l, abs(t.z) < abs(b.z) ? t : b));
        float open_ = corners(p, n);
        float bright = smoothstep(0.6, 2.5, dot(c, vec3(0.333))); // glowing things are not darkened
        c *= mix(open_ * contact(p, n, sun), 1.0, bright);
    }
    c = volume(c, p, sun, up);
    // the glow of a nearby fire
    float power = gl_LightSource[1].diffuse.r;
    if (power > 0.0)
    {
        vec3 way = normalize(p), fire = gl_LightSource[1].position.xyz;
        float close = clamp(dot(fire, way), 0.0, length(p));
        float miss = length(way * close - fire);
        c += vec3(1.0, 0.36, 0.08) * power * 0.12 * exp(-miss * miss * 0.7);
    }
    c += bloom() * 0.35;
    return film(c);
}

void main()
{
    if (cinema == 1) { gl_FragColor = cinematic(); return; }
    vec3 c = smeared(haze()) + (glow(2.0) + glow(3.0) + glow(4.0) + glow(5.0)) * 0.25;
    c = c * occlusion() + gl_LightSource[6].diffuse.rgb * shafts() * 0.08;
    c = mist(c);
    // Keep the sunset exposure, but avoid crushing the shaded foreground.
    c *= float(exposure) * 0.001 * mix(0.72, 0.90, smoothstep(0.18, 0.6, gl_LightSource[6].ambient.y)); // measured over the whole view and changed slowly (Post.cs)
    c = (c * (2.51 * c + 0.03)) / (c * (2.43 * c + 0.59) + 0.14);
    c = pow(clamp(c, 0.0, 1.0), vec3(1.0 / 2.2));
    c = mix(c, c * c * (3.0 - 2.0 * c), 0.18); // restrained contrast preserves midtone detail
    c *= 1.0 - 0.12 * dot(uv - 0.5, uv - 0.5); // subtle vignette; keep beach detail visible
    // film look: cool shadows, warm highlights, a bit more color
    float grey = dot(c, vec3(0.2126, 0.7152, 0.0722));
    c = mix(vec3(grey), c, 1.06) * mix(vec3(0.97, 0.99, 1.03), vec3(1.035, 1.0, 0.975), smoothstep(0.1, 0.7, grey));
    gl_FragColor = vec4(c, 1.0);
}
