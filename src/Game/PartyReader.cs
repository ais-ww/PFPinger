using System.Collections.Generic;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using PFPinger.Core;

namespace PFPinger.Game;

internal static class PartyReader
{
    public static unsafe bool IsLeader(IPartyList partyList, ulong self)
    {
        var crossRealm = InfoProxyCrossRealm.Instance();
        if (crossRealm != null && crossRealm->IsInCrossRealmParty)
            return InfoProxyCrossRealm.IsLocalPlayerPartyLeader();

        return partyList.Length == 0 || (ulong?)partyList[(int)partyList.PartyLeaderIndex]?.ContentId == self;
    }

    public static unsafe int[]? ReadGroups()
    {
        var crossRealm = InfoProxyCrossRealm.Instance();
        if (crossRealm == null || !crossRealm->IsInCrossRealmParty || crossRealm->GroupCount < 2)
            return null;

        var sizes = new int[crossRealm->GroupCount];
        for (var i = 0; i < sizes.Length; i++)
            sizes[i] = (int)InfoProxyCrossRealm.GetGroupMemberCount(i);
        return sizes;
    }

    public static unsafe List<Member> Read(IPartyList partyList)
    {
        var members = new List<Member>();
        var crossRealm = InfoProxyCrossRealm.Instance();
        if (crossRealm != null && crossRealm->IsInCrossRealmParty)
        {
            var group = crossRealm->LocalPlayerGroupIndex;
            var count = InfoProxyCrossRealm.GetGroupMemberCount(group);
            for (var i = 0u; i < count; i++)
            {
                var member = InfoProxyCrossRealm.GetGroupMember(i, group);
                if (member != null)
                    members.Add(new Member(member->ContentId, member->NameString, member->ClassJobId, (uint)member->HomeWorld));
            }
        }
        else
        {
            foreach (var member in partyList)
                members.Add(new Member((ulong)member.ContentId, member.Name.TextValue, member.ClassJob.RowId, member.World.RowId));
        }

        return members;
    }
}
