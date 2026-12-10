using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Outlines nearby enemies through foliage: white while they haven't noticed the player's side, red while they chase or
/// attack it. The bow's own target outline (ArcheryTargetOutline) replaces this one on the monster it aims at.
/// Which ones is the player's choice (Options › Gameplay › Enemy Outlines: all within PerceptionSettings' Outline Range, only
/// those within its Outline Near Range, or only the hunting ones), read every frame so a change shows at once. It sits on the
/// local player and the choice is in this machine's PlayerPrefs, so in co-op each player sees by their own choice.
/// </summary>
[DisallowMultipleComponent]
public sealed class EnemyVisibility : MonoBehaviour
{
    private static readonly Color HostileColor = new Color(0.95f, 0.16f, 0.1f, 1f);

    /// <summary>
    /// Whether a creature <paramref name="distanceSquared"/> (square metres) from the player, hunting the player's side or not, is
    /// outlined under the Enemy Outlines <paramref name="choice"/>. Nothing past <paramref name="range"/>; Near only within
    /// <paramref name="nearRange"/>; Hunting only the hunting ones. An unknown choice reads as All, the game as it was.
    /// </summary>
    public static bool IsOutlined(int choice, float distanceSquared, bool hunting, float range, float nearRange)
    {
        if (distanceSquared > range * range)
        {
            return false;
        }

        switch (choice)
        {
            case GameOptions.EnemyOutlinesNear:
                return distanceSquared <= nearRange * nearRange;
            case GameOptions.EnemyOutlinesHunting:
                return hunting;
            default:
                return true;
        }
    }

    /// <summary><see cref="IsOutlined(int, float, bool, float, float)"/> with the player's choice and the ranges in use now.</summary>
    public static bool IsOutlinedNow(float distanceSquared, bool hunting)
    {
        PerceptionSettings settings = PerceptionSettings.Current;
        return IsOutlined(GameOptions.EnemyOutlines.Index, distanceSquared, hunting, settings.OutlineRange, settings.OutlineNearRange);
    }

    private sealed class Tracked
    {
        public List<OutlineCopies.Entry> Copies;
        public bool Hostile;
    }

    private readonly Dictionary<Damageable, Tracked> outlines = new Dictionary<Damageable, Tracked>();
    private readonly List<Damageable> gone = new List<Damageable>();
    private Material outlineMaterial;
    private Material hostileMaterial;
    private Material maskMaterial;
    private Player archer;
    private PlayerArchery archery;

    private void Awake()
    {
        Shader outline = Shader.Find("Safe Haven/Interaction Outline");
        Shader mask = Shader.Find("Safe Haven/Interaction Outline Mask");
        if (outline == null || mask == null)
        {
            Debug.LogError("EnemyVisibility requires the interaction outline shaders.", this);
            enabled = false;
            return;
        }

        outlineMaterial = new Material(outline) { name = "Enemy Visibility Outline" };
        outlineMaterial.SetColor("_OutlineColor", Color.white);
        outlineMaterial.SetFloat("_ZTest", (float)CompareFunction.Always);
        hostileMaterial = new Material(outlineMaterial) { name = "Enemy Visibility Outline (Hostile)" };
        hostileMaterial.SetColor("_OutlineColor", HostileColor);
        maskMaterial = new Material(mask) { name = "Enemy Visibility Mask" };
        maskMaterial.SetFloat("_ZTest", (float)CompareFunction.Always);
    }

    private void LateUpdate()
    {
        Player player = Player.Current;
        bool show = player != null && !GamePause.IsPaused
            && (UIStateManager.Current == null || !UIStateManager.Current.IsAnyWindowOpen);
        Damageable bowTarget = null;
        if (player != archer)
        {
            archer = player;
            archery = player != null ? player.GetComponent<PlayerArchery>() : null;
        }

        if (archery != null)
        {
            bowTarget = archery.Target;
        }

        IReadOnlyList<MonsterAI> monsters = MonsterAI.Active;
        for (int i = 0; i < monsters.Count; i++)
        {
            MonsterAI monster = monsters[i];
            if (monster == null || !monster.TryGetComponent(out Damageable health))
            {
                continue;
            }

            bool hostile = monster.IsHuntingPlayerSide;
            // The choice is read for each creature, never kept, so a change saved in the Options shows on the next frame.
            bool outlined = player != null && IsOutlinedNow((health.transform.position - player.transform.position).sqrMagnitude, hostile);
            if (!outlines.TryGetValue(health, out Tracked tracked))
            {
                // Made the first time it is to be outlined: a raid's every creature at once was a burst of objects, and
                // most are never near.
                if (!outlined)
                {
                    continue;
                }

                tracked = new Tracked
                {
                    Copies = OutlineCopies.Create(health.transform, outlineMaterial, maskMaterial, "Enemy Visibility Outline", "Enemy Visibility Mask"),
                };
                outlines.Add(health, tracked);
            }

            if (hostile != tracked.Hostile)
            {
                tracked.Hostile = hostile;
                OutlineCopies.SetOutlineMaterial(tracked.Copies, hostile ? hostileMaterial : outlineMaterial);
            }

            OutlineCopies.SetShown(tracked.Copies, show && outlined && health.IsAlive && health != bowTarget);
        }

        ForgetGone();
    }

    private void OnDisable()
    {
        foreach (Tracked tracked in outlines.Values)
        {
            OutlineCopies.SetShown(tracked.Copies, false);
        }
    }

    private void OnDestroy()
    {
        foreach (Tracked tracked in outlines.Values)
        {
            OutlineCopies.Destroy(tracked.Copies);
        }

        outlines.Clear();
        if (outlineMaterial != null)
        {
            Destroy(outlineMaterial);
        }

        if (hostileMaterial != null)
        {
            Destroy(hostileMaterial);
        }

        if (maskMaterial != null)
        {
            Destroy(maskMaterial);
        }
    }

    private void ForgetGone()
    {
        gone.Clear();
        foreach (Damageable key in outlines.Keys)
        {
            if (key == null)
            {
                gone.Add(key);
            }
        }

        foreach (Damageable key in gone)
        {
            outlines.Remove(key);
        }
    }
}
