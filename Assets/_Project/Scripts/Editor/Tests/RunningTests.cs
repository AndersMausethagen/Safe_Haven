using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>Running on foot (PlayerRunning, RunningGait) and the sprint it plays (AgentScripts/BuildRunning.cs).</summary>
public sealed class RunningTests
{
    private const float AgainFrom = 0.3f;

    [Test]
    public void Runs_OnlyWhenAskedFreeAndWithStamina()
    {
        var gait = new RunningGait();
        Assert.IsTrue(gait.Tick(true, true, 1f, AgainFrom));
        Assert.IsFalse(gait.Tick(false, true, 1f, AgainFrom), "Let go of the key: no run.");
        Assert.IsFalse(gait.Tick(true, false, 1f, AgainFrom), "A swing, a guard or a swim stops it.");
        Assert.IsFalse(gait.Tick(true, true, 0f, AgainFrom), "No stamina, no run.");
    }

    [Test]
    public void RunningDry_LeavesThePlayerWinded_UntilTheBarIsBackToRunAgainFrom()
    {
        var gait = new RunningGait();
        gait.Tick(true, true, 0.05f, AgainFrom);
        Assert.IsFalse(gait.Tick(true, true, 0f, AgainFrom), "Run dry.");
        Assert.IsTrue(gait.Winded);

        // The bar refills while the key is held: a tenth isn't enough, so the run doesn't stutter on and off at the bottom.
        Assert.IsFalse(gait.Tick(true, true, 0.1f, AgainFrom));
        Assert.IsFalse(gait.Tick(true, true, AgainFrom - 0.01f, AgainFrom));
        Assert.IsTrue(gait.Tick(true, true, AgainFrom, AgainFrom), "Back to Run Again From: running again.");
        Assert.IsFalse(gait.Winded);
    }

    [Test]
    public void AnEmptyBarWithoutRunning_DoesNotWind()
    {
        // Emptied by dodges, not a run: the player may run as soon as there is any stamina.
        var gait = new RunningGait();
        Assert.IsFalse(gait.Tick(false, true, 0f, AgainFrom));
        Assert.IsTrue(gait.Tick(true, true, 0.05f, AgainFrom));
    }

    [Test]
    public void Dodge_ATapOnlyDodges_HeldItRunsOn()
    {
        Assert.IsFalse(RunningGait.DodgeHeld(true, 0.1f, 0.3f), "A tap is a dodge.");
        Assert.IsTrue(RunningGait.DodgeHeld(true, 0.3f, 0.3f));
        Assert.IsFalse(RunningGait.DodgeHeld(false, 2f, 0.3f), "Let go: no run.");
    }

    [Test]
    public void ToggleRun_APressRuns_AnotherStops_AndStoppingOrRunningDryPutsItOff()
    {
        Assert.IsTrue(RunningGait.Toggled(false, true, true, true, false), "A press runs.");
        Assert.IsTrue(RunningGait.Toggled(true, false, true, true, false), "It stays on with no key held.");
        Assert.IsFalse(RunningGait.Toggled(true, true, true, true, false), "Another press stops it.");
        Assert.IsFalse(RunningGait.Toggled(true, false, false, true, false), "Coming to a stop puts it off.");
        Assert.IsFalse(RunningGait.Toggled(true, false, true, true, true), "Running dry puts it off.");
        Assert.IsFalse(RunningGait.Toggled(false, false, true, true, false), "Off stays off until a press, whatever the stick does.");
        // The key a moment before the stick: pressed standing, it waits for the first step.
        bool on = RunningGait.Toggled(false, true, false, false, false);
        Assert.IsTrue(on, "Pressed while standing: still on.");
        Assert.IsTrue(RunningGait.Toggled(on, false, true, false, false), "And running from the first step.");
    }

    [Test]
    public void EveryLocomotionTree_ReachesTheSprintClipAtTheSpeedOfARun()
    {
        var settings = AssetDatabase.LoadAssetAtPath<PlayerMovementSettings>("Assets/_Project/Data/Player/PlayerMovementSettings.asset");
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/_Project/Animation/Controllers/PlayerAnimator.controller");
        Assert.IsNotNull(settings);
        Assert.IsNotNull(controller);
        float run = settings.MoveSpeed * settings.RunSpeed;
        Assert.Greater(run, 4.8f, "A run is faster than the run clip's own speed, or the sprint never plays.");

        int trees = 0;
        foreach (ChildAnimatorState child in controller.layers[0].stateMachine.states)
        {
            if (child.state.name != "Locomotion" || !(child.state.motion is BlendTree top))
            {
                continue;
            }

            foreach (ChildMotion stance in top.children)
            {
                var tree = (BlendTree)stance.motion;
                ChildMotion last = tree.children[tree.children.Length - 1];
                Assert.AreEqual("Sprint_Forward", last.motion.name, tree.name);
                Assert.AreEqual(run, last.threshold, 0.01f, $"{tree.name}: rerun AgentScripts/BuildRunning.cs after changing the run speed.");
                trees++;
            }
        }

        Assert.AreEqual(5, trees, "One plain locomotion tree a stance.");

        // The weapon-drawn strafe trees: the sprint straight ahead, at the run's speed.
        int strafes = 0;
        foreach (ChildAnimatorState child in controller.layers[0].stateMachine.states)
        {
            if (child.state.name == "Combat Locomotion" && child.state.motion is BlendTree combat)
            {
                strafes += StrafesWithSprint(combat, run);
            }
        }

        Assert.AreEqual(5, strafes, "One combat strafe tree a stance, each reaching the sprint straight ahead.");
    }

    private static int StrafesWithSprint(BlendTree tree, float run)
    {
        int found = 0;
        foreach (ChildMotion child in tree.children)
        {
            if (child.motion is BlendTree inner)
            {
                found += StrafesWithSprint(inner, run);
            }
            else if (tree.name.StartsWith("Combat Strafe") && child.motion != null && child.motion.name == "Sprint_Forward")
            {
                Assert.AreEqual(0f, child.position.x, 0.01f, tree.name);
                Assert.AreEqual(run, child.position.y, 0.01f, $"{tree.name}: rerun AgentScripts/BuildRunning.cs after changing the run speed.");
                found++;
            }
        }

        return found;
    }

    [Test]
    public void ThePlayer_CanRun()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Characters/PlayerArmature.prefab");
        Assert.IsNotNull(prefab.GetComponent<PlayerRunning>(), "PlayerArmature needs PlayerRunning (AgentScripts/BuildRunning.cs).");
    }
}
