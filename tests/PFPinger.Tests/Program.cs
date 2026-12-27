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

return failures;
