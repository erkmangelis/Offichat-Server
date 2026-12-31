using Offichat.Application.Protocol;

namespace Offichat.Application.Games;

public static class RockPaperScissors
{
    /// <summary>
    /// The hand that wins when everyone shows theirs at once, for any number of people. Null is a draw: all
    /// hands are the same, or all three are there.
    /// </summary>
    public static Hand? WinningHand(IEnumerable<Hand> hands)
    {
        var shown = hands.Distinct().ToList();
        if (shown.Count != 2)
            return null;
        return Beats(shown[0], shown[1]) ? shown[0] : shown[1];
    }

    private static bool Beats(Hand one, Hand other) => (one, other) is
        (Hand.Rock, Hand.Scissors) or (Hand.Paper, Hand.Rock) or (Hand.Scissors, Hand.Paper);
}
