using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What a slain creature carried, waiting on its body (BodyLootSettings, the user 2026-11-24): its items, its resources (hides, Cursed
/// Essence) and, on a raid, a relic or inscription it may hold. LootOnDeath rolls it as the creature dies, exactly as it used to roll
/// the bag's share, and leaves it here. The body glows faintly (an outline of copies, as the hover outline) and glitters while it holds
/// anything; Interact opens the loot window (LootWindow): take a stack, a resource, or all. A relic or inscription is found on opening,
/// with its own words and sound (RelicSettings.Grant, Inscriptions.Grant). Emptied, the body sinks as any corpse; left alone past
/// Lootable Seconds it fades with what it held (a LootLeft row in the playtest log). Its loot point follows the corpse until it lies
/// still (DeathRagdoll keeps a body with loot from sinking or being cleared by the corpse limit). A creature with no corpse (a Marsh
/// Light, one gone in the cap) leaves the glitter where it fell. Personal: each game in co-op rolls and keeps its own. An elite's own
/// roll joins its body's (Leave again for the same creature). At most Most Loot Bodies wait at once: past that the oldest fades first.
/// </summary>
[InAFriendsHaven(HavenUse.Anyone, "personal loot: each game rolls and loots its own")]
[DisallowMultipleComponent]
public sealed class LootableRemains : MonoBehaviour, IInteractionVerb, IInteractionName, ILootSource
{
    private const int Columns = 5;
    private const float FollowEvery = 0.4f;
    private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
    private static readonly List<LootableRemains> all = new List<LootableRemains>();
    private static Material glowMaterial;
    private static int glowFrame = -1;
    private static readonly int OutlinePixelsId = Shader.PropertyToID("_OutlinePixels");

    private readonly List<ResourceAmount> resources = new List<ResourceAmount>();
    private Damageable victim;
    private DeathRagdoll corpse;
    private int corpseLooks;
    private Interactable interactable;
    private SphereCollider point;
    private ParticleSystem sparkles;
    private List<OutlineCopies.Entry> glow;
    private float expiresAt;
    private float nextFollow;
    private int relics;
    private int tier;
    private readonly List<EnchantmentDefinition> inscriptions = new List<EnchantmentDefinition>();
    private bool opened;
    private bool finished;
    private bool doneFollowing;

    /// <summary>Every body with loot in the scene.</summary>
    public static IReadOnlyList<LootableRemains> All => all;

    /// <summary>The other bodies with loot within <paramref name="radius"/> of <paramref name="position"/> (not <paramref name="besides"/>),
    /// into <paramref name="into"/> (cleared first): what Take all empties as well. How many.</summary>
    public static int Near(LootableRemains besides, Vector3 position, float radius, List<LootableRemains> into)
    {
        into.Clear();
        float most = radius * radius;
        foreach (LootableRemains remains in all)
        {
            if (remains != null && remains != besides && !remains.finished && !remains.IsEmpty
                && (remains.transform.position - position).sqrMagnitude <= most)
            {
                into.Add(remains);
            }
        }

        return into.Count;
    }

    /// <summary>The items it holds, as the window shows them.</summary>
    public ItemContainer Items { get; private set; }

    /// <summary>The resources it holds (hides, Cursed Essence).</summary>
    public IReadOnlyList<ResourceAmount> Resources => resources;

    /// <summary>The creature's name: the loot window's title and the prompt's.</summary>
    public string Title { get; private set; }

    /// <summary>Goes up whenever what it holds changes (the loot window redraws then).</summary>
    public int Version { get; private set; }

    public string Verb => "Loot";
    public string InteractionName => Title;
    public Vector3 Position => transform.position;
    public bool IsGone => this == null || finished;

    /// <summary>True when nothing is left: no items, no resources, nothing still to be found.</summary>
    public bool IsEmpty => Items.CountItems() == 0 && resources.Count == 0 && relics == 0 && inscriptions.Count == 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        all.Clear();
        if (glowMaterial != null)
        {
            DestroyImmediate(glowMaterial);
        }

        glowMaterial = null;
        glowFrame = -1;
    }

    /// <summary>The loot waiting on <paramref name="body"/>, or null.</summary>
    public static LootableRemains On(Damageable body)
    {
        foreach (LootableRemains remains in all)
        {
            if (remains != null && body != null && remains.victim == body)
            {
                return remains;
            }
        }

        return null;
    }

    /// <summary>Leaves loot on <paramref name="body"/>'s body: what it carried, and on a raid a relic (<paramref name="withRelic"/>, rolled at
    /// <paramref name="raidTier"/>) and an inscription. Loot already on that body takes it in (an elite's own roll joins its creature's).
    /// Returns the body's loot, or null when there is none.</summary>
    public static LootableRemains Leave(Damageable body, string title, IReadOnlyList<ItemAmount> items, IReadOnlyList<ResourceAmount> rolled,
        bool withRelic, int raidTier, EnchantmentDefinition withInscription)
    {
        LootableRemains remains = On(body);
        bool anything = withRelic || withInscription != null;
        foreach (ItemAmount item in items)
        {
            anything |= item.Item != null && item.Amount > 0;
        }

        foreach (ResourceAmount resource in rolled)
        {
            anything |= resource.Resource != null && resource.Amount > 0;
        }

        if (body == null || !anything)
        {
            return remains;
        }

        if (remains == null)
        {
            // Too many waiting (a long fight, a swarm): the oldest fades first, each body being a ragdoll, an outline and its glitter.
            int most = BodyLootSettings.Current.MostLootBodies;
            while (most > 0 && all.Count >= most && all.Count > 0)
            {
                LootableRemains oldest = all[0];
                all.RemoveAt(0);
                if (oldest != null)
                {
                    oldest.Fade("crowded");
                }
            }

            var go = new GameObject($"Loot ({title})");
            go.transform.position = body.transform.position + Vector3.up * 0.4f;
            go.layer = LayerMask.NameToLayer("Ignore Raycast");
            remains = go.AddComponent<LootableRemains>();
            if (!all.Contains(remains))
            {
                all.Add(remains);
            }

            remains.victim = body;
            remains.Title = title;
            remains.Items = Packed(null, items);
            // The corpse is usually made already (CombatFeedback makes it as the blow lands, before Died): held at once, so a corpse
            // limit reached in the same moment can't clear it first.
            remains.corpse = DeathRagdoll.Of(body);
            if (remains.corpse != null)
            {
                remains.corpse.HoldsLoot = true;
            }

            remains.Build();
        }
        else
        {
            remains.Items = Packed(remains.Items, items);
        }

        foreach (ResourceAmount resource in rolled)
        {
            if (resource.Resource != null && resource.Amount > 0)
            {
                remains.AddResource(resource);
            }
        }

        remains.relics += withRelic ? 1 : 0;
        remains.tier = Mathf.Max(remains.tier, raidTier);
        if (withInscription != null)
        {
            remains.inscriptions.Add(withInscription);
        }

        remains.Version++;
        return remains;
    }

    /// <summary>Names it anew (an elite's title over its creature's name).</summary>
    public void Rename(string title)
    {
        if (!string.IsNullOrEmpty(title))
        {
            Title = title;
            gameObject.name = $"Loot ({title})";
            Version++;
        }
    }

    private void AddResource(ResourceAmount added)
    {
        for (int i = 0; i < resources.Count; i++)
        {
            if (resources[i].Resource == added.Resource)
            {
                resources[i] = new ResourceAmount(added.Resource, resources[i].Amount + added.Amount);
                return;
            }
        }

        resources.Add(added);
    }

    /// <summary>What it holds in rows just enough for it (a chest's loot is packed so too): filled into a scratch grid as roomy as the
    /// stacks need (an item past its stack size takes several), then copied over.</summary>
    public static ItemContainer Packed(ItemContainer held, IReadOnlyList<ItemAmount> items)
    {
        int needed = 0;
        if (held != null)
        {
            needed += held.SlotCount;
        }

        foreach (ItemAmount item in items)
        {
            if (item.Item != null && item.Amount > 0)
            {
                needed += Mathf.CeilToInt(item.Amount / (float)item.Item.MaximumStack);
            }
        }

        var scratch = new ItemContainer(Columns, Mathf.Max(1, Mathf.CeilToInt(needed / (float)Columns)) + 1);
        if (held != null)
        {
            for (int i = 0; i < held.SlotCount; i++)
            {
                if (!held.GetSlot(i).IsEmpty)
                {
                    scratch.AddStack(held.GetSlot(i));
                }
            }
        }

        foreach (ItemAmount item in items)
        {
            if (item.Item != null && item.Amount > 0)
            {
                scratch.Add(item.Item, item.Amount);
            }
        }

        int used = 0;
        for (int i = 0; i < scratch.SlotCount; i++)
        {
            used += scratch.GetSlot(i).IsEmpty ? 0 : 1;
        }

        var packed = new ItemContainer(Columns, Mathf.Max(1, Mathf.CeilToInt(used / (float)Columns)));
        for (int i = 0; i < scratch.SlotCount; i++)
        {
            if (!scratch.GetSlot(i).IsEmpty)
            {
                packed.AddStack(scratch.GetSlot(i));
            }
        }

        return packed;
    }

    private void Build()
    {
        BodyLootSettings settings = BodyLootSettings.Current;
        expiresAt = settings.LootableSeconds > 0f ? Time.time + settings.LootableSeconds : 0f;
        point = gameObject.AddComponent<SphereCollider>();
        point.isTrigger = true;
        point.radius = 0.5f;
        interactable = gameObject.AddComponent<Interactable>();
        interactable.Configure(InteractionAnimation.None, 0f, settings.Reach, false, InteractionKind.Use);
        interactable.Completed.AddListener(Open);
        BuildSparkles(settings);
    }

    private void OnEnable()
    {
        if (!all.Contains(this))
        {
            all.Add(this);
        }
    }

    private void OnDisable() => all.Remove(this);

    private void Open()
    {
        GameObject looter = interactable.Interactor != null ? interactable.Interactor : Player.Current != null ? Player.Current.gameObject : null;
        if (looter == null)
        {
            return;
        }

        FindOnOpening(looter);
        if (IsEmpty)
        {
            Finish();
            return;
        }

        // Quick Loot (Gameplay option, off by default): a body of common things is emptied at once; what doesn't fit opens the window.
        if (GameOptions.QuickLoot.On && HoldsOnlyCommon)
        {
            TakeAll(looter, false);
            if (IsEmpty)
            {
                return;
            }
        }

        LootWindow.Show(this, looter);
    }

    /// <summary>True when everything on it is common: plain-made, unenchanted Common items, and resources (Quick Loot takes these at once).</summary>
    public bool HoldsOnlyCommon
    {
        get
        {
            for (int i = 0; i < Items.SlotCount; i++)
            {
                ItemStack stack = Items.GetSlot(i);
                if (!stack.IsEmpty && (stack.Item.Rarity != ItemRarity.Common || stack.Enchantment != null || stack.Quality != ItemQuality.Plain))
                {
                    return false;
                }
            }

            return true;
        }
    }

    // A relic or an inscription is found as the body is searched, with its own words and sound.
    private void FindOnOpening(GameObject looter)
    {
        if (opened)
        {
            return;
        }

        opened = true;
        for (; relics > 0; relics--)
        {
            RelicSettings.Grant(looter, new System.Random(Random.Range(0, int.MaxValue)), tier);
        }

        foreach (EnchantmentDefinition found in inscriptions)
        {
            global::Inscriptions.Grant(looter, found, Title);
        }

        inscriptions.Clear();
        Version++;
    }

    /// <summary>Takes the stack in <paramref name="index"/> into <paramref name="looter"/>'s bag, as much as fits. True when any went.</summary>
    public bool Take(int index, GameObject looter)
    {
        ItemInventory bag = looter != null ? looter.GetComponent<ItemInventory>() : null;
        ItemStack stack = Items.IsValid(index) ? Items.GetSlot(index) : ItemStack.Empty;
        if (bag == null || stack.IsEmpty)
        {
            return false;
        }

        // The stack as it lies, not re-made from its item: wear, size or an inscription would have been lost (review 2026-11-27).
        int given = bag.GiveMade(stack, ArrivalCause.Found);
        if (given > 0)
        {
            Items.RemoveAt(index, given);
            Version++;
        }

        AfterTaking();
        return given > 0;
    }

    /// <summary>Takes resource <paramref name="index"/> to <paramref name="looter"/>'s bars, as much as they hold. True when any went.</summary>
    public bool TakeResource(int index, GameObject looter)
    {
        if (looter == null || index < 0 || index >= resources.Count)
        {
            return false;
        }

        ResourceAmount wanted = resources[index];
        List<ResourceAmount> left = LootGrant.GiveResources(looter, new List<ResourceAmount> { wanted });
        int kept = left.Count > 0 ? left[0].Amount : 0;
        if (kept > 0)
        {
            resources[index] = new ResourceAmount(wanted.Resource, kept);
        }
        else
        {
            resources.RemoveAt(index);
        }

        Version++;
        AfterTaking();
        return kept < wanted.Amount;
    }

    /// <summary>Takes everything that fits. Returns how many item stacks and resource kinds stayed for want of room.</summary>
    public int TakeAll(GameObject looter) => TakeAll(looter, true);
    /// <summary>The same; <paramref name="tell"/> false leaves the "no room" word to the caller (Take all over several bodies says it once).</summary>
    public int TakeAll(GameObject looter, bool tell)
    {
        FindOnOpening(looter);
        for (int i = 0; i < Items.SlotCount; i++)
        {
            if (!Items.GetSlot(i).IsEmpty)
            {
                Take(i, looter);
            }
        }

        for (int i = resources.Count - 1; i >= 0 && this != null; i--)
        {
            TakeResource(i, looter);
        }

        int stayed = StacksLeft() + resources.Count;
        if (stayed > 0 && tell)
        {
            GameMessages.Post("No room for the rest: it stays on the body.", MessageKind.Warning);
        }

        AfterTaking();
        return stayed;
    }

    private void AfterTaking()
    {
        if (IsEmpty)
        {
            finished = true;
            Finish();
        }
    }

    // Emptied or faded: the body sinks as any corpse, and the glow and glitter go with this.
    private void Finish()
    {
        if (this != null && gameObject != null)
        {
            if (Application.isPlaying)
            {
                Destroy(gameObject);
            }
            else
            {
                DestroyImmediate(gameObject);
            }
        }
    }

    private int StacksLeft()
    {
        int stacks = 0;
        for (int i = 0; i < Items.SlotCount; i++)
        {
            stacks += Items.GetSlot(i).IsEmpty ? 0 : 1;
        }

        return stacks;
    }

    // Gone with what it held: noted for the playtest log, and as left behind (LootGrant.LeftBehind), as loot that didn't fit always was.
    private void Fade(string why)
    {
        if (finished)
        {
            return;
        }

        finished = true;
        PlaytestLogger.Note(PlaytestLog.LootLeft, Title, StacksLeft() + resources.Count, why);
        GameObject player = Player.Current != null ? Player.Current.gameObject : null;
        var items = new List<ItemAmount>();
        for (int i = 0; i < Items.SlotCount; i++)
        {
            if (!Items.GetSlot(i).IsEmpty)
            {
                items.Add(new ItemAmount(Items.GetSlot(i).Item, Items.GetSlot(i).Count));
            }
        }

        LootGrant.LeftBehind(player, items);
        LootGrant.LeftBehind(player, resources);
        Finish();
    }

    private void Update()
    {
        // 0 seconds: it waits until it is looted.
        if (expiresAt > 0f && Time.time >= expiresAt)
        {
            Fade("faded");
            return;
        }

        // Found at once as a rule (Leave); else looked for over the first frames.
        if (corpse == null && corpseLooks < 5 && victim != null)
        {
            corpseLooks++;
            corpse = DeathRagdoll.Of(victim);
            if (corpse != null)
            {
                corpse.HoldsLoot = true;
            }
        }

        // One shared glow, breathing: set once a frame whichever body gets here first.
        if (glowMaterial != null && glowFrame != Time.frameCount)
        {
            glowFrame = Time.frameCount;
            glowMaterial.SetColor(OutlineColorId, BodyLootSettings.Current.GlowAt(Time.time));
        }

        // Following the body until it lies still (and the glow is on it); then it stays put.
        if (!doneFollowing && Time.time >= nextFollow)
        {
            nextFollow = Time.time + FollowEvery;
            Follow();
            doneFollowing = (corpse != null && corpse.IsSettled && glow != null) || (corpse == null && corpseLooks >= 5);
        }
    }

    // Onto the body as it falls and settles (the loot point, the glitter's box), then the glow once it lies there.
    private void Follow()
    {
        Transform body = corpse != null ? corpse.transform : null;
        if (body == null || !BoundsOf(body, out Bounds bounds))
        {
            return;
        }

        Vector3 centre = bounds.center;
        if ((centre - transform.position).sqrMagnitude > 0.09f)
        {
            transform.position = centre;
            // Filed again under its new place (InteractableGrid files by position).
            interactable.Configure(InteractionAnimation.None, 0f, BodyLootSettings.Current.Reach, false, InteractionKind.Use);
        }

        if (sparkles != null)
        {
            ParticleSystem.ShapeModule shape = sparkles.shape;
            shape.scale = Vector3.Max(bounds.size, Vector3.one * 0.3f);
            ParticleSystem.EmissionModule emission = sparkles.emission;
            emission.rateOverTime = Mathf.Min(BodyLootSettings.Current.SparklesPerSecond, 2f + bounds.size.x * bounds.size.z * 4f);
        }

        if (glow == null)
        {
            Outline(body);
        }
    }

    private static bool BoundsOf(Transform root, out Bounds bounds)
    {
        bounds = default;
        bool any = false;
        foreach (Renderer part in root.GetComponentsInChildren<Renderer>())
        {
            if (!part.enabled || OutlineCopies.IsCopy(part) || part is ParticleSystemRenderer || part is UnityEngine.VFX.VFXRenderer)
            {
                continue;
            }

            if (any)
            {
                bounds.Encapsulate(part.bounds);
            }
            else
            {
                bounds = part.bounds;
                any = true;
            }
        }

        return any;
    }

    // The faint outline, made from the player's hover outline in the settings' colour (NeededNearby does it so too).
    private void Outline(Transform body)
    {
        PlayerInteractionOutline hover = Player.Current != null ? Player.Current.GetComponent<PlayerInteractionOutline>() : null;
        if (hover == null || hover.OutlineMaterial == null || hover.MaskMaterial == null)
        {
            glow = new List<OutlineCopies.Entry>();
            return;
        }

        if (glowMaterial == null)
        {
            glowMaterial = new Material(hover.OutlineMaterial) { name = "Loot Glow", hideFlags = HideFlags.DontSave };
            glowMaterial.SetColor(OutlineColorId, BodyLootSettings.Current.Glow);
            glowMaterial.SetFloat(OutlinePixelsId, BodyLootSettings.Current.GlowPixels);
        }

        // Made hidden (OutlineCopies): shown at once, for as long as it holds loot.
        glow = OutlineCopies.Create(body, glowMaterial, hover.MaskMaterial, "Loot Glow", "Loot Glow Mask");
        OutlineCopies.SetShown(glow, true);
    }

    private void BuildSparkles(BodyLootSettings settings) => sparkles = Sparkles(transform, settings);

    /// <summary>The glitter rising off something to take (a body with loot, a find at a Haven place: PlaceFind), under
    /// <paramref name="parent"/>; null without a sparkle material.</summary>
    public static ParticleSystem Sparkles(Transform parent, BodyLootSettings settings)
    {
        if (settings == null || settings.SparkleMaterial == null)
        {
            return null;
        }

        var holder = new GameObject("Glitter");
        holder.transform.SetParent(parent, false);
        ParticleSystem sparkles = holder.AddComponent<ParticleSystem>();
        sparkles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = sparkles.main;
        main.loop = true;
        main.duration = 1f;
        main.startLifetime = settings.SparkleSeconds;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(settings.SparkleSize.x, settings.SparkleSize.y);
        main.startColor = settings.SparkleColour;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 40;
        main.playOnAwake = false;
        ParticleSystem.EmissionModule emission = sparkles.emission;
        emission.rateOverTime = Mathf.Min(settings.SparklesPerSecond, 4f);
        ParticleSystem.ShapeModule shape = sparkles.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(0.6f, 0.4f, 0.8f);
        ParticleSystem.VelocityOverLifetimeModule rise = sparkles.velocityOverLifetime;
        rise.enabled = true;
        rise.space = ParticleSystemSimulationSpace.World;
        // All three in one mode (two constants): mixed modes made Unity warn every frame each glittering body was in view,
        // ~40 000 lines in one evening's play (the user's build, 2026-11-25).
        rise.x = new ParticleSystem.MinMaxCurve(0f, 0f);
        rise.y = new ParticleSystem.MinMaxCurve(settings.SparkleRise * 0.6f, settings.SparkleRise);
        rise.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        // A glint: in quickly, out softly.
        ParticleSystem.ColorOverLifetimeModule fade = sparkles.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;
        ParticleSystem.SizeOverLifetimeModule twinkle = sparkles.sizeOverLifetime;
        twinkle.enabled = true;
        twinkle.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.3f), new Keyframe(0.25f, 1f), new Keyframe(1f, 0.2f)));
        var renderer = holder.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = settings.SparkleMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        sparkles.Play();
        return sparkles;
    }

    private void OnDestroy()
    {
        // Left on the body when the raid or the scene ended: what players walk past is worth knowing.
        if (!finished && Items != null && !IsEmpty)
        {
            PlaytestLogger.Note(PlaytestLog.LootLeft, Title, StacksLeft() + resources.Count, "left");
        }

        all.Remove(this);

        if (glow != null)
        {
            OutlineCopies.Destroy(glow);
            glow = null;
        }

        if (corpse != null)
        {
            corpse.HoldsLoot = false;
        }

        if (LootWindow.Current != null && LootWindow.Current.IsShowing(this))
        {
            LootWindow.Current.Close();
        }
    }
}
