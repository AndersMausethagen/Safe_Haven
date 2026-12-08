using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>A node that knows its own build better than its bounds do, such as a tree, whose bounds are its crown.</summary>
public interface IHarvestBody
{
    /// <summary>Where a tool swung from this point lands.</summary>
    Vector3 HitPoint(Vector3 from);

    /// <summary>How big it is for its sounds (see AudioManager.Play). 1 is the size they were made for.</summary>
    float HarvestSize { get; }
}

/// <summary>
/// Plays a gathering node's feedback: sound, particles and a rock of the model on every swing, a shrink-and-sink break
/// when it is harvested (or, with Break Apart pieces, it cracks into RockChunks) and a pop when it grows back. What plays comes
/// from the node's HarvestFeedbackProfile (picked on
/// its GatheringNodeDefinition), falling back to the Default profile in Gathering Minigame settings.
/// <para>
/// Where it belongs: Gathering presentation. ResourceNode adds it on the fly, so no setup is needed. Add it to a node
/// prefab yourself only to hook one-off reactions to the events below (an animation, a light, a falling-tree prefab)
/// or to pick which child shakes. Code can listen to ResourceNode.Swung / Harvested / Regrown instead.
/// </para>
/// </summary>
[DisallowMultipleComponent]
public sealed class ResourceNodeFeedback : MonoBehaviour
{
    private const float ShakeSeconds = 0.35f;
    private const float ShakeWobbles = 2.5f;
    private const float BrokenScale = 0.15f;

    [Tooltip("The part that shakes, breaks and pops. Left empty, the model under this node is used.")]
    [SerializeField] private Transform visualRoot;

    [Header("Events (one-off hooks for this prefab)")]
    [SerializeField] private UnityEvent onCritical = new UnityEvent();
    [SerializeField] private UnityEvent onNormal = new UnityEvent();
    [SerializeField] private UnityEvent onGlancing = new UnityEvent();
    [SerializeField] private UnityEvent onHarvested = new UnityEvent();
    [SerializeField] private UnityEvent onRegrown = new UnityEvent();

    private ResourceNode node;
    private IHarvestBody body;
    private Renderer[] renderers;
    private Vector3 baseScale;
    private Vector3 basePosition;
    private Quaternion baseRotation;
    private bool initialised;

    private float shakeStart = -1f;
    private float shakeDegrees;
    private Vector3 shakeAxis;
    private float breakStart = -1f;
    private float breakSeconds;
    private float regrowStart = -1f;
    private float regrowSeconds;
    private float sinkDepth;

    // A worked rock (Break Apart) drawn as its pieces in the model's place, so a blow can knock some loose (the 2026-12-08 review: rocks
    // showed no progress between blows; Valheim's deposits and Deep Rock Galactic's minerals lose a piece with each). At most half come off
    // before the last blow, which bursts the rest.
    private const float LooseMost = 0.5f;
    private const float KnockStrength = 0.55f;
    private readonly List<(Mesh piece, MeshRenderer part, GameObject shown)> pieces = new List<(Mesh, MeshRenderer, GameObject)>();
    private readonly List<Renderer> hiddenModel = new List<Renderer>();
    private Bounds splitBounds;
    private int loosened;
    private bool split;

    /// <summary>The profile in use: the node's own, else the default one. May be null.</summary>
    public HarvestFeedbackProfile Profile
    {
        get
        {
            HarvestFeedbackProfile own = node != null && node.Definition != null ? node.Definition.Feedback : null;
            return own != null ? own : DefaultProfile;
        }
    }

    /// <summary>Seconds the node keeps showing while it breaks, before ResourceNode hides it.</summary>
    public float BreakSeconds => visualRoot != null && Profile != null && !Bursts ? Profile.BreakSeconds : 0f;

    private bool Bursts => node != null && node.Definition != null && node.Definition.BurstPieces > 0;

    private HarvestFeedbackProfile OwnProfile => node != null && node.Definition != null ? node.Definition.Feedback : null;
    private static HarvestFeedbackProfile DefaultProfile => GatheringMinigameSettings.Current.DefaultFeedback;

    // Subscribed for the whole lifetime: the component switches itself off while nothing animates.
    private void Awake()
    {
        Initialise();
        if (node != null)
        {
            node.Swung += OnSwung;
            node.Harvested += OnHarvested;
            node.Regrown += OnRegrown;
        }

        enabled = false;
    }

    private void OnDestroy()
    {
        if (node != null)
        {
            node.Swung -= OnSwung;
            node.Harvested -= OnHarvested;
            node.Regrown -= OnRegrown;
        }
    }

    // Deactivated mid-animation: settle the shake and the pop; a break stays broken until the node regrows.
    private void OnDisable()
    {
        if (gameObject.activeInHierarchy || visualRoot == null)
        {
            return;
        }

        if (shakeStart >= 0f)
        {
            shakeStart = -1f;
            visualRoot.localRotation = baseRotation;
        }

        if (regrowStart >= 0f)
        {
            regrowStart = -1f;
            visualRoot.localScale = baseScale;
        }

        breakStart = -1f;
        Mend();
    }

    private void Initialise()
    {
        if (initialised)
        {
            return;
        }

        initialised = true;
        node = GetComponent<ResourceNode>();
        body = GetComponent<IHarvestBody>();
        visualRoot = visualRoot != null ? visualRoot : FindVisualRoot();
        renderers = visualRoot != null ? visualRoot.GetComponentsInChildren<Renderer>(true) : new Renderer[0];
        if (visualRoot != null)
        {
            baseScale = visualRoot.localScale;
            basePosition = visualRoot.localPosition;
            baseRotation = visualRoot.localRotation;
        }
    }

    // The model nested under the node; the node itself when its renderer sits on the root.
    private Transform FindVisualRoot()
    {
        foreach (Renderer candidate in GetComponentsInChildren<Renderer>(true))
        {
            Transform part = candidate.transform;
            if (part == transform)
            {
                return transform;
            }

            while (part.parent != null && part.parent != transform)
            {
                part = part.parent;
            }

            if (part.parent == transform)
            {
                return part;
            }
        }

        return null;
    }

    private void OnSwung(SwingResult result, Vector3 from)
    {
        HarvestMoment moment = HarvestFeedbackProfile.MomentOf(result);
        Vector3 point = body != null ? body.HitPoint(from) : HitPoint(from);
        Play(moment, point, from);

        HarvestFeedbackProfile profile = Profile;
        float degrees = profile != null ? profile.For(moment).ShakeDegrees : 0f;
        if (degrees > 0f && visualRoot != null && breakStart < 0f)
        {
            Vector3 away = transform.position - from;
            away.y = 0f;
            shakeAxis = away.sqrMagnitude > 0.0001f ? Vector3.Cross(Vector3.up, away.normalized) : Vector3.right;
            shakeDegrees = degrees;
            shakeStart = Time.unscaledTime;
            enabled = true;
        }

        if (Bursts && Application.isPlaying && node.Worked > 0f && result != SwingResult.Glancing)
        {
            Loosen(point, from);
        }

        switch (result)
        {
            case SwingResult.Critical: onCritical.Invoke(); break;
            case SwingResult.Normal: onNormal.Invoke(); break;
            default: onGlancing.Invoke(); break;
        }
    }

    private void OnHarvested()
    {
        // Broken while the player was away, laid down on coming home: nothing to hear or see break.
        if (node.BreaksQuietly)
        {
            ClearPieces();
            return;
        }

        Vector3 centre = Bounds(out Bounds bounds) ? bounds.center : transform.position + Vector3.up;
        if (body != null)
        {
            centre = body.HitPoint(transform.position - transform.forward);
        }

        Play(HarvestMoment.Harvested, centre, centre - transform.forward);
        onHarvested.Invoke();
        if (Bursts && Application.isPlaying)
        {
            Burst();
        }

        if (node.Definition != null && node.Definition.DepleteOnGather && BreakSeconds > 0f)
        {
            shakeStart = -1f;
            regrowStart = -1f;
            ResetPose();
            breakSeconds = BreakSeconds;
            sinkDepth = Bounds(out bounds) ? bounds.size.y * 0.3f : 0.3f;
            breakStart = Time.time;
            enabled = true;
        }
    }

    private void Burst()
    {
        HarvestFeedbackProfile feel = Profile;
        if (feel == null || visualRoot == null || !Bounds(out Bounds whole))
        {
            return;
        }

        GameObject worker = node.TryGetComponent(out Interactable interaction) ? interaction.Interactor : null;
        Vector3 from = worker != null ? worker.transform.position : whole.center;
        if (split)
        {
            // Worked already: what is left of it bursts, the loosened pieces long gone.
            var left = new List<(Mesh piece, MeshRenderer part)>();
            foreach ((Mesh piece, MeshRenderer part, GameObject shown) in pieces)
            {
                if (shown != null)
                {
                    left.Add((piece, part));
                }
            }

            RockChunk.Burst(left, splitBounds, feel, from);
            ClearPieces();
        }
        else
        {
            List<MeshRenderer> parts = NodeFracture.DrawnParts(visualRoot);
            parts.RemoveAll(part => OutlineCopies.IsCopy(part) || !part.gameObject.activeInHierarchy);
            RockChunk.Burst(parts, whole, node.Definition.Fracture, feel, from);
        }

        CameraShake.Add(feel.BurstShake);
    }

    private void OnRegrown()
    {
        Mend();
        breakStart = -1f;
        ResetPose();
        regrowSeconds = Profile != null ? Profile.RegrowSeconds : 0f;
        if (regrowSeconds > 0f && visualRoot != null)
        {
            regrowStart = Time.time;
            visualRoot.localScale = baseScale * BrokenScale;
            enabled = true;
        }

        onRegrown.Invoke();
    }

    // Knocks loose the pieces the work done so far asks for (ResourceNode.Worked: up to LooseMost of them), those nearest the blow first.
    private void Loosen(Vector3 point, Vector3 from)
    {
        HarvestFeedbackProfile feel = Profile;
        if (feel == null || (!split && !Split()))
        {
            return;
        }

        int wanted = LooseFor(node.Worked, pieces.Count);
        while (loosened < wanted)
        {
            int nearest = -1;
            float best = float.MaxValue;
            for (int i = 0; i < pieces.Count; i++)
            {
                if (pieces[i].shown == null)
                {
                    continue;
                }

                float distance = (pieces[i].part.transform.TransformPoint(pieces[i].piece.bounds.center) - point).sqrMagnitude;
                if (distance < best)
                {
                    best = distance;
                    nearest = i;
                }
            }

            if (nearest < 0)
            {
                return;
            }

            (Mesh piece, MeshRenderer part, GameObject shown) = pieces[nearest];
            Destroy(shown);
            pieces[nearest] = (piece, part, null);
            loosened++;
            RockChunk.Knock(piece, part, splitBounds, feel, from, KnockStrength);
        }
    }

    /// <summary>How many of <paramref name="count"/> pieces are loose with <paramref name="worked"/> (0-1) of the work done: at least one
    /// for any blow that bit (a 2-swing ore's first blow), at most half before the last.</summary>
    public static int LooseFor(float worked, int count)
    {
        if (worked <= 0f || count <= 0)
        {
            return 0;
        }

        int most = Mathf.FloorToInt(count * LooseMost);
        return Mathf.Clamp(Mathf.RoundToInt(worked * count * LooseMost), Mathf.Min(1, most), most);
    }

    // The model's place taken by its pieces, laid exactly where they were cracked from, so nothing moves until one is knocked loose. False
    // when the model has no pieces (a part that isn't cracked stays whole).
    private bool Split()
    {
        NodeFracture fracture = node.Definition != null ? node.Definition.Fracture : null;
        if (fracture == null || visualRoot == null || !Bounds(out splitBounds))
        {
            return false;
        }

        List<MeshRenderer> parts = NodeFracture.DrawnParts(visualRoot);
        parts.RemoveAll(part => OutlineCopies.IsCopy(part) || !part.gameObject.activeInHierarchy || !part.enabled);
        HarvestFeedbackProfile feel = Profile;
        foreach (MeshRenderer part in parts)
        {
            Mesh source = part.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
            Mesh[] cracked = source != null ? fracture.PiecesOf(source) : null;
            if (cracked == null)
            {
                continue;
            }

            Material surface = part.sharedMaterial;
            Material inside = feel != null && feel.PieceInterior != null ? feel.PieceInterior : surface;
            foreach (Mesh piece in cracked)
            {
                var shown = new GameObject("Piece");
                shown.transform.SetParent(part.transform, false);
                shown.layer = part.gameObject.layer;
                shown.AddComponent<MeshFilter>().sharedMesh = piece;
                var look = shown.AddComponent<MeshRenderer>();
                look.sharedMaterials = piece.subMeshCount > 1 ? new[] { surface, inside } : new[] { surface };
                look.shadowCastingMode = part.shadowCastingMode;
                look.receiveShadows = part.receiveShadows;
                pieces.Add((piece, part, shown));
            }
        }

        if (pieces.Count == 0)
        {
            return false;
        }

        // Every level of the model goes while its pieces stand in for it: a far level left drawn would show a whole rock behind them.
        foreach (Renderer drawn in visualRoot.GetComponentsInChildren<Renderer>(false))
        {
            if (drawn.enabled && !(drawn is ParticleSystemRenderer) && !OutlineCopies.IsCopy(drawn) && drawn.name != "Piece")
            {
                drawn.enabled = false;
                hiddenModel.Add(drawn);
            }
        }

        split = true;
        loosened = 0;
        return true;
    }

    // The pieces taken away (burst, broken quietly): the model stays hidden, as the depleted node keeps it (ResourceNode).
    private void ClearPieces()
    {
        foreach ((Mesh _, MeshRenderer _, GameObject shown) in pieces)
        {
            if (shown != null)
            {
                Destroy(shown);
            }
        }

        pieces.Clear();
        hiddenModel.Clear();
        loosened = 0;
        split = false;
    }

    // The whole model back (grown back, or put away while worked): its pieces gone, its own renderers drawn while the node stands.
    private void Mend()
    {
        if (!split)
        {
            return;
        }

        bool standing = node == null || !node.IsDepleted;
        foreach (Renderer drawn in hiddenModel)
        {
            if (drawn != null)
            {
                drawn.enabled = standing;
            }
        }

        ClearPieces();
    }

    private void Play(HarvestMoment moment, Vector3 point, Vector3 facing)
    {
        HarvestFeedbackProfile own = OwnProfile;
        HarvestFeedbackProfile fallback = DefaultProfile;
        AudioManager.Play(HarvestFeedbackProfile.SoundFor(own, fallback, moment), point, body != null ? body.HarvestSize : 1f);

        GameObject effect = HarvestFeedbackProfile.EffectFor(own, fallback, moment);
        if (effect != null && Application.isPlaying)
        {
            Vector3 toward = facing - point;
            toward.y = 0f;
            Quaternion rotation = toward.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(toward.normalized) : Quaternion.identity;
            PrefabPool.Spawn(effect, point, rotation);
        }
    }

    // Where the tool meets the model: the side facing the player, about waist height.
    private Vector3 HitPoint(Vector3 from)
    {
        if (!Bounds(out Bounds bounds))
        {
            return transform.position + Vector3.up;
        }

        float height = bounds.min.y + Mathf.Min(1f, bounds.size.y * 0.5f);
        return bounds.ClosestPoint(new Vector3(from.x, height, from.z));
    }

    private bool Bounds(out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        foreach (Renderer part in renderers)
        {
            if (part == null || part is ParticleSystemRenderer)
            {
                continue;
            }

            if (found)
            {
                bounds.Encapsulate(part.bounds);
            }
            else
            {
                bounds = part.bounds;
                found = true;
            }
        }

        return found;
    }

    private void Update()
    {
        if (visualRoot == null)
        {
            enabled = false;
            return;
        }

        bool busy = false;
        if (breakStart >= 0f)
        {
            float t = Mathf.Clamp01((Time.time - breakStart) / breakSeconds);
            float eased = t * t;
            visualRoot.localScale = baseScale * Mathf.Lerp(1f, BrokenScale, eased);
            visualRoot.localPosition = basePosition + LocalDown() * (sinkDepth * eased);
            // Stays broken (small and sunk) while hidden, so regrowing pops up from there.
            busy = t < 1f;
        }
        else if (regrowStart >= 0f)
        {
            float t = (Time.time - regrowStart) / regrowSeconds;
            if (t >= 1f)
            {
                regrowStart = -1f;
                visualRoot.localScale = baseScale;
            }
            else
            {
                // Grows with a small overshoot, like a spring settling.
                float grow = 1f + Mathf.Sin(t * Mathf.PI) * 0.15f * (1f - t);
                visualRoot.localScale = baseScale * (Mathf.Lerp(BrokenScale, 1f, 1f - (1f - t) * (1f - t)) * grow);
                busy = true;
            }
        }

        if (shakeStart >= 0f)
        {
            float t = (Time.unscaledTime - shakeStart) / ShakeSeconds;
            if (t >= 1f)
            {
                shakeStart = -1f;
                visualRoot.localRotation = baseRotation;
            }
            else
            {
                float angle = shakeDegrees * Mathf.Sin(t * Mathf.PI * 2f * ShakeWobbles) * (1f - t);
                Vector3 axis = visualRoot.parent != null ? visualRoot.parent.InverseTransformDirection(shakeAxis) : shakeAxis;
                visualRoot.localRotation = Quaternion.AngleAxis(angle, axis) * baseRotation;
                busy = true;
            }
        }

        enabled = busy;
    }

    private Vector3 LocalDown()
    {
        return visualRoot.parent != null ? visualRoot.parent.InverseTransformDirection(Vector3.down) : Vector3.down;
    }

    private void ResetPose()
    {
        if (visualRoot == null)
        {
            return;
        }

        visualRoot.localScale = baseScale;
        visualRoot.localPosition = basePosition;
        visualRoot.localRotation = baseRotation;
    }
}
