#version 120
varying vec2 uv;
varying vec3 info;
uniform sampler2D flipbook; // 8 x 8 frames of a real fire simulation

vec3 frame(float i)
{
    i = mod(i, 64.0);
    vec2 cell = vec2(mod(i, 8.0), 7.0 - floor(i / 8.0));
    return texture2D(flipbook, (cell + clamp(uv * 0.5 + 0.5, 0.01, 0.99)) / 8.0).rgb;
}

void main()
{
    float t = gl_LightSource[0].diffuse.r;
    if (info.b > 0.5) // glowing spark
    {
        if (length(uv) > 1.0) discard;
        gl_FragColor = vec4(6.0, 2.2, 0.4, 1.0 - info.r);
        return;
    }
    float at = t * 22.0 + info.r * 64.0;
    vec3 c = mix(frame(floor(at)), frame(floor(at) + 1.0), fract(at));
    c = pow(c, vec3(1.7)) * info.g; // linear light: the bright core can bloom
    gl_FragColor = vec4(c, 1.0);
}
