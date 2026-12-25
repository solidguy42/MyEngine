#version 120
varying vec3 normal;
varying vec3 position;
varying vec3 color;
varying vec4 shadowPos;
uniform sampler2D shadowMap;
uniform sampler2D farShadowMap;
uniform sampler2D sceneColor;
uniform sampler2D sceneDepth;

varying vec2 uv;
varying float material;

varying vec3 tangent;
varying vec3 bitangent;
uniform sampler2D colorMap;
uniform sampler2D sandMap;
uniform sampler2D bumpMap;

// Each material's natural color; other colors tint the photo
vec3 preset()
{
    if (material < 1.5) return vec3(90, 160, 70) / 255.0;
    if (material < 2.5) return vec3(160, 105, 55) / 255.0;
    if (material < 3.5) return vec3(140, 140, 145) / 255.0;
    return vec3(220, 195, 135) / 255.0;
}

float grain(vec2 p)
{
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    vec4 h = fract(sin(vec4(0.0, 1.0, 57.0, 58.0) + dot(mod(i, 289.0), vec2(1.0, 57.0))) * 43758.5453);
    return mix(mix(h.x, h.y, f.x), mix(h.z, h.w, f.x), f.y);
}

// where this pixel is in the world (not relative to the camera)
vec2 ground()
{
    vec3 d = position - gl_LightSource[3].position.xyz;
    vec3 x = gl_LightSource[4].position.xyz, y = gl_LightSource[2].position.xyz;
    return vec2(dot(d, x), dot(d, cross(x, y)));
}

// one shadow test, smoothly blended between the four nearest points of the map
float tap(sampler2D map, vec2 at, float z, float size)
{
    vec2 t = at * size - 0.5, f = fract(t), c = (floor(t) + 0.5) / size;
    float e = 1.0 / size;
    float a = step(z, texture2D(map, c).r), b = step(z, texture2D(map, c + vec2(e, 0.0)).r);
    float d = step(z, texture2D(map, c + vec2(0.0, e)).r), g = step(z, texture2D(map, c + vec2(e, e)).r);
    return mix(mix(a, b, f.x), mix(d, g, f.x), f.y);
}

// shadows farther than about 20 m come from the wide map (same center, so no extra matrix)
float farLight(vec3 p, float bias)
{
    vec2 at = 0.5 + (p.xy - 0.5) * (22.0 / 80.0);
    if (at.x < 0.0 || at.x > 1.0 || at.y < 0.0 || at.y > 1.0) return 1.0;
    float light = 0.0;
    for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 1; y++)
            light += tap(farShadowMap, at + vec2(x, y) / 2048.0, p.z - bias * 2.0, 2048.0);
    return light / 9.0;
}

// 0 = in shadow, 1 = in sunlight
float sunlight(float facing)
{
    vec3 p = shadowPos.xyz;
    float bias = max(0.0008 * (1.0 - facing), 0.00025);
    float outside = smoothstep(0.43, 0.49, max(abs(p.x - 0.5), abs(p.y - 0.5)));
    if (outside >= 1.0) return farLight(p, bias);
    // razor sharp where things touch, a little softer the farther the shadow falls
    float blocker = 0.0, count = 0.0;
    for (int i = 0; i < 8; i++)
    {
        float a = float(i) * 2.4;
        float d = texture2D(shadowMap, p.xy + vec2(cos(a), sin(a)) * sqrt(float(i) + 0.5) / 2.83 * 0.003).r;
        if (d < p.z - bias) { blocker += d; count += 1.0; }
    }
    float radius = 1.0 / 4096.0;
    if (count > 0.5) radius = clamp((p.z - blocker / count) * 0.045, 0.7 / 4096.0, 0.002);
    float spin = fract(sin(dot(gl_FragCoord.xy, vec2(12.9898, 78.233))) * 43758.5453) * 6.283;
    float light = 0.0;
    for (int i = 0; i < 16; i++)
    {
        float a = spin + float(i) * 2.4;
        light += tap(shadowMap, p.xy + vec2(cos(a), sin(a)) * sqrt(float(i) + 0.5) / 4.0 * radius, p.z - bias, 4096.0);
    }
    light /= 16.0;
    return outside > 0.0 ? mix(light, farLight(p, bias), outside) : light;
}

// wet sand mirrors the world, using the picture of the previous frame
vec3 mirrored(vec3 r, vec3 up)
{
    vec3 p = position;
    float stride = 0.2;
    for (int i = 0; i < 32; i++)
    {
        p += r * stride;
        stride *= 1.13;
        vec4 c = gl_ProjectionMatrix * vec4(p, 1.0);
        if (c.w <= 0.0) break;
        vec2 st = c.xy / c.w * 0.5 + 0.5;
        if (st != clamp(st, 0.0, 1.0)) break;
        float d = texture2D(sceneDepth, st).r;
        if (d >= 0.99999) continue;
        float behind = -gl_ProjectionMatrix[3][2] / (2.0 * d - 1.0 + gl_ProjectionMatrix[2][2]) - p.z;
        if (behind > 0.0 && behind < stride * 1.5 + 0.3) return texture2D(sceneColor, st).rgb;
    }
    return mix(gl_LightSource[6].specular.rgb, gl_LightSource[7].ambient.rgb, pow(max(dot(r, up), 0.0), 0.45))
        + gl_LightSource[6].diffuse.rgb * pow(max(dot(r, normalize(gl_LightSource[0].position.xyz)), 0.0), 300.0);
}

// 11 paint, 12 glass, 13 rubber, 14 metal, 15 headlight, 16 tail light, 17 dark trim
vec3 carSurface(vec3 n)
{
    vec3 base = pow(color, vec3(2.2));
    vec3 eye = normalize(-position), sun = normalize(gl_LightSource[0].position.xyz), up = normalize(gl_LightSource[2].position.xyz);
    if (dot(n, eye) < 0.0) n = normalize(n - 2.0 * dot(n, eye) * eye); // smoothed normals at the outline
    vec3 sunColor = gl_LightSource[6].diffuse.rgb, zenith = gl_LightSource[7].ambient.rgb, rim = gl_LightSource[6].specular.rgb;
    float diffuse = max(dot(n, sun), 0.0), lit = sunlight(diffuse), facing = dot(n, up);
    vec3 ground = vec3(0.52, 0.34, 0.17) * (sunColor * (max(dot(sun, up), 0.0) * 0.75 + 0.08) + zenith * 0.5);
    vec3 ambient = mix(ground * 0.3, zenith * 0.75 + rim * 0.12, smoothstep(-0.8, 0.8, facing));

    // what the surface mirrors: sky above, a bright line at the horizon, sand below
    vec3 r = reflect(-eye, n);
    float high = dot(r, up);
    vec3 world = high > 0.0 ? mix(rim * 1.15, zenith * 0.9, pow(high, 0.45))
                            : mix(rim * 0.45, ground * 0.45, smoothstep(0.0, 0.25, -high));
    float glint = pow(max(dot(r, sun), 0.0), 600.0) * 14.0 + pow(max(dot(r, sun), 0.0), 40.0) * 0.25;
    vec3 sunMirror = sunColor * glint * lit;
    float fresnel = pow(1.0 - max(dot(n, eye), 0.0), 5.0);

    if (material < 11.5) // two layers: coloured paint under a clear glossy coat
    {
        float flake = pow(max(dot(n, normalize(sun + eye)), 0.0), 18.0);
        vec3 paint = base * (ambient + sunColor * (diffuse * 0.85 + flake * 0.9) * lit);
        float coat = 0.06 + 0.9 * fresnel;
        return paint * (1.0 - coat) + world * coat + sunMirror * 0.5;
    }
    if (material < 12.5) return base * ambient + world * (0.16 + 0.8 * fresnel) + sunMirror;
    if (material < 13.5) return base * (ambient + sunColor * diffuse * lit) + world * fresnel * 0.04;
    if (material < 14.5) return base * (world * 0.85 + ambient * 0.25 + sunColor * diffuse * lit * 0.3) + sunMirror * 0.4;
    if (material < 15.5) return base * 1.5 + world * 0.15 + sunMirror;
    if (material < 16.5) return base * (0.55 + ambient) + world * (0.05 + 0.5 * fresnel) + sunMirror * 0.3;
    return base * (ambient + sunColor * diffuse * lit) + world * (0.025 + 0.25 * fresnel);
}

// scenery (models/world): 21 planks, 22 thatch, 23 jungle leaves, 24 mountains
vec3 scenery(vec3 n)
{
    vec3 x = normalize(gl_LightSource[4].position.xyz), y = normalize(gl_LightSource[2].position.xyz), z = cross(x, y);
    vec3 d = position - gl_LightSource[3].position.xyz;
    vec3 p = vec3(dot(d, x), dot(d, y), dot(d, z));             // world position
    vec3 w = vec3(dot(n, x), dot(n, y), dot(n, z));             // world normal
    vec3 eye = normalize(-position), sun = normalize(gl_LightSource[0].position.xyz);
    bool leaf = material > 22.5 && material < 23.5;
    if (leaf && dot(n, eye) < 0.0) { n = -n; w = -w; }
    vec3 mixing = pow(abs(w), vec3(4.0));
    mixing /= mixing.x + mixing.y + mixing.z;
    vec3 base = color;
    if (material < 22.5) // wood and straw: the wood photo, laid on from three sides
    {
        float s = material < 21.5 ? 0.6 : 1.7;
        vec3 photo = texture2D(colorMap, p.zy * s).rgb * mixing.x + texture2D(colorMap, p.xz * s).rgb * mixing.y
                   + texture2D(colorMap, p.xy * s).rgb * mixing.z;
        base = color * (0.35 + 1.9 * dot(photo, vec3(0.33)));
    }
    if (material > 23.5) // mountains: rock on the steep parts, jungle on the gentle ones, sand by the beach
    {
        vec3 rock = texture2D(colorMap, p.zy * 0.09).rgb * mixing.x + texture2D(colorMap, p.xz * 0.09).rgb * mixing.y
                  + texture2D(colorMap, p.xy * 0.09).rgb * mixing.z;
        float patch = grain(p.xz * 0.07) * 0.6 + grain(p.xz * 0.31) * 0.3 + grain(p.xz * 1.3) * 0.1;
        vec3 green = mix(vec3(0.10, 0.20, 0.06), vec3(0.33, 0.40, 0.13), patch) * (0.7 + 0.6 * grain(p.xz * 0.55));
        float soil = smoothstep(0.58, 0.82, w.y + (patch - 0.5) * 0.3);
        base = mix(rock * vec3(1.05, 0.95, 0.85), green, soil);
        float inland = max(p.z - 40.0, abs(p.x) - 80.0);
        vec3 sand = texture2D(bumpMap, p.xz * 0.5).a * vec3(0.12) + vec3(0.72, 0.60, 0.40);
        base = mix(sand, base, smoothstep(1.0, 14.0, inland + (patch - 0.5) * 12.0));
    }
    base = pow(base, vec3(2.2));
    float diffuse = max(dot(n, sun), 0.0), lit = sunlight(diffuse);
    vec3 sunColor = gl_LightSource[6].diffuse.rgb, zenith = gl_LightSource[7].ambient.rgb, rim = gl_LightSource[6].specular.rgb;
    vec3 ambient = mix(vec3(0.3, 0.2, 0.1) * (sunColor * 0.2 + zenith), zenith * 0.8 + rim * 0.12, smoothstep(-0.7, 0.8, w.y));
    vec3 result = base * (ambient + sunColor * diffuse * lit);
    if (leaf) // sun through the leaves
        result += base * sunColor * pow(max(dot(-eye, sun), 0.0), 3.0) * 1.4 * (0.2 + 0.8 * lit);
    return result;
}

void main()
{
    vec3 n = normalize(normal);
    if (material > 20.5)
    {
        float far = length(position), haze = 1.0 - exp(-max(far - 25.0, 0.0) * 0.0042);
        gl_FragColor = vec4(mix(scenery(n), gl_LightSource[6].specular.rgb * 0.75, haze), 1.0);
        return;
    }
    if (material > 10.5)
    {
        float haze = (1.0 - exp(-length(position) * 0.0022)) * 0.55;
        haze = max(haze, clamp((length(position) - 60.0) / 140.0, 0.0, 1.0));
        gl_FragColor = vec4(mix(carSurface(n), gl_LightSource[6].specular.rgb * 0.8, haze), 1.0);
        return;
    }
    vec3 sun = normalize(gl_LightSource[0].position.xyz);
    float alpha = 1.0;
    if (material > 4.5 && material < 5.5) // water: moving waves and transparency
    {
        float t = gl_LightSource[0].diffuse.r;
        float a = sin(uv.x * 2.0 + t * 1.7) + sin((uv.x + uv.y) * 3.1 - t * 2.3);
        float b = sin(uv.y * 2.4 + t * 1.3) + sin((uv.x - uv.y) * 2.7 + t * 1.9);
        n = normalize(n + vec3(a, 0.0, b) * 0.12);
    }
    vec3 flatNormal = n;
    vec3 base = color;
    float rough = material > 4.5 && material < 5.5 ? 0.1 : 0.4;
    if (material > 5.5 && material < 7.5) // textured model
    {
        vec4 skin = texture2D(colorMap, uv);
        // partly covered pixels on leaf edges become partly see-through (smooth edges)
        alpha = clamp((skin.a - 0.4) / max(fwidth(skin.a), 0.001) + 0.5, 0.0, 1.0);
        if (alpha <= 0.0) discard;
        base = skin.rgb * clamp(color / (vec3(160.0, 105.0, 55.0) / 255.0), 0.0, 1.8);
        if (base.g > base.r) base *= vec3(0.62, 0.55, 0.5);
        rough = 0.75;
        if (!gl_FrontFacing) n = -n;
        flatNormal = n;
    }
    if (material > 0.5 && material < 4.5)
    {
        vec2 st = uv * 0.5;
        vec4 bump = texture2D(bumpMap, st);
        vec3 m = bump.rgb * 2.0 - 1.0;
        n = normalize(tangent * m.x + bitangent * m.y + n * m.z);
        base = texture2D(colorMap, st).rgb * clamp(color / preset(), 0.0, 1.8);
        rough = bump.a;
        if (material > 3.5)
        {
            // a second, larger and turned copy plus soft patches hide the repeating photo
            vec2 g = ground();
            vec3 wide = texture2D(colorMap, mat2(0.8, 0.6, -0.6, 0.8) * g * 0.11).rgb;
            float patch = grain(g * 0.16) * 0.65 + grain(g * 0.7) * 0.35;
            base = mix(base, base * wide / max(dot(wide, vec3(0.333)), 0.05) * 0.95, 0.3) * (0.8 + 0.38 * patch);
        }
    }
    if (material > 8.5 && material < 9.5) rough = 0.8; // grass blades
    else if (material > 7.5) // rock: the stone photo laid on from three sides
    {
        vec3 x = normalize(gl_LightSource[4].position.xyz), y = normalize(gl_LightSource[2].position.xyz), z = cross(x, y);
        vec3 d = position - gl_LightSource[3].position.xyz;
        vec3 p = vec3(dot(d, x), dot(d, y), dot(d, z)) * 0.3;
        vec3 w = pow(abs(vec3(dot(n, x), dot(n, y), dot(n, z))), vec3(4.0));
        w /= w.x + w.y + w.z;
        base = texture2D(colorMap, p.zy).rgb * w.x + texture2D(colorMap, p.xz).rgb * w.y + texture2D(colorMap, p.xy).rgb * w.z;
        base *= clamp(color / (vec3(140.0, 140.0, 145.0) / 255.0), 0.0, 1.8) * (0.7 + 0.5 * grain(p.xz * 2.3 + p.y * 1.7));
        vec2 a = texture2D(bumpMap, p.zy).rg * 2.0 - 1.0, b = texture2D(bumpMap, p.xz).rg * 2.0 - 1.0, c = texture2D(bumpMap, p.xy).rg * 2.0 - 1.0;
        n = normalize(n + ((z * a.x + y * a.y) * w.x + (x * b.x + z * b.y) * w.y + (x * c.x + y * c.y) * w.z) * 0.8);
        rough = 0.75;
    }
    float wet = 0.0;
    if (material > 3.5 && material < 4.5) // sand: broad natural variation and a soft moisture transition
    {
        float level = dot(position - gl_LightSource[3].position.xyz, normalize(gl_LightSource[2].position.xyz));
        vec2 g = ground();

        // Break up the shoreline at several scales so the wet edge follows the beach
        // instead of looking like a perfectly uniform strip.
        float shoreLarge = grain(g * 0.075);
        float shoreMid = grain(g * 0.24);
        float shoreFine = grain(g * 0.82);
        level += (shoreLarge - 0.5) * 0.34;
        level += (shoreMid - 0.5) * 0.13;
        level += (shoreFine - 0.5) * 0.035;

        // A soft transition keeps the wet/dry boundary from reading as a hard mask.
        wet = 1.0 - smoothstep(0.035, 0.58, level);

        // Low-frequency albedo variation reduces the tiled look without replacing
        // the supplied sand texture or adding another texture lookup.
        float macro = grain(g * 0.11) * 0.62 + grain(g * 0.31) * 0.38;
        float fine = grain(g * 2.1);
        float albedoBreakup = 0.88 + macro * 0.20 + (fine - 0.5) * 0.045;
        base *= albedoBreakup;

        // Moist sand is darker, smoother and less affected by the high-frequency
        // normal map; dry sand keeps the original roughness and surface detail.
        base *= 1.0 - 0.40 * wet;
        rough = mix(rough * (0.94 + macro * 0.12), 0.105, wet);
        n = normalize(mix(n, flatNormal, wet * 0.82));
    }
    if (material > 3.5 && material < 4.5) // footprints and drag marks pressed into the sand
    {
        vec2 st = ground() / 96.0 + 0.5;
        if (st.x > 0.0 && st.x < 1.0 && st.y > 0.0 && st.y < 1.0)
        {
            float e = 1.5 / 1024.0;
            float gx = texture2D(sandMap, st + vec2(e, 0.0)).r - texture2D(sandMap, st - vec2(e, 0.0)).r;
            float gz = texture2D(sandMap, st + vec2(0.0, e)).r - texture2D(sandMap, st - vec2(0.0, e)).r;
            vec3 x = gl_LightSource[4].position.xyz, y = gl_LightSource[2].position.xyz;
            n = normalize(n + (x * gx + cross(x, y) * gz) * 1.4);
            base *= 1.0 - 0.25 * texture2D(sandMap, st).r;
        }
    }
    if (material > 3.5 && material < 4.5) base *= vec3(0.84, 0.82, 0.79); // warm, restrained beach sand
    base = pow(base, vec3(2.2)); // do the light math in linear color
    vec3 eye = normalize(-position);
    float diffuse = max(dot(n, sun), 0.0);
    float lit = sunlight(max(dot(flatNormal, sun), 0.0));
    vec3 up = normalize(gl_LightSource[2].position.xyz);
    vec3 sunColor = gl_LightSource[6].diffuse.rgb;
    vec3 zenith = gl_LightSource[7].ambient.rgb, rim = gl_LightSource[6].specular.rgb;
    float facing = dot(n, up);

    // Light from the whole sky: blue from above, warm from the horizon on the sun's side.
    // This is what gives shadows their color.
    vec3 sunSide = sun - up * dot(sun, up);
    float toward = dot(n, sunSide / max(length(sunSide), 0.001)) * 0.5 + 0.5;
    vec3 around = mix(zenith, rim, 0.12 + 0.3 * toward * toward);
    vec3 skyLight = mix(around * 0.35, zenith * 0.75 + rim * 0.06, smoothstep(-0.4, 1.0, facing)) + 0.005;

    // Second bounce: sunlit sand throws warm light back up at trunks, rocks and leaves
    vec3 sand = vec3(0.52, 0.34, 0.17);
    float sunOnGround = max(dot(sun, up), 0.0) * 0.75 + 0.08;
    vec3 bounce = sand * (sunColor * sunOnGround + zenith * 0.5) * clamp(0.5 - 0.5 * facing, 0.0, 1.0) * 0.55;
    vec3 ambient = skyLight + bounce;

    // one physically based highlight model (GGX) for every surface
    vec3 halfway = normalize(sun + eye);
    float a2 = max(rough * rough * rough * rough, 0.0004);
    float nh = max(dot(n, halfway), 0.0), lh = max(dot(sun, halfway), 0.0);
    float spread = nh * nh * (a2 - 1.0) + 1.0;
    float fresnel = 0.04 + 0.96 * pow(1.0 - lh, 5.0);
    float shine = min(a2 / (spread * spread) * fresnel * 0.25 / max(lh * lh, 0.1), 6.0) * diffuse;
    if (material > 3.5 && material < 4.5) shine *= mix(0.22, 1.0, wet); // dry sand barely glints
    vec3 result = base * (ambient + sunColor * diffuse * lit) + sunColor * shine * lit;

    // every surface also mirrors a little of the sky around it, most at flat angles
    float up2 = dot(reflect(-eye, n), up);
    vec3 seen = up2 > 0.0 ? mix(rim * 0.8, zenith, sqrt(up2)) : mix(rim * 0.8, sand * sunColor * sunOnGround * 0.4, min(-up2 * 3.0, 1.0));
    float edge = 0.04 + (max(1.0 - rough, 0.04) - 0.04) * pow(1.0 - max(dot(n, eye), 0.0), 5.0);
    result += seen * edge * (1.0 - 0.7 * rough);
    float low = pow(1.0 - max(dot(n, eye), 0.0), 4.0);
    if (wet > 0.01) result = mix(result, mirrored(reflect(-eye, normalize(mix(n, flatNormal, 0.85))), up), wet * (0.08 + 0.75 * low)); // wet sand mirrors the orange sky
    vec3 toFire = gl_LightSource[1].position.xyz - position;
    float reach = dot(toFire, toFire);
    float glow = gl_LightSource[1].diffuse.r * max(dot(n, normalize(toFire)), 0.0) / (1.0 + 0.15 * reach);
    result += base * vec3(6.0, 2.2, 0.5) * glow;
    vec3 horizon = gl_LightSource[6].specular.rgb * 0.8;
    if ((material < 0.5 && color.g > color.r) || (material > 5.5 && material < 7.5 && base.g > base.r) || (material > 8.5 && material < 9.5)) // sunlight shines through leaves
        result += base * sunColor * pow(max(dot(-eye, sun), 0.0), 3.0) * 1.1 * (0.15 + 0.85 * lit);
    if (material > 4.5 && material < 5.5) // water reflects the sky more when you look at it from a low angle
    {
        float mirror = pow(1.0 - abs(dot(n, normalize(-position))), 3.0);
        float sparkle = pow(max(dot(reflect(-sun, n), normalize(-position)), 0.0), 200.0);
        result = mix(result, horizon, mirror) + sparkle * lit;
        alpha = mix(0.6, 0.95, mirror);
    }
    float fog = 1.0 - exp(-max(length(position) - 25.0, 0.0) * 0.0042); // same air as the scenery, so far palms match the hills
    // haze glows when you look toward the sun
    horizon += sunColor * 0.1 * pow(max(dot(-eye, sun), 0.0), 8.0);
    fog = max(fog, (1.0 - exp(-length(position) * 0.0022)) * 0.55);
    gl_FragColor = vec4(mix(result, horizon, fog), alpha);
}
