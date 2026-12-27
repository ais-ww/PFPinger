using PFPinger.Core;

const ulong Me = 1;
var failures = 0;

static List<Member> Party(int size) => Enumerable.Range(1, size).Select(i => new Member((ulong)i, $"P{i}", 19)).ToList();

void Check(string name, bool ok)
{
    Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}");
    if (!ok) failures++;
}

PartyWatcher Seen(int size)
{
    var watcher = new PartyWatcher();
    watcher.Update(Party(size), Me);
    return watcher;
}

Check("the first look reports nothing", new PartyWatcher().Update(Party(8), Me) is { Joined.Count: 0, BecameFull: false });
Check("the first person joining is reported", Seen(0).Update(Party(2), Me).Joined.Single().Id == 2);
Check("joining an existing party reports nobody", Seen(0).Update(Party(5), Me).Joined.Count == 0);
Check("joining as the eighth is a full party", Seen(0).Update(Party(8), Me).BecameFull);
Check("the eighth member fills the party", Seen(7).Update(Party(8), Me) is { Joined.Count: 1, BecameFull: true });
Check("a party that stays full is not reported again", Seen(8).Update(Party(8), Me) is { Joined.Count: 0, BecameFull: false });
Check("someone leaving is reported by name", Seen(8).Update(Party(7), Me) is { Joined.Count: 0, Left: [{ Name: "P8" }], BecameFull: false });
Check("the only joiner leaving your listing is reported", Seen(2).Update(Party(0), Me, recruiting: true) is { Left: [{ Id: 2 }], Disbanded: false });
Check("a duo ending with no listing up is a disband", Seen(2).Update(Party(0), Me) is { Left.Count: 0, Disbanded: true });
Check("a party vanishing at once is a disband", Seen(5).Update(Party(0), Me, recruiting: true) is { Left.Count: 0, Disbanded: true });
Check("staying alone is not a disband", Seen(0).Update(Party(0), Me) is { Disbanded: false });
Check("a freed spot filled again is a full party again", Seen(7).Update(Party(8), Me).BecameFull);

Check("a removal reads as a kick", PartyEnds.FromLogMessage(67) == PartyEnd.Kicked);
Check("a cross-world disband reads as a disband", PartyEnds.FromLogMessage(7448) == PartyEnd.Disbanded);
Check("leaving yourself reads as leaving", PartyEnds.FromLogMessage(70) == PartyEnd.Left);
Check("other messages say nothing", PartyEnds.FromLogMessage(60) is null);

AllianceWatcher Alliance(params int[] groups)
{
    var watcher = new AllianceWatcher();
    watcher.Update(groups);
    return watcher;
}

Check("the first look at an alliance reports nothing", new AllianceWatcher().Update([8, 8, 8]) is { GroupsFilled.Count: 0, Full: false });
Check("a group reaching eight is reported", Alliance(8, 7, 2).Update([8, 8, 2]) is { GroupsFilled: [2], Full: false });
Check("the last group filling is a full alliance", Alliance(8, 8, 7).Update([8, 8, 8]) is { GroupsFilled: [3], Full: true });
Check("a full alliance is not reported again", Alliance(8, 8, 8).Update([8, 8, 8]) is { GroupsFilled.Count: 0, Full: false });
Check("people joining a group that is not full report nothing", Alliance(3, 0, 0).Update([5, 1, 0]) is { GroupsFilled.Count: 0, Full: false });
Check("a spot filled again is reported again", Alliance(8, 7, 0).Update([8, 8, 0]) is { GroupsFilled: [2] });
Check("the alliance forming is not a group filling", Alliance(8).Update([8, 1, 0]) is { GroupsFilled.Count: 0, Full: false });
Check("leaving the alliance and coming back reports nothing", new AllianceWatcher().Also(w => w.Update([8, 8, 8])).Also(w => w.Update(null)).Update([8, 8, 8]) is { Full: false });

return failures;

static class WatcherExtensions
{
    public static T Also<T>(this T value, Action<T> action)
    {
        action(value);
        return value;
    }
}
