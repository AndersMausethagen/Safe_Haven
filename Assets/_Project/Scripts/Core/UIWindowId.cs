/// <summary>
/// Identifies a UI window so input can ask for it without referencing the window itself. Values are serialized as
/// numbers, so add new windows at the end and never renumber.
/// </summary>
public enum UIWindowId
{
    /// <summary>The old raw resource bars. Nothing opens them now: essences are shown in the bag.</summary>
    Resources = 0,
    /// <summary>The item bag and crafting (B).</summary>
    Items = 1,
    /// <summary>Choosing modifiers and entering a raid, opened at a raid portal.</summary>
    RaidPreparation = 2,
    /// <summary>What happened in the last raid, shown on returning to Safe Haven.</summary>
    RaidSummary = 3,
    /// <summary>The stash in Safe Haven, opened at the stash chest.</summary>
    Stash = 4,
    /// <summary>The skill book and skill bar loadout (K).</summary>
    Skills = 5,
    /// <summary>The shared menu for the portal, portal, residents, altar, repairs and building upgrades.</summary>
    ActionMenu = 6,
    /// <summary>The character screen: worn gear and stats (C).</summary>
    Character = 7,
    /// <summary>The Escape menu: continue, save, load, options and quit. Pauses the game while open.</summary>
    PauseMenu = 8,
    /// <summary>A crafting station's recipes, queue and output, opened at the station.</summary>
    Station = 9,
    /// <summary>A conversation: the speaker's portrait, their line and the player's answers (DialogueBox).</summary>
    Dialogue = 10,
    /// <summary>The skills: their levels, perks and Insight (N).</summary>
    Proficiencies = 11,
    /// <summary>The overview of Safe Haven: its rank, renown, people and what to do next (H).</summary>
    Haven = 12,
    /// <summary>The Purification Altar: purifying, empowering and enchanting gear, deepening skills.</summary>
    Altar = 13,
    /// <summary>A cart's or boat's cargo beside the bag.</summary>
    Cargo = 14,
    /// <summary>The build menu (G): every known building as a picture card, by category.</summary>
    Build = 15,
    /// <summary>The cheat menu for playtesting (F1).</summary>
    Cheats = 16,
    /// <summary>The journal (J): backstory, quests, creatures and how things work.</summary>
    Journal = 17,
    /// <summary>A tutorial: how one thing in the game works, with its picture (T, or the notice that one is waiting).</summary>
    Tutorial = 18,
    /// <summary>Naming a horse once it is tamed, or again from its menu.</summary>
    HorseName = 19,
    /// <summary>A horse's panel: its picture, its numbers, what it has learned and wears (HorsePanelWindow).</summary>
    HorsePanel = 20,
    /// <summary>The Haven's portal: its painting, its words, what it offers (PortalWindow).</summary>
    Portal = 21,
    /// <summary>A resident's page: their picture, home, work and story; where their home is chosen (ResidentWindow).</summary>
    ResidentPanel = 22,
    /// <summary>A building's Upgrade window: its next tier and modules (BuildingUpgradeWindow, the build menu's Manage › Upgrade).</summary>
    BuildingUpgrade = 23,
    /// <summary>A playtester's report: Bug, Idea, Confusing or Liked, with a screenshot (F8, or Escape › Report; PlaytestReportWindow).</summary>
    PlaytestReport = 24,
    /// <summary>Who does what: everyone's level in every known trade (WorkGridWindow).</summary>
    WorkGrid = 25,
    /// <summary>What a slain creature carried, opened by looting its body (LootWindow, LootableRemains).</summary>
    Loot = 26,
    /// <summary>The barter with a trader at the Trading Post (TradeWindow).</summary>
    Trade = 27,
    /// <summary>The Haven's fighters' kit: their weapon and body piece, given, swapped and taken back (PeopleKitWindow).</summary>
    PeopleKit = 28,
    /// <summary>A Haven rank's two oaths, one to swear for good (HavenOathWindow).</summary>
    HavenOath = 29,
}
