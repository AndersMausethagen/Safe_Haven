using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// God rays over a raid's places (SiteLight, the user 2026-12-01): which colour a place gets, how a way home calls louder late in the
/// raid, how the light is a guide from afar and quiet up close, where an off-screen place glows at the screen's edge, how a shaft clears
/// the mist over its place without ordinary spot lights clearing anything, and that the solid beams it replaced stay gone.
/// </summary>
public sealed class SiteLightTests
{
    private readonly List<Object> made = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        foreach (Object thing in made)
        {
            if (thing != null)
            {
                Object.DestroyImmediate(thing);
            }
        }

        made.Clear();
    }

    private T Own<T>(T thing) where T : Object
    {
        made.Add(thing);
        return thing;
    }

    private RaidEventDefinition Event(bool oncePerSave, params RaidEventOutcome[] outcomes)
    {
        RaidEventDefinition definition = Own(ScriptableObject.CreateInstance<RaidEventDefinition>());
        var so = new SerializedObject(definition);
        so.FindProperty("oncePerSave").boolValue = oncePerSave;
        so.ApplyModifiedPropertiesWithoutUndo();
        var choice = new RaidEventChoice { label = "Look" };
        choice.outcomes.AddRange(outcomes);
        var choices = (List<RaidEventChoice>)typeof(RaidEventDefinition).GetField("choices", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(definition);
        choices.Add(choice);
        return definition;
    }

    [Test]
    public void APlacesLightIsColouredByWhatItIs()
    {
        Assert.AreEqual(SiteLightKind.Find, RaidEventSite.LightKindOf(null));
        Assert.AreEqual(SiteLightKind.Find, RaidEventSite.LightKindOf(Event(false)), "a find, a rumour's place, a stranger: pale gold");
        Assert.AreEqual(SiteLightKind.Rescue, RaidEventSite.LightKindOf(Event(false, new RescueResidentOutcome())), "someone to bring home");
        Assert.AreEqual(SiteLightKind.Danger, RaidEventSite.LightKindOf(Event(false, new WeakenBreachOutcome())), "what gathers against the Haven");
        Assert.AreEqual(SiteLightKind.Legend, RaidEventSite.LightKindOf(Event(true, new RescueResidentOutcome())), "a legend wins over what it gives");
        Assert.AreEqual(SiteLightKind.Rescue, RaidEventSite.LightKindOf(Event(false, new WeakenBreachOutcome(), new RescueResidentOutcome())),
            "a rescue wins over danger");
    }

    [Test]
    public void AWayHomeCallsLouderAsTheClockRunsDown()
    {
        Assert.AreEqual(1f, ExtractionPoint.SiteLightCall(1f, 0.4f, 1.8f), "early in the raid: its plain light");
        Assert.AreEqual(1f, ExtractionPoint.SiteLightCall(0.4f, 0.4f, 1.8f), "the call begins at Call From");
        Assert.AreEqual(1.8f, ExtractionPoint.SiteLightCall(0f, 0.4f, 1.8f), 1e-4f, "at the last of the time: Calling Home");
        Assert.AreEqual(1.4f, ExtractionPoint.SiteLightCall(0.2f, 0.4f, 1.8f), 1e-4f, "half way: half way");
        Assert.AreEqual(1f, ExtractionPoint.SiteLightCall(0f, 0f, 1.8f), "Call From 0: never calls louder");
    }

    [Test]
    public void TheLightIsAGuideFromAfarAndQuietUpClose()
    {
        SiteLightSettings settings = Own(ScriptableObject.CreateInstance<SiteLightSettings>());
        var so = new SerializedObject(settings);
        so.FindProperty("near").floatValue = 8f;
        so.FindProperty("farAway").floatValue = 24f;
        so.FindProperty("glowNear").floatValue = 0.3f;
        so.FindProperty("edgeGlow").floatValue = 0.5f;
        so.FindProperty("edgeGlowReach").floatValue = 60f;
        so.ApplyModifiedPropertiesWithoutUndo();

        Assert.AreEqual(0.3f, settings.GlowAt(0f), 1e-4f, "standing at it: quiet");
        Assert.AreEqual(0.3f, settings.GlowAt(8f), 1e-4f);
        Assert.AreEqual(1f, settings.GlowAt(24f), 1e-4f, "from afar: all of it");
        Assert.AreEqual(1f, settings.GlowAt(200f), 1e-4f);
        Assert.Greater(settings.GlowAt(16f), settings.GlowAt(10f), "brighter the farther off");

        Assert.AreEqual(0.5f, settings.EdgeGlowAt(10f), 1e-4f, "close by, off the screen: the full edge glow");
        Assert.AreEqual(0f, settings.EdgeGlowAt(60f), 1e-4f, "past its reach: none");
        Assert.Less(settings.EdgeGlowAt(50f), settings.EdgeGlowAt(30f), "fading over the last third");
    }

    [Test]
    public void AnOffScreenPlaceGlowsAtTheEdgeTowardIt()
    {
        var holder = Own(new GameObject("Edge glow camera") { hideFlags = HideFlags.HideAndDontSave });
        var camera = holder.AddComponent<Camera>();
        camera.aspect = 16f / 9f;
        camera.fieldOfView = 40f;
        holder.transform.SetPositionAndRotation(new Vector3(0f, 16f, -13f), Quaternion.Euler(50f, 0f, 0f));

        Assert.IsFalse(SiteEdgeGlow.TryEdge(camera, Vector3.zero, out _), "on the screen: it shows itself");
        Assert.IsTrue(SiteEdgeGlow.TryEdge(camera, new Vector3(-60f, 0f, 0f), out Vector2 left));
        Assert.AreEqual(0f, left.x, 1e-4f, "far to the left: the left edge");
        Assert.IsTrue(SiteEdgeGlow.TryEdge(camera, new Vector3(0f, 0f, 60f), out Vector2 ahead));
        Assert.AreEqual(1f, ahead.y, 1e-4f, "far ahead: the top edge");
        Assert.AreEqual(0.5f, ahead.x, 0.02f, "straight ahead: the middle of it");
    }

    [Test]
    public void AShaftClearsTheMistWhereItLands_AnOrdinarySpotClearsNothing()
    {
        var holder = Own(new GameObject("Shaft") { hideFlags = HideFlags.HideAndDontSave });
        holder.transform.SetPositionAndRotation(new Vector3(3f, 26f, 4f), Quaternion.Euler(90f, 0f, 0f));
        var light = holder.AddComponent<Light>();
        light.type = LightType.Spot;
        light.range = 40f;
        light.intensity = 6f;
        var air = holder.AddComponent<AtmosphereLight>();
        Assert.AreEqual(0f, air.ClearingStrength, "a spot light not set up as a shaft clears nothing");

        air.ConfigureShaft(1f, 0.003f, 22f);
        air.SetShaftClearing(0.9f, 9f, 24.5f);
        Assert.AreEqual(0.9f, air.ClearingStrength, 1e-4f);
        Assert.AreEqual(9f, air.ClearingRadius, 1e-4f);
        Assert.AreEqual(24.5f, air.ClearingDepth, 1e-4f, "its heart down the shaft, over the place");
        Assert.AreEqual(1.5f, air.RankPosition.y, 1e-3f, "picked by the fog as near where it lands, not by its light high above");
        Assert.AreEqual(22f, air.ShaftReach, 1e-4f);

        light.enabled = false;
        Assert.AreEqual(0f, air.ClearingStrength, "out: the mist comes back");
        light.enabled = true;
        light.type = LightType.Point;
        Assert.AreEqual(0f, air.ClearingDepth, "a point light clears round its flame");
    }

    [Test]
    public void AFoundPlaceStaysLit_ARumoursPlaceIsDarkUntilFound()
    {
        Assert.AreEqual(1f, RaidEventSite.LightFor(true, 0f), "found: full, even after walking off");
        Assert.AreEqual(0f, RaidEventSite.LightFor(false, 0f), "a rumour's place not yet found gives nothing away");
        Assert.AreEqual(0.25f, RaidEventSite.LightFor(false, 0.25f), "unless Unfound is raised");
        Assert.AreEqual(0f, SiteLightSettings.Current.Unfound, "the shipped settings keep rumour places dark until found");
    }

    [Test]
    public void ThePlacesLightNeverTakesAFiresShadow()
    {
        var site = Own(new GameObject("Site") { hideFlags = HideFlags.HideAndDontSave });
        var above = new GameObject("God Rays");
        above.transform.SetParent(site.transform, false);
        var light = above.AddComponent<Light>();
        light.type = LightType.Spot;
        light.range = 40f;
        light.intensity = 500f;
        Assert.IsTrue(LightShadowBudget.Counts(light, 4f), "a spot light of that reach counts as a world light");
        site.AddComponent<SiteLight>();
        Assert.IsFalse(LightShadowBudget.Counts(light, 4f), "a place's god rays stay shadowless");
    }

    [Test]
    public void TheSolidBeamsStayGone()
    {
        var found = new List<string>();
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                continue;
            }

            if (prefab.GetComponent<ExtractionPoint>() != null && prefab.transform.Find("Beam") != null)
            {
                found.Add(path + " (Beam)");
            }

            if (prefab.TryGetComponent(out RaidEventSite site)
                && new SerializedObject(site).FindProperty("beacon").objectReferenceValue is GameObject beacon
                && (beacon.GetComponentInChildren<MeshRenderer>(true) != null || beacon.GetComponentInChildren<Light>(true) != null))
            {
                found.Add(path + " (beacon mesh or light)");
            }
        }

        Assert.IsEmpty(found, "god rays (SiteLight) replaced the solid beams and their lights: " + string.Join(", ", found));
    }
}
