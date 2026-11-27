using System;
using BbEeArchipelagoMod.Characters;
using BbEeArchipelagoMod.Dlc;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Items;

/// <summary>
/// Character item handler (#75). The ledger already recorded the AP-owned character set;
/// this handler performs the game mutation through the vanilla resource path, is
/// idempotent against the live split pack (a restored pre-grant save is repaired), and
/// never grants a DLC actor whose pack is not installed. It does not touch the cursor.
/// </summary>
public sealed class ApCharacterItemHandler : IItemHandler
{
    public string Name => "character";
    public ApItemFamily Family => ApItemFamily.Character;

    public ApItemHandlerResult Apply(ApItemContext context)
    {
        var actorId = context.ActorId;
        if (actorId <= 0)
            return ApItemHandlerResult.Reject($"character item {context.Item.ItemId} has no actor id");

        if (!ApDlcEntitlement.IsActorEntitled(actorId, out var entitlement))
        {
            // An actor that is already in the save is not granted again; the game's
            // CheckActor revoke branch owns an uninstalled DLC actor. Only a new grant
            // is refused, so a duplicate item never blocks the ledger by itself.
            if (ApCharacterBridge.IsOwned(actorId) == true)
                return ApItemHandlerResult.Ok();

            ApLog.Warn(
                "Characters",
                $"item {context.Item.ItemId} ({context.DisplayName}) refused: {entitlement}");
            return ApItemHandlerResult.Reject(
                $"character {actorId} is not entitled: {entitlement}");
        }

        var outcome = ApCharacterBridge.GrantActor(actorId);
        if (!outcome.Ok)
            return ApItemHandlerResult.Retry(outcome.Reason);

        ApLog.Info(
            "Characters",
            outcome.Granted
                ? $"item grant actor={actorId} {context.DisplayName} probe[{outcome.Probe}]"
                : $"item grant actor={actorId} already owned ({context.DisplayName}) probe[{outcome.Probe}]");

        return ApItemHandlerResult.Ok();
    }
}
