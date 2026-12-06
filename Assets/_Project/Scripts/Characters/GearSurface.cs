using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What a generated model's surface shows of its item's state. It shows its worn texture (grime, scratches and rust or
/// patina from LocalSpawn) once the item is worn down (DurabilitySettings.WornLookBelow), and its as-made texture again
/// once repaired. Its engraved inscriptions (the material's emission map) light up in the work's colour once the item
/// is enchanted or empowered. Sits on each mesh of a held model and of a Gear Look's pieces; HeldItemView and
/// PlayerLook tell it the item's state.
/// <para>
/// Both go through the renderer's property block, never by swapping materials: CharacterWetness puts wet copies of
/// every material on a character in the rain (and the dry ones back after), which a swap by material would lose, and
/// HitReaction keeps a renderer's own block across its flash. The importer gives a generated mesh one material only.
/// </para>
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Safe Haven/Characters/Gear Surface")]
public sealed class GearSurface : MonoBehaviour
{
    private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
    private static readonly int MainTex = Shader.PropertyToID("_MainTex");
    private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

    [Tooltip("The Gear Look this mesh belongs to, so one piece of an outfit is told apart from the rest. Empty on a held model.")]
    [SerializeField] private GearLookDefinition look;
    [Tooltip("The albedo as made (the material's own), put back once the item is repaired.")]
    [SerializeField] private Texture freshAlbedo;
    [Tooltip("The same albedo worn. Empty when the package had no worn texture.")]
    [SerializeField] private Texture wornAlbedo;
    [Tooltip("Its material has an inscription mask in its emission map (dark, until lit).")]
    [SerializeField] private bool inscribed;

    private static readonly List<GearSurface> Found = new List<GearSurface>();
    private MaterialPropertyBlock block;
    private bool showingWorn;
    private Color lit = Color.black;

    public GearLookDefinition Look => look;
    public bool ShowingWorn => showingWorn;
    public Color Lit => lit;

    /// <summary>Whether this stack looks worn: worn down to the settings' share, or broken. Never for gear that does not wear.</summary>
    public static bool IsWorn(ItemStack stack)
    {
        DurabilitySettings settings = DurabilitySettings.Current;
        // A lantern's and a waterskin's "durability" is their fuel and water, not wear.
        if (stack.IsEmpty || stack.Item == null || settings == null || stack.Item.IsLantern || stack.Item.HoldsWater ||
            stack.Durability > settings.WornLookBelow && !stack.IsBroken)
        {
            return false;
        }

        return GearWear.MostOf(stack.Item) > 0;
    }

    /// <summary>The inscriptions' light for this stack: the work's colour (GearGlow), black when nothing was done to it.</summary>
    public static Color InscriptionColour(ItemStack stack, EssenceSettings settings)
    {
        return settings == null ? Color.black : GearGlow.ColorFor(stack, settings) * settings.InscriptionGlow;
    }

    /// <summary>Shows every gear surface under <paramref name="root"/> (a held model) as the stack is.</summary>
    public static void Apply(GameObject root, bool showWorn, Color inscription)
    {
        if (root == null)
        {
            return;
        }

        root.GetComponentsInChildren(true, Found);
        foreach (GearSurface part in Found)
        {
            part.Show(showWorn, inscription);
        }

        Found.Clear();
    }

    /// <summary>Shows the surfaces of one Gear Look among <paramref name="surfaces"/> (a dressed character's, collected
    /// once) worn or as made.</summary>
    public static void Apply(List<GearSurface> surfaces, GearLookDefinition gearLook, bool showWorn, Color inscription)
    {
        if (surfaces == null || gearLook == null)
        {
            return;
        }

        foreach (GearSurface part in surfaces)
        {
            if (part != null && part.look == gearLook)
            {
                part.Show(showWorn, inscription);
            }
        }
    }

    /// <summary>Shows the worn texture or the one as made, and lights the inscriptions (black: dark). Leaves the
    /// renderer without a block (SRP-batched) while there is nothing to show.</summary>
    public void Show(bool showWorn, Color inscription)
    {
        showWorn &= wornAlbedo != null;
        if (!inscribed)
        {
            inscription = Color.black;
        }

        if (showWorn == showingWorn && inscription == lit || !TryGetComponent(out Renderer meshRenderer))
        {
            return;
        }

        showingWorn = showWorn;
        lit = inscription;
        block ??= new MaterialPropertyBlock();
        meshRenderer.GetPropertyBlock(block);
        if (wornAlbedo != null)
        {
            Texture albedo = showWorn ? wornAlbedo : freshAlbedo;
            if (albedo != null)
            {
                block.SetTexture(BaseMap, albedo);
                block.SetTexture(MainTex, albedo);
            }
        }

        if (inscribed)
        {
            block.SetColor(EmissionColor, inscription);
        }

        meshRenderer.SetPropertyBlock(block);
    }

#if UNITY_EDITOR
    /// <summary>Set up by GeneratedGear when it imports a LocalSpawn package.</summary>
    public void EditorSet(GearLookDefinition gearLook, Texture made, Texture wornDown, bool hasInscriptions)
    {
        look = gearLook;
        freshAlbedo = made;
        wornAlbedo = wornDown;
        inscribed = hasInscriptions;
    }
#endif
}
