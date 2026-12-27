using System.Collections.Generic;
using System.Linq;

namespace PFPinger.Core;

public readonly record struct Member(ulong Id, string Name, uint JobId, uint WorldId = 0);

public sealed record PartyChange(IReadOnlyList<Member> Joined, IReadOnlyList<Member> Left, bool BecameFull, bool Disbanded);

public sealed class PartyWatcher
{
    public const int FullParty = 8;

    private Dictionary<ulong, Member>? known;

    public PartyChange Update(IReadOnlyList<Member> party, ulong self, bool recruiting = false)
    {
        var previous = known;
        var current = new Dictionary<ulong, Member>();
        foreach (var member in party)
            current[member.Id] = member;
        known = current;

        if (previous is null)
            return new PartyChange([], [], false, false);

        var joined = party.Where(m => m.Id != self && !previous.ContainsKey(m.Id)).ToList();
        var left = previous.Values.Where(m => m.Id != self && !current.ContainsKey(m.Id)).ToList();

        if (joined.Count > 1 && previous.Keys.All(id => id == self))
            joined = [];

        var others = previous.Keys.Count(id => id != self);
        var disbanded = current.Keys.All(id => id == self) && (others > 1 || (others == 1 && !recruiting));
        if (disbanded)
            left = [];

        var becameFull = previous.Count < FullParty && current.Count >= FullParty;
        return new PartyChange(joined, left, becameFull, disbanded);
    }
}
