// Usage (Play Haven (Isolated Saves) first): unity command script eval --file AgentScripts/CombatAnimationProbe/FilmBlows.eval.cs --timeout 60
// Writes to %TEMP%/CombatAnimationProbe; analyse with the .py scripts there (python analyse_player.py frames.csv / analyse_enemies.py).
// Docs/CombatAnimationAnalysis_2026-12-03.md. Never saves the game; the player is made invulnerable while it runs.
System.IO.Directory.CreateDirectory(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "CombatAnimationProbe"));
// Films swings from the side: every frame from the press to 0.3 s after the blow, marking the blow frame.
var player = Player.Current; var go = player.gameObject;
var sm = go.GetComponent<PlayerStateMachine>(); var combat = go.GetComponent<PlayerCombat>();
var input = go.GetComponent<PlayerInputHandler>(); if (input != null) input.enabled = false;
var items = new System.Collections.Generic.Dictionary<string, ItemDefinition>();
foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:ItemDefinition"))
{
    var it = UnityEditor.AssetDatabase.LoadAssetAtPath<ItemDefinition>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
    if (it != null && it.IsWeapon && it.Weapon != null && !items.ContainsKey(it.Weapon.name)) items[it.Weapon.name] = it;
}
string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "CombatAnimationProbe") + @"\film";
System.IO.Directory.CreateDirectory(dir);
var camGo = new UnityEngine.GameObject("ProbeSideCam");
var cam = camGo.AddComponent<UnityEngine.Camera>();
cam.fieldOfView = 40f; cam.nearClipPlane = 0.1f; cam.enabled = false;
var rt = new UnityEngine.RenderTexture(400, 400, 24); cam.targetTexture = rt;
var tex = new UnityEngine.Texture2D(400, 400, UnityEngine.TextureFormat.RGB24, false);
var log = new System.Text.StringBuilder();
// (weapon, presses before the filmed one, hold seconds of the filmed press)
var shots = new (string w, int before, float hold)[] { ("Greataxe", 0, 0.05f), ("Greataxe", 1, 0.05f), ("IronWarhammer", 0, 0.05f), ("KnottedClub", 0, 0.5f), ("WornSword", 1, 0.05f), ("WoodsmansAxe", 0, 0.05f) };
void Shoot(string name)
{
    var t = go.transform;
    cam.transform.position = t.position + t.right * 3.6f + UnityEngine.Vector3.up * 1.3f + t.forward * 0.6f;
    cam.transform.LookAt(t.position + UnityEngine.Vector3.up * 1.0f + t.forward * 0.6f);
    cam.Render();
    var prev = UnityEngine.RenderTexture.active; UnityEngine.RenderTexture.active = rt;
    tex.ReadPixels(new UnityEngine.Rect(0, 0, 400, 400), 0, 0); tex.Apply();
    UnityEngine.RenderTexture.active = prev;
    System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".png"), UnityEngine.ImageConversion.EncodeToPNG(tex));
}
System.Collections.IEnumerator Run()
{
    var eof = new UnityEngine.WaitForEndOfFrame();
    int n = 0;
    foreach (var s in shots)
    {
        if (items.TryGetValue(s.w, out var item)) { player.Bag.Container.AddStack(new ItemStack(item, 1)); player.Equipment.EquipFromBag(item); }
        yield return new UnityEngine.WaitForSeconds(1.6f);
        for (int i = 0; i < s.before; i++) { sm.RequestAttack(); yield return new UnityEngine.WaitForSeconds(0.05f); sm.ReleaseAttack(); yield return new UnityEngine.WaitForSeconds(0.2f); }
        sm.RequestAttack(); float released = UnityEngine.Time.time + s.hold; bool rel = false;
        bool wasWind = false; int frame = 0; float after = -1f; float start = UnityEngine.Time.time; int blows = 0;
        while (UnityEngine.Time.time - start < 4f)
        {
            yield return eof;
            if (!rel && UnityEngine.Time.time >= released) { sm.ReleaseAttack(); rel = true; }
            bool wind = combat.IsWindingUp;
            bool blow = wasWind && !wind && combat.IsAttacking;
            string kind = combat.ActiveAttack != null ? combat.ActiveAttack.name : "-";
            Shoot($"{n:00}_{s.w}_{frame:000}" + (blow ? "_BLOW" : "") + $"_{kind.Replace(' ', '-')}");
            if (blow) { blows++; log.Append($"{n} {s.w} {kind} blow at frame {frame}\n"); if (blows > s.before) after = UnityEngine.Time.time + 0.3f; }
            frame++;
            if (after > 0 && UnityEngine.Time.time > after) break;
            wasWind = wind;
        }
        n++;
        yield return new UnityEngine.WaitForSeconds(1.2f);
    }
    System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "log.txt"), log.ToString() + "done\n");
    UnityEngine.Object.Destroy(camGo); rt.Release();
    if (input != null) input.enabled = true;
}
combat.StartCoroutine(Run());
return "filming";
