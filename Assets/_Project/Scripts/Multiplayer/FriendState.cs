/// <summary>How a friend in your place counts (NetworkPlayerAvatar.Is, Friends): the one answer to "a friend here, and how".</summary>
public enum FriendState
{
    /// <summary>In your place (scene and run), drawn or not.</summary>
    Here,
    /// <summary>In your place and drawn there.</summary>
    Shown,
    /// <summary>Drawn here with health left (a downed friend still has some).</summary>
    Alive,
    /// <summary>Drawn here, standing or down and waiting to be helped up: the party a fight is scaled for (no flapping as one goes down).</summary>
    UpOrWaiting,
    /// <summary>Drawn here, neither down nor out.</summary>
    Up,
}
