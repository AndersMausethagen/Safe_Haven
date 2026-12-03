// Usage (Play Haven (Isolated Saves) first): unity command script eval --file AgentScripts/CombatAnimationProbe/PlayerMoves.eval.cs --timeout 60
// Writes to %TEMP%/CombatAnimationProbe; analyse with the .py scripts there (python analyse_player.py frames.csv / analyse_enemies.py).
// Docs/CombatAnimationAnalysis_2026-12-03.md. Never saves the game; the player is made invulnerable while it runs.
System.IO.Directory.CreateDirectory(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "CombatAnimationProbe"));
// Player combat animation probe: drives every weapon family through its moves by the real input path
// (PlayerStateMachine) and records the final pose each frame (after IK) plus the swing layers' states.
var player = Player.Current;
if (player == null) return "no player";
var go = player.gameObject;
var sm = go.GetComponent<PlayerStateMachine>();
var combat = go.GetComponent<PlayerCombat>();
var guard = go.GetComponent<PlayerGuard>();
var dodge = go.GetComponent<PlayerDodge>();
var move = go.GetComponent<PlayerMovement>();
var anim = go.GetComponentInChildren<UnityEngine.Animator>();
var input = go.GetComponent<PlayerInputHandler>();
if (input != null) input.enabled = false;
var startPos = go.transform.position;

// State names by hash, from the controller.
var names = new System.Collections.Generic.Dictionary<int, string>();
var ctrl = anim.runtimeAnimatorController as UnityEditor.Animations.AnimatorController;
if (ctrl == null && anim.runtimeAnimatorController is UnityEngine.AnimatorOverrideController ov)
    ctrl = ov.runtimeAnimatorController as UnityEditor.Animations.AnimatorController;
System.Action<UnityEditor.Animations.AnimatorStateMachine> walk = null;
walk = m => {
    foreach (var s in m.states) names[s.state.nameHash] = s.state.name;
    foreach (var c in m.stateMachines) walk(c.stateMachine);
};
foreach (var l in ctrl.layers) walk(l.stateMachine);
string N(int h) => names.TryGetValue(h, out var n) ? n : h.ToString();

int[] layers = { 0, anim.GetLayerIndex("Upper Body"), anim.GetLayerIndex("Attack Arms"), anim.GetLayerIndex("Combat Full Body") };
var bones = new[] { UnityEngine.HumanBodyBones.Hips, UnityEngine.HumanBodyBones.Chest, UnityEngine.HumanBodyBones.Head,
    UnityEngine.HumanBodyBones.LeftHand, UnityEngine.HumanBodyBones.RightHand, UnityEngine.HumanBodyBones.LeftFoot,
    UnityEngine.HumanBodyBones.RightFoot, UnityEngine.HumanBodyBones.LeftLowerArm, UnityEngine.HumanBodyBones.RightLowerArm };
var bt = new UnityEngine.Transform[bones.Length];
for (int i = 0; i < bones.Length; i++) bt[i] = anim.GetBoneTransform(bones[i]);
int actionSpeed = UnityEngine.Animator.StringToHash("ActionSpeed");

// Weapons to try: item assets that carry each weapon definition.
string[] wanted = { "WornSword", "WoodsmansAxe", "FangDagger", "IronGreatsword", "IronWarhammer", "Spear", "Greataxe", "KnottedClub", "RunicStaff", "Fists", "WornSword+RoundShield" };
var items = new System.Collections.Generic.Dictionary<string, ItemDefinition>();
foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:ItemDefinition"))
{
    var it = UnityEditor.AssetDatabase.LoadAssetAtPath<ItemDefinition>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
    if (it == null) continue;
    if (it.IsWeapon && it.Weapon != null && !items.ContainsKey(it.Weapon.name)) items[it.Weapon.name] = it;
    if (it.name == "RoundShield" || (it.IsWeapon && it.Weapon != null && it.Weapon.name == "RoundShield")) items["RoundShield"] = it;
}

string label = "setup";
var rows = new System.Text.StringBuilder();
rows.Append("t,frame,dt,label,rx,ry,rz,yaw");
foreach (var b in bones) rows.Append($",{b}_x,{b}_y,{b}_z");
rows.Append(",L0w,L0s,L0t,L0n,L1w,L1s,L1t,L1n,L2w,L2s,L2t,L2n,L3w,L3s,L3t,L3n,aspeed,atk,wind,tth,dodging,guarding,flinch,hspeed,kind\n");
bool done = false;
string outPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "CombatAnimationProbe") + @"\frames.csv";
string logPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "CombatAnimationProbe") + @"\log.txt";
var log = new System.Text.StringBuilder();
var ci = System.Globalization.CultureInfo.InvariantCulture;
string F(float v) => v.ToString("0.####", ci);

System.Collections.IEnumerator Sample()
{
    var eof = new UnityEngine.WaitForEndOfFrame();
    while (!done)
    {
        yield return eof;
        var root = go.transform;
        rows.Append(F(UnityEngine.Time.time)).Append(',').Append(UnityEngine.Time.frameCount).Append(',').Append(F(UnityEngine.Time.deltaTime)).Append(',').Append(label);
        rows.Append(',').Append(F(root.position.x)).Append(',').Append(F(root.position.y)).Append(',').Append(F(root.position.z)).Append(',').Append(F(root.eulerAngles.y));
        foreach (var t in bt)
        {
            var p = t != null ? root.InverseTransformPoint(t.position) : UnityEngine.Vector3.zero;
            rows.Append(',').Append(F(p.x)).Append(',').Append(F(p.y)).Append(',').Append(F(p.z));
        }
        foreach (int li in layers)
        {
            if (li < 0) { rows.Append(",,,,"); continue; }
            var st = anim.GetCurrentAnimatorStateInfo(li);
            string next = anim.IsInTransition(li) ? N(anim.GetNextAnimatorStateInfo(li).shortNameHash) : "";
            rows.Append(',').Append(F(anim.GetLayerWeight(li))).Append(',').Append(N(st.shortNameHash)).Append(',').Append(F(st.normalizedTime)).Append(',').Append(next);
        }
        rows.Append(',').Append(F(anim.GetFloat(actionSpeed))).Append(',').Append(combat.IsAttacking ? 1 : 0).Append(',').Append(combat.IsWindingUp ? 1 : 0)
            .Append(',').Append(F(combat.IsAttacking ? combat.TimeToHit : -1f)).Append(',').Append(dodge != null && dodge.IsDodging ? 1 : 0)
            .Append(',').Append(guard != null && guard.IsGuarding ? 1 : 0).Append(',').Append(combat.IsFlinching ? 1 : 0)
            .Append(',').Append(F(move.HorizontalSpeed)).Append(',').Append(combat.ActiveAttack != null ? combat.ActiveAttack.name : "").Append('\n');
    }
}

UnityEngine.WaitForSeconds W(float s) => new UnityEngine.WaitForSeconds(s);

System.Collections.IEnumerator Press(float hold)
{
    sm.RequestAttack();
    yield return W(hold);
    sm.ReleaseAttack();
}

System.Collections.IEnumerator Drive()
{
    var bag = player.Bag.Container;
    player.Health.AddInvulnerability(log);
    foreach (string w in wanted)
    {
        string[] parts = w.Split('+');
        player.Equipment.Unequip(GearSlot.OffHand);
        if (parts[0] == "Fists") player.Equipment.Unequip(GearSlot.MainHand);
        else if (items.TryGetValue(parts[0], out var item)) { bag.AddStack(new ItemStack(item, 1)); player.Equipment.EquipFromBag(item); }
        else { log.Append("missing " + w + "\n"); continue; }
        if (parts.Length > 1 && items.TryGetValue(parts[1], out var off)) { bag.AddStack(new ItemStack(off, 1)); player.Equipment.EquipFromBag(off); }
        log.Append(w + " -> " + (combat.Weapon != null ? combat.Weapon.name : "null") + "\n");
        label = w + ":equip"; yield return W(1.5f);

        label = w + ":chain";
        for (int i = 0; i < 7; i++) { yield return Press(0.05f); yield return W(0.22f); }
        yield return W(2.0f);
        label = w + ":single"; yield return Press(0.05f); yield return W(1.8f);
        label = w + ":heavy"; yield return Press(0.5f); yield return W(2.2f);
        label = w + ":charged"; yield return Press(1.5f); yield return W(2.4f);
        label = w + ":heavychain"; yield return Press(0.5f); yield return W(0.25f); yield return Press(0.4f); yield return W(2.4f);
        label = w + ":dodgecancel"; yield return Press(0.05f); yield return W(0.06f); sm.RequestDodge(); yield return W(1.6f);
        label = w + ":lightdodge"; yield return Press(0.05f); yield return W(0.45f); sm.RequestDodge(); yield return W(1.6f);
        label = w + ":guardcounter"; sm.RequestGuard(true); yield return W(0.7f); yield return Press(0.05f); yield return W(0.1f); sm.RequestGuard(false); yield return W(1.8f);
        label = w + ":guardcut"; yield return Press(0.05f); yield return W(0.35f); sm.RequestGuard(true); yield return W(0.5f); sm.RequestGuard(false); yield return W(1.2f);
        var fwd = go.transform.forward; fwd.y = 0; fwd.Normalize();
        label = w + ":walkswing"; move.SetMovementInput(fwd); yield return W(0.7f);
        for (int i = 0; i < 3; i++) { yield return Press(0.05f); yield return W(0.3f); }
        yield return W(1.2f); move.SetMovementInput(UnityEngine.Vector3.zero); yield return W(1.4f);
        var right = go.transform.right; right.y = 0; right.Normalize();
        label = w + ":strafeswing"; move.SetMovementInput(right); yield return W(0.7f);
        for (int i = 0; i < 2; i++) { yield return Press(0.05f); yield return W(0.3f); }
        yield return W(1.0f); move.SetMovementInput(UnityEngine.Vector3.zero); yield return W(1.4f);
        label = w + ":swingthenwalk"; yield return Press(0.05f); yield return W(0.5f); move.SetMovementInput(-fwd); yield return W(1.2f); move.SetMovementInput(UnityEngine.Vector3.zero); yield return W(1.2f);
        // Turn back to where it started, so later steps stay in the same open ground.
        { var cc = go.GetComponent<UnityEngine.CharacterController>(); if (cc != null) cc.enabled = false; go.transform.position = startPos; if (cc != null) cc.enabled = true; }
        label = w + ":rest"; yield return W(0.6f);
    }
    // A hit while idle, mid wind-up, and a knockdown, with the sword.
    player.Health.RemoveInvulnerability(log);
    if (items.TryGetValue("WornSword", out var sword)) { player.Equipment.EquipFromBag(sword); }
    yield return W(1.2f);
    var hitDir = -go.transform.forward;
    DamageInfo Blow(float amount) => new DamageInfo(null, null, amount, DamageType.Physical, false, go.transform.position + UnityEngine.Vector3.up, hitDir);
    label = "hit:idle"; player.Health.ApplyDamage(Blow(14f)); yield return W(1.6f); player.Health.Heal(1000f);
    label = "hit:windup"; yield return Press(0.05f); yield return W(0.08f); player.Health.ApplyDamage(Blow(14f)); yield return W(1.6f); player.Health.Heal(1000f);
    label = "hit:heavy"; yield return Press(0.5f); player.Health.ApplyDamage(Blow(14f)); yield return W(1.6f); player.Health.Heal(1000f);
    label = "hit:big"; player.Health.ApplyDamage(Blow(player.Health.MaxHealth * 0.3f)); yield return W(2.0f); player.Health.Heal(1000f);
    label = "hit:knockdown"; player.Health.ApplyDamage(Blow(player.Health.MaxHealth * 0.4f)); yield return W(4.0f); player.Health.Heal(1000f);
    label = "end"; yield return W(0.5f);
    done = true;
    System.IO.File.WriteAllText(outPath, rows.ToString());
    System.IO.File.WriteAllText(logPath, log.ToString() + "done\n");
    if (input != null) input.enabled = true;
}

combat.StartCoroutine(Sample());
combat.StartCoroutine(Drive());
return "started; items found: " + items.Count + "; state names " + names.Count + "; layers " + string.Join("/", layers);
