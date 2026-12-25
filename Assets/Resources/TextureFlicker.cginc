#ifndef CANDY_CRUISERS_TEXTURE_FLICKER
#define CANDY_CRUISERS_TEXTURE_FLICKER

half4 _TextureFlicker;

inline half3 ApplyTextureFlicker(half3 rgb)
{
    if (all(_TextureFlicker.xy == 1.0h)) return rgb;

    // Scale the distance from the brightest channel, preserving the ratios
    // between channels (hue). Limit chroma to value and value to one.
    half value = max(rgb.r, max(rgb.g, rgb.b));
    half chroma = value - min(rgb.r, min(rgb.g, rgb.b));
    half saturationScale = min(_TextureFlicker.x, value / max(chroma, 0.0001h));
    half valueScale = min(_TextureFlicker.y, 1.0h / max(value, 0.0001h));
    return (value - (value - rgb) * saturationScale) * valueScale;
}

#endif
