/// <summary>Finds beat and bar lines in a looping clip. Shared by Intensity Sets and Stem Sets.</summary>
public static class MusicTiming
{
    public static double BeatSeconds(float tempo) => 60.0 / System.Math.Max(tempo, 1f);

    public static double BarSeconds(float tempo, int beatsPerBar) => BeatSeconds(tempo) * System.Math.Max(beatsPerBar, 1);

    /// <summary>Clip seconds between the points a change can land on, or 0 when it doesn't have to wait.</summary>
    public static double Grid(IntensitySwitch switchOn, float tempo, int beatsPerBar) => switchOn switch
    {
        IntensitySwitch.NextBar => BarSeconds(tempo, beatsPerBar),
        IntensitySwitch.NextBeat => BeatSeconds(tempo),
        _ => 0
    };

    /// <summary>
    /// The first line at or after a clip time. Past the loop point it counts from the start of the next
    /// loop, so the result can be later than the end of the clip.
    /// </summary>
    public static double NextLine(double clipTime, double loopPoint, double grid, double firstBeat)
    {
        if (grid <= 0) return clipTime;
        double line = Line(clipTime, grid, firstBeat);
        return line <= loopPoint + 0.001 ? line : loopPoint + Line(System.Math.Max(clipTime - loopPoint, 0), grid, firstBeat);
    }

    private static double Line(double time, double grid, double firstBeat)
        => firstBeat + System.Math.Ceiling((time - firstBeat) / grid - 0.0001) * grid;
}
