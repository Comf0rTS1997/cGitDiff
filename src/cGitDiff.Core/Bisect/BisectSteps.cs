namespace cGitDiff.Core.Bisect;

/// <summary>The step estimate git prints as "roughly n steps".</summary>
public static class BisectSteps
{
    private const int FewestForAStep = 3;

    /// <summary>The number of marks still needed when this many commits, the bad one included, are in play.</summary>
    public static int Estimate(int commitsInPlay)
    {
        if (commitsInPlay < FewestForAStep)
        {
            return 0;
        }

        int power = int.Log2(commitsInPlay);
        int floor = 1 << power;
        int extra = commitsInPlay - floor;
        return floor < FewestForAStep * extra ? power : power - 1;
    }
}
