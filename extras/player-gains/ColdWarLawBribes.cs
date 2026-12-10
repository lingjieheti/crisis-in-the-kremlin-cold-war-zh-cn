using System;
using System.Collections.Generic;
using System.Reflection;
using Backend.Gamedesign;
using Backend.Gamedesign.DoctrinesSystem.Doctrines;
using Backend.Gamedesign.Utils;
using Backend.Managers;
using Frontend.Doctrines;
using HarmonyLib;

internal static class ColdWarLawBribes
{
    private const int TreasuryPerPoint = 5;
    private static readonly Type ControllerType = typeof(DoctrineSceneLocalController);
    private static readonly FieldInfo DoctrineField = AccessTools.DeclaredField(ControllerType, "currentDoctrineInfo");
    private static readonly FieldInfo SelectionField = AccessTools.DeclaredField(ControllerType, "selected");
    private static readonly FieldInfo WindowField = AccessTools.DeclaredField(ControllerType, "acceptWindow");
    private static readonly MethodInfo Enact = AccessTools.DeclaredMethod(ControllerType, "AcceptDoctrine");
    private static readonly MethodInfo Transition = AccessTools.DeclaredMethod(ControllerType, "AcceptDoctrineTransition");

    [ThreadStatic] private static Offer approval;
    [ThreadStatic] private static Offer request;

    internal static void Install(Harmony patch)
    {
        if (DoctrineField == null || SelectionField == null || WindowField == null || Enact == null || Transition == null)
            throw new InvalidOperationException("The law voting interface could not be located.");

        AddHook(patch, typeof(DoctrineUtils), "GetLawAcceptanceByParty", "PartyApproval");
        AddHook(patch, typeof(DoctrineUtils), "GetLawAcceptanceByVotingResults", "ParliamentApproval");
        AddHook(patch, typeof(DoctrineUtils), "GetLawAcceptanceByReferendum", "ReferendumApproval");
        AddHook(patch, ControllerType, "TryConfirmEconomyModelSwitch", "WrapConfirmation", true);
        ColdWarLawBribeButton.Install(patch);
    }

    private static void AddHook(Harmony patch, Type owner, string original, string hook, bool prefix = false)
    {
        var method = AccessTools.DeclaredMethod(owner, original);
        if (method == null) throw new MissingMethodException(owner.FullName, original);
        var handler = new HarmonyMethod(AccessTools.DeclaredMethod(typeof(ColdWarLawBribes), hook));
        if (prefix) patch.Patch(method, prefix: handler);
        else patch.Patch(method, postfix: handler);
    }

    internal static bool TryGetOffer(DoctrineSceneLocalController controller, out int fee, out bool canPay)
    {
        var offer = MakeOffer(controller);
        fee = offer == null ? 0 : offer.Fee;
        canPay = offer != null && CanPay(offer);
        return offer != null;
    }

    internal static void Request(DoctrineSceneLocalController controller)
    {
        if (request != null || approval != null) return;
        var offer = MakeOffer(controller);
        if (offer == null || !CanPay(offer)) return;

        // Use the original controller so economic-model changes retain their confirmation dialog.
        request = offer;
        try
        {
            if (offer.Doctrine.SupportsTransition) Transition.Invoke(controller, new object[] { true });
            else Enact.Invoke(controller, null);
        }
        finally
        {
            request = null;
        }
    }

    private static void WrapConfirmation(DoctrineSceneLocalController __instance, ref Action __0)
    {
        var offer = request;
        if (offer == null || offer.Controller != __instance || __0 == null) return;
        var enact = __0;
        __0 = () =>
        {
            if (enact == null) return;
            var confirmed = enact;
            enact = null;
            Execute(offer, confirmed);
        };
    }

    private static void Execute(Offer quoted, Action enact)
    {
        // The confirmation can be answered after the player or game state has changed.
        var actual = MakeOffer(quoted.Controller);
        if (!quoted.SameVote(actual) || actual.Fee > quoted.Fee || !CanPay(actual)) return;

        var state = actual.State;
        DoctrineTransitionState previousTransition;
        state.doctrineTransitions.TryGetValue(actual.Law, out previousTransition);
        state.Reserve -= actual.Fee;
        try
        {
            enact();
        }
        finally
        {
            if (!WasEnacted(actual, previousTransition))
                state.Reserve = (int)Math.Min(int.MaxValue, (long)state.Reserve + actual.Fee);
        }
    }

    private static Offer MakeOffer(DoctrineSceneLocalController controller)
    {
        var manager = GameStateManager.inst;
        if (controller == null || !controller.isActiveAndEnabled || manager == null || manager.GameState == null)
            return null;
        var state = manager.GameState;
        if (state.ignoreConditionsDoctrine) return null;
        var mode = DoctrineUtils.GetCurrentLawEnactmentType(state);
        if (mode != LawEnactmentType.Party && mode != LawEnactmentType.Parliament && mode != LawEnactmentType.Referendum)
            return null;
        if (mode != LawEnactmentType.Referendum)
        {
            var window = (UnityEngine.GameObject)WindowField.GetValue(controller);
            if (window == null || !window.activeInHierarchy) return null;
        }

        var doctrine = DoctrineField.GetValue(controller) as AbstractDoctrine;
        var target = SelectionField.GetValue(controller) as DoctrineState;
        if (doctrine == null || ReferenceEquals(target, null) || target.number < 0 ||
            !doctrine.Variants.ContainsKey(target.branch) || target.number >= doctrine.Variants[target.branch].Length ||
            doctrine.IsInTransition(state)) return null;
        DoctrineState current;
        if (!state.doctrines.TryGetValue(doctrine.DoctrineNumber, out current) ||
            ReferenceEquals(current, null) || SameTarget(current, target)) return null;

        var offer = new Offer(controller, state, manager.GameRules, doctrine, new DoctrineState(current), new DoctrineState(target), mode);
        double gap = VoteGap(offer);
        if (double.IsNaN(gap) || double.IsInfinity(gap) || gap < 0d) return null;
        offer.Fee = TreasuryPerPoint * ((int)Math.Floor(gap) + 1);

        // Only the vote is changed for this synchronous native conditions check.
        if (!WithApproval(offer, () => doctrine.CheckConditions(state, offer.Rules, offer.Target, false))) return null;
        offer.LawTreasuryCost = Math.Max(0, DoctrineUtils.GetLawAcceptancePrice(state, offer.Law, offer.Target, false).Item2);
        return offer;
    }

    private static double VoteGap(Offer offer)
    {
        var state = offer.State;
        double multiplier = state.activeModificators.ContainsKey(38) ? 0.85f : 1f;
        if (offer.Mode == LawEnactmentType.Referendum)
        {
            if (DoctrineUtils.GetLawAcceptanceByReferendum(state)) return -1d;
            return (multiplier < 1d ? 42.5d : 50d) - Math.Max(0d, DoctrineUtils.GetForPercentFromReferendum(state));
        }

        double yes = 0d;
        double no = 0d;
        if (offer.Mode == LawEnactmentType.Party)
        {
            var result = DoctrineUtils.GetLawAcceptanceByParty(offer.Rules, state, offer.Law, offer.Target);
            if (result.Item1) return -1d;
            yes = result.Item2;
            no = result.Item3;
        }
        else
        {
            if (DoctrineUtils.GetLawAcceptanceByVotingResults(offer.Rules, state, offer.Law, offer.Target)) return -1d;
            if (DoctrineUtils.IsOneParty(state))
            {
                var votes = DoctrineUtils.GetVotingResults(offer.Rules, state, offer.Law, offer.Target);
                var seats = new Dictionary<Factions, int>();
                state.GetDisplayableParliamentState(seats);
                foreach (var faction in votes)
                {
                    int count;
                    if (!seats.TryGetValue(faction.Key, out count)) continue;
                    if (faction.Value) yes += count;
                    else no += count;
                }
            }
            else
            {
                foreach (var party in DoctrineUtils.GetPartyVotingResults(offer.Rules, state, offer.Law, offer.Target))
                {
                    if (party.Item3) yes += party.Item2;
                    else no += party.Item2;
                }
            }
        }

        return yes + no <= 0d ? -1d : Math.Max(0d, 100d * (multiplier / (1d + multiplier) - yes / (yes + no)));
    }

    private static bool CanPay(Offer offer)
    {
        return (long)offer.State.Reserve >= (long)offer.Fee + offer.LawTreasuryCost;
    }

    private static bool WasEnacted(Offer offer, DoctrineTransitionState previousTransition)
    {
        if (!offer.Doctrine.SupportsTransition)
        {
            DoctrineState active;
            return offer.State.doctrines.TryGetValue(offer.Law, out active) && SameTarget(active, offer.Target);
        }
        DoctrineTransitionState transition;
        return offer.State.doctrineTransitions.TryGetValue(offer.Law, out transition) &&
            transition != null && !ReferenceEquals(previousTransition, transition) && SameTarget(transition.newState, offer.Target);
    }

    private static bool SameTarget(DoctrineState left, DoctrineState right)
    {
        return !ReferenceEquals(left, null) && !ReferenceEquals(right, null) &&
            left.branch == right.branch && left.number == right.number;
    }

    private static bool WithApproval(Offer offer, Func<bool> evaluate)
    {
        var previous = approval;
        approval = offer;
        try { return evaluate(); }
        finally { approval = previous; }
    }

    private static bool Matches(LawEnactmentType mode, GameState state, DoctrineType law, DoctrineState target)
    {
        return approval != null && approval.Mode == mode && ReferenceEquals(approval.State, state) &&
            approval.Law == law && SameTarget(approval.Target, target);
    }

    private static void PartyApproval(GameState __1, DoctrineType __2, DoctrineState __3,
        ref ValueTuple<bool, float, float, int, int, List<Characters>, List<Characters>> __result)
    {
        if (Matches(LawEnactmentType.Party, __1, __2, __3)) __result.Item1 = true;
    }

    private static void ParliamentApproval(GameState __1, DoctrineType __2, DoctrineState __3, ref bool __result)
    {
        if (Matches(LawEnactmentType.Parliament, __1, __2, __3)) __result = true;
    }

    private static void ReferendumApproval(GameState __0, ref bool __result)
    {
        if (approval != null && approval.Mode == LawEnactmentType.Referendum && ReferenceEquals(approval.State, __0))
            __result = true;
    }

    private sealed class Offer
    {
        internal readonly DoctrineSceneLocalController Controller;
        internal readonly GameState State;
        internal readonly GameRules Rules;
        internal readonly DateTime Date;
        internal readonly AbstractDoctrine Doctrine;
        internal readonly DoctrineType Law;
        internal readonly DoctrineState Current;
        internal readonly DoctrineState Target;
        internal readonly LawEnactmentType Mode;
        internal int Fee;
        internal int LawTreasuryCost;

        internal Offer(DoctrineSceneLocalController controller, GameState state, GameRules rules,
            AbstractDoctrine doctrine, DoctrineState current, DoctrineState target, LawEnactmentType mode)
        {
            Controller = controller;
            State = state;
            Rules = rules;
            Date = state.date;
            Doctrine = doctrine;
            Law = doctrine.DoctrineNumber;
            Current = current;
            Target = target;
            Mode = mode;
        }

        internal bool SameVote(Offer other)
        {
            return other != null && Controller == other.Controller && ReferenceEquals(State, other.State) && Date == other.Date &&
                Law == other.Law && SameTarget(Current, other.Current) && SameTarget(Target, other.Target) && Mode == other.Mode;
        }
    }
}
