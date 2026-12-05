/// <summary>The build menu's tabs. Buildings are sorted into them by what they are (BuildingDefinition), not by a field.</summary>
public enum BuildCategory
{
    Stations,
    Walls,
    Structures,
    Manage,
    Decorations,
    Defence,
}

public static class BuildCategories
{
    public static BuildCategory Of(BuildingDefinition building)
    {
        // A station's extensions (a bellows, a log rack) sit with the stations they extend.
        if (building.Station != CraftingStationType.None || building.Extends != null)
        {
            return BuildCategory.Stations;
        }

        if (building.PlaceInLines)
        {
            return BuildCategory.Walls;
        }

        if (building.Defence)
        {
            return BuildCategory.Defence;
        }

        return building.Decoration ? BuildCategory.Decorations : BuildCategory.Structures;
    }

    /// <summary>
    /// The build menu's order within a tab: the buildings' own order (SortOrder, the order they come in a game), but a station's
    /// extensions right after their station and a wall's gate right after its wall, so what goes together stands together.
    /// </summary>
    public static int CompareInTab(BuildingDefinition a, BuildingDefinition b)
    {
        BuildingDefinition headA = Head(a);
        BuildingDefinition headB = Head(b);
        if (headA != headB)
        {
            return RecipeBook.CompareForDisplay(headA, headB);
        }

        int byHead = (a == headA ? 0 : 1).CompareTo(b == headB ? 0 : 1);
        return byHead != 0 ? byHead : RecipeBook.CompareForDisplay(a, b);
    }

    // What a building sits under in the menu: the station it extends, the wall it is the gate of, or itself.
    private static BuildingDefinition Head(BuildingDefinition building)
    {
        if (building.Extends != null)
        {
            return building.Extends;
        }

        if (building.IsGate)
        {
            foreach (BuildingDefinition wall in ContentDatabase.Current.Buildings)
            {
                if (wall != null && wall.GateVersion == building)
                {
                    return wall;
                }
            }
        }

        return building;
    }

    public static string Name(BuildCategory category)
    {
        switch (category)
        {
            case BuildCategory.Stations: return "Crafting Stations";
            case BuildCategory.Walls: return "Fences & Paths";
            case BuildCategory.Structures: return "Structures";
            case BuildCategory.Decorations: return "Decorations";
            case BuildCategory.Defence: return "Defence";
            default: return "Manage";
        }
    }
}
