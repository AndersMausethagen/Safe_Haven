using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;

/// <summary>
/// Humanoid monsters' feet keep up with the ground (HumanoidStrides; combat animation analysis 2026-12-03, B7): every humanoid body's
/// Walk and Run Clip Speed are what its own walk and run clips' feet cover, measured on its body.
/// </summary>
public sealed class HumanoidStrideTests
{
    [Test]
    public void EveryHumanoidBody_KnowsWhatItsOwnFeetCover()
    {
        List<HumanoidStrides.Fit> fits = HumanoidStrides.MeasureAll();
        Assert.Greater(fits.Count, 10, "the humanoid monsters were found");
        var problems = new List<string>();
        foreach (HumanoidStrides.Fit fit in fits)
        {
            var driver = new SerializedObject(fit.Driver);
            float walk = driver.FindProperty("walkClipSpeed").floatValue;
            float run = driver.FindProperty("runClipSpeed").floatValue;
            if (UnityEngine.Mathf.Abs(walk - fit.Walk) > 0.08f * fit.Walk || UnityEngine.Mathf.Abs(run - fit.Run) > 0.08f * fit.Run)
            {
                problems.Add($"{fit.Prefab}: walk {walk:0.00} (feet {fit.Walk:0.00}), run {run:0.00} (feet {fit.Run:0.00})");
            }
        }

        Assert.IsEmpty(problems, "run Safe Haven › Tools › Fit Humanoid Strides\n" + string.Join("\n", problems));
    }
}
