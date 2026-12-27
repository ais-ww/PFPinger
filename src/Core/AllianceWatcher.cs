using System.Collections.Generic;
using System.Linq;

namespace PFPinger.Core;

public sealed record AllianceChange(IReadOnlyList<int> GroupsFilled, bool Full);

public sealed class AllianceWatcher
{
    public const int GroupSize = 8;

    private int[]? known;

    public AllianceChange Update(IReadOnlyList<int>? groups)
    {
        var previous = known;
        known = groups?.ToArray();

        if (previous is null || known is null || previous.Length != known.Length)
            return new AllianceChange([], false);

        var filled = Enumerable.Range(0, known.Length)
            .Where(i => previous[i] < GroupSize && known[i] >= GroupSize)
            .Select(i => i + 1)
            .ToList();
        var total = known.Length * GroupSize;
        return new AllianceChange(filled, previous.Sum() < total && known.Sum() >= total);
    }
}
