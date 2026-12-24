// What differs between the graphics backends. Include it in every shader with a technique.
// MonoGame defines SM6 when building for Vulkan or DirectX 12, SM4 for DirectX 11.
#ifndef OBSIDIAN_PLATFORM_FXH
#define OBSIDIAN_PLATFORM_FXH

#ifdef SM6
    #define VS_40 vs_6_0
    #define PS_40 ps_6_0
    #define VS_50 vs_6_0
    #define PS_50 ps_6_0
    // condition ? a : b on vectors.
    #define SELECT(condition, a, b) select(condition, a, b)
#else
    #define VS_40 vs_4_0
    #define PS_40 ps_4_0
    #define VS_50 vs_5_0
    #define PS_50 ps_5_0
    #define SELECT(condition, a, b) ((condition) ? (a) : (b))
#endif

#endif
