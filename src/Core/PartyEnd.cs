namespace PFPinger.Core;

public enum PartyEnd
{
    Disbanded,
    Kicked,
    Left,
}

public static class PartyEnds
{
    public static PartyEnd? FromLogMessage(uint id) => id switch
    {
        67 => PartyEnd.Kicked,
        73 or 7448 or 7469 => PartyEnd.Disbanded,
        4 or 68 or 70 or 72 or 7447 => PartyEnd.Left,
        _ => null,
    };
}
