// Usage (Play Haven (Isolated Saves) first): unity command script eval --file AgentScripts/CombatAnimationProbe/Enemies.eval.cs --timeout 60
// Writes to %TEMP%/CombatAnimationProbe; analyse with the .py scripts there (python analyse_player.py frames.csv / analyse_enemies.py).
// Docs/CombatAnimationAnalysis_2026-12-03.md. Never saves the game; the player is made invulnerable while it runs.
System.IO.Directory.CreateDirectory(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "CombatAnimationProbe"));
// Enemy animation probe: each creature fights a still, invulnerable player, then takes light, heavy and charged blows and dies.
// Records, per frame, the biggest bone step (root space), its AI state and base-layer state.
var player = Player.Current;
if (player == null) return "no player";
var go = player.gameObject;
var sm = go.GetComponent<PlayerStateMachine>();
var combat = go.GetComponent<PlayerCombat>();
var move = go.GetComponent<PlayerMovement>();
var input = go.GetComponent<PlayerInputHandler>();
if (input != null) input.enabled = false;
player.Health.AddInvulnerability(go);

string[] wanted = { "ForestBittenWolf", "Draug", "BarrowShieldbearer", "SmallMossTroll", "Huldra", "UndeadKnightFire", "LostMailA", "BlightBoar", "Rootling", "TrollRunt", "BlackWidow", "MossShaman", "StoneTroll" };
var defs = new System.Collections.Generic.Dictionary<string, MonsterDefinition>();
foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:MonsterDefinition"))
{
    var d = UnityEditor.AssetDatabase.LoadAssetAtPath<MonsterDefinition>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
    if (d != null) defs[d.name] = d;
}

var ci = System.Globalization.CultureInfo.InvariantCulture;
string F(float v) => v.ToString("0.####", ci);
var rows = new System.Text.StringBuilder("t,dt,label,ai,state,next,nt,maxstep,bone,second,hipy,rootspeed,aspeed,animspeed,lfx,lfy,lfz,rfx,rfy,rfz,rx,rz\n");
var log = new System.Text.StringBuilder();
string label = "setup";
bool done = false;
UnityEngine.GameObject current = null;
string outPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "CombatAnimationProbe") + @"\monsters.csv";
string logPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "CombatAnimationProbe") + @"\monsters_log.txt";
int actionSpeed = UnityEngine.Animator.StringToHash("ActionSpeed");

System.Collections.IEnumerator Sample()
{
    var eof = new UnityEngine.WaitForEndOfFrame();
    UnityEngine.Transform[] bones = null; UnityEngine.Vector3[] last = null; UnityEngine.GameObject of = null;
    UnityEngine.Animator anim = null; MonsterAI ai = null; UnityEngine.Vector3 lastRoot = UnityEngine.Vector3.zero;
    var names = new System.Collections.Generic.Dictionary<int, string>();
    while (!done)
    {
        yield return eof;
        if (current == null) { of = null; continue; }
        if (of != current)
        {
            of = current;
            ai = current.GetComponent<MonsterAI>();
            anim = current.GetComponentInChildren<UnityEngine.Animator>();
            var list = new System.Collections.Generic.List<UnityEngine.Transform>();
            foreach (var smr in current.GetComponentsInChildren<UnityEngine.SkinnedMeshRenderer>())
                foreach (var b in smr.bones) if (b != null && !list.Contains(b)) list.Add(b);
            bones = list.ToArray(); last = null;
            names.Clear();
            var ctrl = anim != null ? anim.runtimeAnimatorController : null;
            if (ctrl is UnityEngine.AnimatorOverrideController ov) ctrl = ov.runtimeAnimatorController;
            if (ctrl is UnityEditor.Animations.AnimatorController ac)
            {
                System.Action<UnityEditor.Animations.AnimatorStateMachine> walk = null;
                walk = m => { foreach (var s in m.states) names[s.state.nameHash] = s.state.name; foreach (var c in m.stateMachines) walk(c.stateMachine); };
                foreach (var l in ac.layers) walk(l.stateMachine);
            }
            log.Append(label + ": bones " + bones.Length + ", human " + (anim != null && anim.isHuman) + "\n");
            lastRoot = current.transform.position;
        }
        if (anim == null || ai == null) continue;
        var root = current.transform;
        float maxStep = 0, second = 0; string bone = "";
        var now = new UnityEngine.Vector3[bones.Length];
        for (int i = 0; i < bones.Length; i++)
        {
            if (bones[i] == null) continue;
            now[i] = root.InverseTransformPoint(bones[i].position);
            if (last != null)
            {
                float s = (now[i] - last[i]).magnitude;
                if (s > maxStep) { second = maxStep; maxStep = s; bone = bones[i].name; } else if (s > second) second = s;
            }
        }
        last = now;
        string N(int h) => names.TryGetValue(h, out var n) ? n : h.ToString();
        var st = anim.isActiveAndEnabled ? anim.GetCurrentAnimatorStateInfo(0) : default;
        string next = anim.isActiveAndEnabled && anim.IsInTransition(0) ? N(anim.GetNextAnimatorStateInfo(0).shortNameHash) : "";
        float dt = UnityEngine.Time.deltaTime;
        float rs = dt > 0 ? (new UnityEngine.Vector3(root.position.x - lastRoot.x, 0, root.position.z - lastRoot.z)).magnitude / dt : 0;
        lastRoot = root.position;
        var hips = anim.isHuman ? anim.GetBoneTransform(UnityEngine.HumanBodyBones.Hips) : null;
        var lf = anim.isHuman ? anim.GetBoneTransform(UnityEngine.HumanBodyBones.LeftFoot) : null;
        var rf = anim.isHuman ? anim.GetBoneTransform(UnityEngine.HumanBodyBones.RightFoot) : null;
        float aspeed = 0; foreach (var prm in anim.parameters) if (prm.nameHash == actionSpeed) aspeed = anim.GetFloat(actionSpeed);
        rows.Append(F(UnityEngine.Time.time)).Append(',').Append(F(dt)).Append(',').Append(label).Append(',').Append(ai.CurrentState).Append(',')
            .Append(N(st.shortNameHash)).Append(',').Append(next).Append(',').Append(F(st.normalizedTime)).Append(',').Append(F(maxStep)).Append(',').Append(bone)
            .Append(',').Append(F(second)).Append(',').Append(hips != null ? F(root.InverseTransformPoint(hips.position).y) : "").Append(',').Append(F(rs))
            .Append(',').Append(F(aspeed)).Append(',').Append(F(anim.speed));
        foreach (var t in new[] { lf, rf }) { if (t != null) rows.Append(',').Append(F(t.position.x)).Append(',').Append(F(t.position.y)).Append(',').Append(F(t.position.z)); else rows.Append(",,,"); }
        rows.Append(',').Append(F(root.position.x)).Append(',').Append(F(root.position.z)).Append('\n');
    }
}

UnityEngine.WaitForSeconds W(float s) => new UnityEngine.WaitForSeconds(s);
System.Collections.IEnumerator Press(float hold)
{
    if (current != null) { var to = current.transform.position - go.transform.position; to.y = 0; if (to.sqrMagnitude > 0.01f) move.SnapFacing(to.normalized); }
    sm.RequestAttack(); yield return W(hold); sm.ReleaseAttack();
}

System.Collections.IEnumerator Drive()
{
    var startPos = go.transform.position;
    foreach (string id in wanted)
    {
        if (!defs.TryGetValue(id, out var def) || def.Prefab == null) { log.Append("missing " + id + "\n"); continue; }
        var spawned = Cheats.Spawn(def.Prefab, 1, 4.5f);
        if (spawned.Count == 0) { log.Append("no spawn " + id + "\n"); continue; }
        current = spawned[0];
        var ai = current.GetComponent<MonsterAI>();
        label = id + ":engage";
        yield return W(0.3f);
        if (ai != null) ai.Engage(player.Health);
        yield return W(7f);
        label = id + ":light"; for (int i = 0; i < 3; i++) { yield return Press(0.05f); yield return W(0.45f); }
        yield return W(1.5f);
        label = id + ":heavy"; yield return Press(0.5f); yield return W(2.2f);
        label = id + ":charged"; yield return Press(1.5f); yield return W(3.0f);
        label = id + ":fight2"; yield return W(4f);
        label = id + ":death";
        var hp = current != null ? current.GetComponent<Damageable>() : null;
        if (hp != null && hp.IsAlive) hp.ApplyDamage(new DamageInfo(player.Combatant, null, hp.MaxHealth * 10f, DamageType.Physical, false, current.transform.position + UnityEngine.Vector3.up, current.transform.position - go.transform.position));
        yield return W(2.5f);
        if (current != null) UnityEngine.Object.Destroy(current);
        current = null;
        { var cc = go.GetComponent<UnityEngine.CharacterController>(); if (cc != null) cc.enabled = false; go.transform.position = startPos; if (cc != null) cc.enabled = true; }
        yield return W(0.5f);
    }
    done = true;
    System.IO.File.WriteAllText(outPath, rows.ToString());
    System.IO.File.WriteAllText(logPath, log.ToString() + "done\n");
    if (input != null) input.enabled = true;
}

combat.StartCoroutine(Sample());
combat.StartCoroutine(Drive());
return "started " + defs.Count + " definitions";
