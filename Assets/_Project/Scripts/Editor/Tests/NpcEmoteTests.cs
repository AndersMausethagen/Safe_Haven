using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;

/// <summary>
/// Every gesture a resident plays has a state on the people's Animator (Villager.controller › Emote). Without one,
/// CharacterEmotes.Play returns false and nothing shows: the user (2026-12-01) saw residents stand still at a tree while its
/// chops sounded and it shook, because the felling and quarry gestures (added 11-30) were never baked into the layer.
/// </summary>
public sealed class NpcEmoteTests
{
    [Test]
    public void EveryGestureAResidentPlays_HasAStateOnThePeoplesAnimator()
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(CharacterAnimatorBuilder.VillagerControllerPath);
        Assert.IsNotNull(controller, "the people's Animator");
        var states = new HashSet<string>();
        foreach (AnimatorControllerLayer layer in controller.layers)
        {
            if (layer.name == CharacterEmotes.LayerName)
            {
                foreach (ChildAnimatorState child in layer.stateMachine.states)
                {
                    states.Add(child.state.name);
                }
            }
        }

        var played = new List<(string who, EmoteDefinition emote)>
        {
            ("felling", WorkerSettings.Current.FellingGesture),
            ("quarrying", WorkerSettings.Current.QuarryGesture),
            ("a meal", SettlementSettings.Current.ResidentMealGesture),
            ("sleep", SettlementSettings.Current.ResidentSleepGesture),
        };
        foreach (EmoteDefinition fire in SettlementSettings.Current.ResidentFireGestures ?? new EmoteDefinition[0])
        {
            played.Add(("the fire", fire));
        }

        foreach (string guid in AssetDatabase.FindAssets("t:JobDefinition"))
        {
            var job = AssetDatabase.LoadAssetAtPath<JobDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            if (job != null)
            {
                played.Add((job.name, job.WorkGesture));
            }
        }

        var missing = new List<string>();
        foreach ((string who, EmoteDefinition emote) in played)
        {
            if (emote != null && !states.Contains(emote.HasBegin ? emote.BeginState : emote.StateName))
            {
                missing.Add($"{who}: {emote.name}");
            }
        }

        Assert.IsEmpty(missing, "gestures residents play with no state on Villager.controller › Emote: " + string.Join(", ", missing));
    }
}
