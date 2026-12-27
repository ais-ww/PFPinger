using System.Collections.Generic;
using System.Linq;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using PFPinger.Core;

namespace PFPinger.Game;

internal static class DutyReader
{
    public static unsafe (AgentLookingForGroup.DutyCategory Category, ushort Id)? Read(bool recruiting, IReadOnlyList<Member> party, ulong self)
    {
        var agent = AgentLookingForGroup.Instance();
        if (agent == null)
            return null;

        if (recruiting)
            return (agent->StoredRecruitmentInfo.SelectedCategory, agent->StoredRecruitmentInfo.SelectedDutyId);

        var leader = agent->LastViewedListing.LeaderContentId;
        if (leader != self && party.Any(m => m.Id == leader))
            return (agent->LastViewedListing.Category, agent->LastViewedListing.DutyId);

        return null;
    }
}
