using UnityEngine;

/// <summary>Starts home quests only at home, preserving legacy saves and direct Editor starts.</summary>
public sealed class PrologueHomecoming : MonoBehaviour
{
    [SerializeField] private PrologueDefinition prologue;
    [SerializeField, RaisedByGame] private GameEventDefinition homeEnteredEvent;
    [SerializeField, RaisedByGame] private GameEventDefinition reunitedTrailEvent;

    private void Start() => SceneTransition.WhenReady(Arrive);

    private void Arrive()
    {
        if (this == null || Player.Current == null) return;
        GameEvents.Raise(homeEnteredEvent);
        if (prologue == null || !GameSession.Quests.HasHappened(prologue.FinishedEvent) ||
            GameSession.Quests.HasHappened(reunitedTrailEvent)) return;
        GameEvents.Raise(reunitedTrailEvent);
        // A game begun at the Haven, not walked (BeginAtHaven): the playtest log tells the two starts apart.
        if (BeginAtHaven.BeganHere(GameSession.Quests))
        {
            PrologueMotive motive = BeginAtHaven.MotiveOf(prologue, GameSession.Quests);
            ItemStack weapon = Player.Current.Equipment != null ? Player.Current.Equipment.MainHand : ItemStack.Empty;
            PlaytestLogger.Note(PlaytestLog.BeganAtHaven, motive != null ? motive.Raises.Id : "-", 0, weapon.IsEmpty ? "" : weapon.Item.DisplayName);
        }

        GameMessages.Post(prologue.HomecomingText);
        if (!SaveGameService.TrySave(out string saveProblem))
            GameMessages.Post("Your arrival could not be saved: " + saveProblem, MessageKind.Warning);
    }
}
