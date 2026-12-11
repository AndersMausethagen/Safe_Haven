using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// An oath's building used (its Interactable): a page with the oath's painting, what it is, what it does and how it stands now (doves a
/// raid, seeds in store, the sagas sung and the deeds still to do), so what was sworn can be looked at where it stands. Where it belongs:
/// on each oath building's prefab (AgentScripts/BuildHavenOaths.cs), next to an Interactable that doesn't deactivate.
/// </summary>
[RequireComponent(typeof(Interactable))]
[InAFriendsHaven(HavenUse.Anyone, "a page to read: what the host swore and how it stands; it has nothing to choose")]
public sealed class OathBuilding : MonoBehaviour
{
    [Tooltip("The oath this building stands for.")]
    [SerializeField] private HavenOathDefinition oath;
    [SerializeField, Min(1f)] private float menuRange = 6f;

    private Interactable interactable;

    public HavenOathDefinition Oath => oath;

#if UNITY_EDITOR
    public void Author(HavenOathDefinition sworn) => oath = sworn;
#endif

    private void Awake() => interactable = GetComponent<Interactable>();

    private void OnEnable() => interactable.Completed.AddListener(OnUsed);

    private void OnDisable() => interactable.Completed.RemoveListener(OnUsed);

    private void OnUsed()
    {
        GameObject user = interactable.Interactor;
        if (ActionMenuWindow.Current != null && oath != null)
        {
            ActionMenuWindow.Current.Open(BuildPage, user, transform, menuRange);
        }
    }

    private MenuPage BuildPage()
    {
        var page = new MenuPage { Title = oath.DisplayName, Body = oath.Pitch, Picture = oath.Picture };
        foreach (string line in oath.Does)
        {
            int bar = line.IndexOf('|');
            page.Add(new MenuAction(bar >= 0 ? line.Substring(bar + 1) : line, null, false, null) { Icon = bar > 0 ? line.Substring(0, bar) : oath.Icon });
        }

        foreach (MenuAction now in Now())
        {
            page.Add(now);
        }

        return page;
    }

    // How the oath stands now, a row or a few.
    private IEnumerable<MenuAction> Now()
    {
        OathSettings settings = OathSettings.Current;
        int tier = HavenOaths.TierIn(GameSession.Home, oath.Id, HavenSettings.Current);
        switch (oath.Id)
        {
            case OathSettings.Dovecote:
                yield return Row($"{settings.DovesAt(tier)} dove{(settings.DovesAt(tier) == 1 ? "" : "s")} a raid", $"Each carries up to {settings.DoveLoad:0} kg", "Bags");
                break;
            case OathSettings.SeekersLodge:
                yield return Row($"{settings.SeekersShareAt(tier) * 100f:0}% of a lost bag found", "After a fall, but what the Lost carry off", "Return");
                break;
            case OathSettings.SparringRing:
                yield return Row("The straw warrior", "Strike it: each blow and the damage a second over its head", "Sword");
                yield return Row("Dawn drills", "Everyone who fights practises at every dawn", "Bond");
                break;
            case OathSettings.HearthTree:
                yield return Row("Once a raid", "The blow that would fell you pulls you home, bag and all", "Flame");
                break;
            case OathSettings.Barrow:
                yield return Row("The Barrow Horn", "In your bag as each raid begins: blow it to call an ancestor", "Horn");
                break;
            case OathSettings.NornsWell:
                yield return Row($"{settings.FatesShown} fates a homecoming", "Take one on the raid's preparation, or none", "Eye");
                break;
            case OathSettings.BriarWard:
                int seeds = settings.BriarSeed != null && GameSession.Stash != null ? GameSession.Stash.Items.Count(settings.BriarSeed) : 0;
                yield return Row($"{seeds} Briar Seed{(seeds == 1 ? "" : "s")} in store", $"The grove keeps {tier * BriarWard.SeedsATier} ready", "Graze");
                break;
            case OathSettings.MeadHall:
                foreach (SagaDefinition saga in settings.Sagas)
                {
                    if (saga == null)
                    {
                        continue;
                    }

                    int done = MeadHallSagas.Done(saga, GameSession.Progress, GameSession.Home);
                    bool sung = done >= saga.Count;
                    yield return Row(saga.DisplayName, sung ? "Sung" : $"{saga.DeedText}: {Mathf.Min(done, saga.Count)} of {saga.Count}", saga.Icon, sung ? "Sung" : "");
                }

                break;
        }
    }

    private static MenuAction Row(string title, string detail, string icon, string status = "") =>
        new MenuAction(title, detail, false, null) { Icon = icon, Status = status };
}
