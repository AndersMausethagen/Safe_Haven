#ifndef SAFE_HAVEN_WIND_GUSTS
#define SAFE_HAVEN_WIND_GUSTS
// Gust fronts rolling over the land like waves over the sea (0 = still, 1 = in a front), one field for everything the wind moves:
// the grass bends and shines in them (Grass.shader, its own scale and speed per material), the trees sway harder as one passes
// (TreeWind.shader, at the Haven's and the prologue's meadow numbers below), and the wind's sound swells (WindGusts.cs mirrors this
// arithmetic in C#: keep the two the same).
// Bands wider across the wind than along it travel downwind at a fixed speed; a broad, slowly drifting mask leaves calm patches
// between the windy ones. The distance travelled wraps every WIND_GUST_PERIOD metres, two phases half a period apart crossfading
// so the wrap never shows, which keeps the noise's inputs small (float precision) however long the session runs.

// The meadow grass's gust numbers (Short/Tall Grass: Gust Front Size 8 m, Gust Front Speed 5 m/s, Calm Patches 0.65).
#define WIND_GUST_SCALE 8.0
#define WIND_GUST_SPEED 5.0
#define WIND_GUST_CALM 0.65
#define WIND_GUST_PERIOD 256.0

float WindGustHash(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float WindGustNoise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(WindGustHash(i), WindGustHash(i + float2(1, 0)), f.x),
                lerp(WindGustHash(i + float2(0, 1)), WindGustHash(i + float2(1, 1)), f.x), f.y);
}

// One phase: the bands having travelled `travelled` metres downwind, times the windy/calm mask drifting slowly the same way.
float WindGustPhase(float2 xz, float2 direction, float2 across, float scale, float travelled, float calm)
{
    float2 p = float2((dot(xz, direction) - travelled) / scale, dot(xz, across) / (scale * 2.2));
    float n = WindGustNoise(p) * 0.65 + WindGustNoise(p * 2.3 + 7.31) * 0.35;
    float front = smoothstep(0.42, 0.78, n);
    float patch = WindGustNoise(xz / (scale * 3.5) - direction * (travelled * 0.08 / scale) + 3.17);
    return front * lerp(1.0, smoothstep(0.3, 0.7, patch), calm);
}

// The gust at a point (world XZ) at a time (seconds), the wind blowing along `direction` (unit, world XZ).
float WindGustFront(float2 xz, float2 direction, float scale, float speed, float calm, float time)
{
    float2 across = float2(-direction.y, direction.x);
    scale = max(scale, 1.0);
    float travelled = time * speed;
    float a = fmod(travelled, WIND_GUST_PERIOD), b = fmod(travelled + WIND_GUST_PERIOD * 0.5, WIND_GUST_PERIOD);
    float weightA = 1.0 - abs(a / WIND_GUST_PERIOD * 2.0 - 1.0); // 0 at its wrap, when b is at its middle
    return WindGustPhase(xz, direction, across, scale, a, calm) * weightA
         + WindGustPhase(xz + 97.3, direction, across, scale, b, calm) * (1.0 - weightA);
}
#endif
