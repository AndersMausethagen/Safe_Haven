using UnityEngine;

/// <summary>
/// The GI flags a generated material gets with its emission. URP 17.7 (Unity 6.7) keeps <c>_EMISSION</c> on through its inspector's
/// validation only when <see cref="MaterialGlobalIlluminationFlags.RealtimeDirectEmission"/> is set: Baked Emission alone now loses
/// the glow the next time the material is imported or validated (URP's own upgrade V11 adds the flag, but only to URP's shaders).
/// </summary>
internal static class MaterialEmission
{
    public static MaterialGlobalIlluminationFlags Flags(bool on) =>
        on ? MaterialGlobalIlluminationFlags.BakedEmission | MaterialGlobalIlluminationFlags.RealtimeDirectEmission
           : MaterialGlobalIlluminationFlags.EmissiveIsBlack;
}
