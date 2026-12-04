// Gust fronts on the meadows' grass (the user, 2026-12-04: wind moving through grass "like waves in the ocean in patches"; world
// review artist A). The generated Short and Tall Grass (Art/Generated/Grass) grow on the Haven, the prologue meadow and its backdrop,
// and the story demo: milder than Troll Valley's 1 m meadow, as these are shorter summer lawns.
var tall = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Material>("Assets/_Project/Art/Generated/Grass/Tall Grass.mat");
tall.SetFloat("_GustStrength", 0.28f); tall.SetFloat("_GustScale", 8f); tall.SetFloat("_GustSpeed", 5f);
tall.SetFloat("_GustSheen", 0.28f); tall.SetColor("_SheenColor", new UnityEngine.Color(0.72f, 0.76f, 0.52f)); tall.SetFloat("_CalmPatches", 0.65f);
var shortGrass = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Material>("Assets/_Project/Art/Generated/Grass/Short Grass.mat");
shortGrass.SetFloat("_GustStrength", 0.12f); shortGrass.SetFloat("_GustScale", 8f); shortGrass.SetFloat("_GustSpeed", 5f);
shortGrass.SetFloat("_GustSheen", 0.18f); shortGrass.SetColor("_SheenColor", new UnityEngine.Color(0.72f, 0.76f, 0.52f)); shortGrass.SetFloat("_CalmPatches", 0.65f);
UnityEditor.EditorUtility.SetDirty(tall); UnityEditor.EditorUtility.SetDirty(shortGrass);
UnityEditor.AssetDatabase.SaveAssets();
return "gusts on " + tall.name + ", " + shortGrass.name;
