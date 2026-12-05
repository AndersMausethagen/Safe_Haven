/// <summary>
/// Naming the raven and the hound in the horse's name window (NameAsk): asked once each is the player's, and again from the journal.
/// Each answer is written to the game being played when it is given (the raven on the character's progress, the hound on the Haven), so
/// an ask left waiting never renames another game's animal.
/// </summary>
public static class BeastNames
{
    public static NameAsk Raven()
    {
        BeastSettings settings = BeastSettings.Current;
        RavenRecord raven = GameSession.Progress.Beasts.raven;
        return new NameAsk
        {
            Key = "raven",
            Kicker = "A RAVEN OF YOUR OWN",
            Question = raven.tamed && !string.IsNullOrWhiteSpace(raven.name) ? $"A new name for {raven.name}?" : "What will you call it?",
            Current = raven.name,
            Picture = settings.RavenPicture,
            Names = settings.RavenNames,
            Apply = name =>
            {
                RavenRecord now = GameSession.Progress.Beasts.raven;
                string clean = CharacterAppearance.CleanName(name);
                now.name = string.IsNullOrWhiteSpace(clean) ? settings.RavenName : clean;
                BeastSay.Post("Pencil", $"You call it {now.name}.", MessageKind.Gain);
            },
        };
    }

    /// <summary>The Haven's hound, its <paramref name="body"/> shown live (null: its painting).</summary>
    public static NameAsk Hound(Hound body)
    {
        BeastSettings settings = BeastSettings.Current;
        HoundRecord hound = GameSession.Here.Hound;
        return new NameAsk
        {
            Key = "hound",
            Kicker = hound.IsGrown ? "A HOUND OF YOUR OWN" : "A PUP OF YOUR OWN",
            Question = hound.named ? $"A new name for {hound.name}?" : "What will you call it?",
            Current = hound.name,
            Picture = hound.IsGrown ? settings.HoundPicture : settings.PupPicture,
            Portrait = body != null ? body.transform : null,
            Names = settings.HoundNames,
            Apply = name =>
            {
                HoundRecord now = GameSession.Home.Hound;
                if (!now.owned || HavenVisit.IsVisiting)
                {
                    return;
                }

                string clean = CharacterAppearance.CleanName(name);
                now.name = string.IsNullOrWhiteSpace(clean) ? settings.HoundName : clean;
                now.named = true;
                Hound shown = PlayerHound.Body;
                if (shown != null)
                {
                    shown.name = now.name;
                }

                BeastSay.Post("Pencil", $"You call it {now.name}.", MessageKind.Gain);
            },
        };
    }
}
