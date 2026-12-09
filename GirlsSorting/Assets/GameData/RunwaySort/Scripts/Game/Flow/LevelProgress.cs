/// <summary>
/// The level number for analytics and ads, readable from any scene with no GameManager needed (for example the
/// Splash scene). While a level is being played it is that level's number. Before any level starts, it is the
/// saved next level. It keeps counting after the last designed level (101, 102, ...), so funnels stay unique.
/// </summary>
public static class LevelProgress
{
    static int _current;

    public static int LevelCounter
    {
        get { return _current > 0 ? _current : RunwaySort.SaveService.Load().level; }
    }

    /// <summary>Called by the GameManager when a level starts.</summary>
    internal static void SetCurrent(int level)
    {
        _current = level;
    }
}
