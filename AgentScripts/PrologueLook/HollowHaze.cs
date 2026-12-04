// Prologue: morning haze lying in the hollows (world review 2026-12-04, artist P1 "grade, haze"). The meadow's own local volume
// (Prologue Meadow Morning) anchors the atmosphere's fog to the lake's level instead of following the ground: thick over the river,
// the lake and the gorge, thinning fast with height (Height Falloff), so the rises and the camp stand clear in the morning light.
// Only the meadow (the volume's box, blending in over 30 m): the shared Global Volume and the forest keep theirs. The weather
// decides whether there is fog at all (none on a clear morning, by design): this shapes the misty mornings', at about the old
// density in the hollows (0.03 against 0.025 following the ground) and clearing off the rises. Judged in Play in Fog weather. Idempotent.
var profile = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.VolumeProfile>("Assets/_Project/Data/Prologue/Prologue Meadow Morning.asset");
if (!profile.TryGet<AtmosphericFog>(out var fog)) { fog = profile.Add<AtmosphericFog>(false); UnityEditor.AssetDatabase.AddObjectToAsset(fog, profile); }
fog.active = true;
fog.followTerrain.Override(0f);
fog.baseHeight.Override(12.5f);
fog.heightFalloff.Override(0.3f);
fog.density.Override(0.03f);
fog.weatherInfluence.overrideState = false; // the weather decides how much fog there is (none on a clear morning)
UnityEditor.EditorUtility.SetDirty(fog); UnityEditor.EditorUtility.SetDirty(profile);
UnityEditor.AssetDatabase.SaveAssets();
return "haze: base 12.5 falloff 0.3 density 0.03";
