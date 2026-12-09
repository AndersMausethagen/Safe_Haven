using NUnit.Framework;
using UnityEngine;

/// <summary>Layout Rules › Erosion on a raid's ground: off, the heights are exactly as before; on, the walked ground (trails,
/// clearings) and the steep walls keep their shape, which is what a player reads from the camera above, and the gentle wild
/// ground is what wears.</summary>
public sealed class RaidErosionTests
{
    private const int Resolution = 257;

    private static (float[,] Off, float[,] On, RaidLayoutField Field) Build(string asset, int seed)
    {
        var source = UnityEditor.AssetDatabase.LoadAssetAtPath<RaidLayoutRules>(asset);
        Assume.That(source, Is.Not.Null, asset);
        float[,] Heights(float amount, out RaidLayoutField field)
        {
            RaidLayoutRules rules = Object.Instantiate(source);
            try
            {
                var serialized = new UnityEditor.SerializedObject(rules);
                serialized.FindProperty("erosion").floatValue = amount;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                RaidLayoutPlan plan = RaidLayoutPlanner.Plan(rules, 200f, seed, 0);
                field = RaidLayoutField.Build(plan, rules);
                return field.Metres(Resolution, out _);
            }
            finally
            {
                Object.DestroyImmediate(rules);
            }
        }

        float[,] off = Heights(0f, out RaidLayoutField offField);
        float[,] on = Heights(1f, out _);
        return (off, on, offField);
    }

    [Test]
    public void TheRaidsAsTheyStand_HaveNoErosion()
    {
        foreach (string name in new[] { "MistyWoods", "MossMarsh", "TrollValley" })
        {
            var rules = UnityEditor.AssetDatabase.LoadAssetAtPath<RaidLayoutRules>($"Assets/_Project/Data/Raids/Maps/{name} Layout.asset");
            Assert.AreEqual(0f, rules.Erosion, $"{name}: tried in Troll Valley from the top-down camera (2026-12-09), no clearer and +0.4 s a load");
        }
    }

    [Test]
    public void Erosion_WearsTheWildGround_AndLeavesTrailsClearingsAndWallsAsTheyWere()
    {
        (float[,] off, float[,] on, RaidLayoutField field) = Build("Assets/_Project/Data/Raids/Maps/TrollValley Layout.asset", 4242);
        float step = 200f / (Resolution - 1);
        float wild = 0f, walked = 0f, walls = 0f;
        for (int row = 1; row < Resolution - 1; row++)
        {
            for (int column = 1; column < Resolution - 1; column++)
            {
                float change = Mathf.Abs(on[row, column] - off[row, column]);
                float u = column / (Resolution - 1f), v = row / (Resolution - 1f);
                float dx = (off[row, column + 1] - off[row, column - 1]) / (2f * step);
                float dy = (off[row + 1, column] - off[row - 1, column]) / (2f * step);
                float slope = Mathf.Atan(Mathf.Sqrt(dx * dx + dy * dy)) * Mathf.Rad2Deg;
                if (field.WalkedDistance(u, v) < 2f) walked = Mathf.Max(walked, change);
                else if (slope > 40f) walls = Mathf.Max(walls, change);
                else wild = Mathf.Max(wild, change);
            }
        }

        Assert.Greater(wild, 0.2f, "the gentle wild ground wears");
        Assert.AreEqual(0f, walked, 1e-4f, "trails and clearings keep their level");
        Assert.Less(walls, 0.05f, "the walls keep their edges (read from above)");
    }

    [Test]
    public void InAFen_TheLowShoreKeepsItsLevel_AndNoDryGroundSinksUnderTheWater()
    {
        (float[,] off, float[,] on, RaidLayoutField field) = Build("Assets/_Project/Data/Raids/Maps/MossMarsh Layout.asset", 4242);
        float water = field.FenWater;
        Assume.That(UnityEditor.AssetDatabase.LoadAssetAtPath<RaidLayoutRules>("Assets/_Project/Data/Raids/Maps/MossMarsh Layout.asset").Fen.enabled);
        int shore = 0, worn = 0;
        for (int row = 0; row < Resolution; row++)
        {
            for (int column = 0; column < Resolution; column++)
            {
                float before = off[row, column], after = on[row, column];
                if (before >= water && before < water + 1f)
                {
                    shore++;
                    Assert.AreEqual(before, after, 1e-5f, $"the fen's low shore at {column},{row} keeps its level");
                }
                else if (before >= water + 1f)
                {
                    if (Mathf.Abs(after - before) > 1e-4f) worn++;
                    Assert.GreaterOrEqual(after, water + 0.08f - 1e-5f, $"dry ground at {column},{row} stays above the water");
                }
            }
        }

        Assert.Greater(shore, 0, "the map has a low shore to keep");
        Assert.Greater(worn, 0, "the higher ground still wears");
    }

    [Test]
    public void TheSameSeed_GivesTheSameWornGround()
    {
        var (_, a, _) = Build("Assets/_Project/Data/Raids/Maps/TrollValley Layout.asset", 77);
        var (_, b, _) = Build("Assets/_Project/Data/Raids/Maps/TrollValley Layout.asset", 77);
        CollectionAssert.AreEqual(a, b, "a run's seed gives its ground (a rebuilt or prefetched map matches)");
    }
}
