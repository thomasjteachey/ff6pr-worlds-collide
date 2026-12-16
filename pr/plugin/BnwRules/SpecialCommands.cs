using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Last.Battle;
using Last.Battle.Function;
using Last.Data.Master;
using Last.Data.User;
using Last.Defaine;
using UnityEngine;
using PrKit.Ff6;
using Hooks = PrKit.Hooks;

namespace BraveNewWorld.PR
{
    // BNW's limits on Gau's, Gogo's and the X-Magic users' commands (c2.asm), config [Battle]
    // CommandLimits:
    //  * Leap (PR command 24, ability 16, type 615 "Dive"): only in a leapable fight (C2/542A
    //    ChkMenu_Leap: the formation's own Veldt flag, $F5900 + 4f byte 3 bit 1 clear, wherever it
    //    is fought: readme "Leap Anywhere") and not once Gau knows every rage of the fight (C2/6535
    //    LeapDis, Bropedio). The PR's battle menu asks CommandAvailableData.IsAvailable (it greys out
    //    Morph that way); Leap answers no unless the fight's party is on the loaded Veldt table
    //    (port_veldt.py lists every PR party of each of the mod's Veldt formations) and one of its
    //    rages is still unknown. Gau alone keeps Leap on the menu: BNW's Leap then misses with
    //    "Cannot Leap" (C23B71), as the PR's own Dive does ("Can't leap!", MSG_SYSTEM_006).
    //  * Mimic (BattleImpersonationFunctionFF6, decompiled tools/decomp/leap_mimic): BNW wipes
    //    Mimic's memory after each Mimic (C2/0224 ResetMimic), so Gogo can't mimic his own Mimic
    //    (chains with Palidor). The PR walks its act log back to the last act it may copy; when
    //    that act is itself a copy (BattleActData.isCopiedAct), Gogo fights instead, the game's
    //    own fallback (CreateFightActData) for nothing to copy.
    //  * X-Magic: one counterattack per monster per X-Magic (C20084 MayReset keeps the "reaction
    //    script ran" flags between the two spells). The PR gives each spell (ContinuousMagicFirst /
    //    Second acts) its own counters (CounterModule.SetCounter per target, per act; the kit's Counters): a unit that
    //    counters the first spell doesn't counter the second.
    //  * Scan draws no counterattack (BNW readme "Scan Improvements", Seibaby): a counter policy refuses
    //    an act whose ability is Scan.
    static class SpecialCommands
    {
        internal static bool Enabled = true;
        const int LeapCommandId = 24;    // MSG_CMD_NAME_18 "Leap"
        const int ScanAbility = 64;      // Scan (CommandRules: its free turn)

        public static void Apply(Harmony h)
        {
            if (!Enabled) return;
            PrKit.Ff6.SnesCommandAvailability.Register(h, ChooseAvailability);
            LeapRules.Apply(h);
            // BNW's Leap Anywhere: the menu turns Leap down off the Veldt; kit LeapMenu lifts that in a fight of a Veldt formation
            PrKit.Ff6.LeapMenu.Allow = _ =>
            {
                if (!BnwGate.Active) return false;   // a host mod's game without BNW's rules
                var battle = BattlePlugManager.Instance();
                int party = battle == null ? 0 : FightPartyId(battle);
                return party > 0 && Leapable(party);
            };
            PrKit.Ff6.LeapMenu.Apply(h);
            Hooks.Patch(h, typeof(BattleImpersonationFunctionFF6), "CreateActDataFromOtherData", typeof(SpecialCommands),
                prefix: nameof(Copy_Prefix));
            if (!Counters.RegisterEligibility(h, "bnw scan and x-magic", ScanAndXMagic) || !Counters.ObserveFiled(h, XMagicFiled))
                Plugin.L.LogWarning("[commands] Scan and X-Magic counter limits are off: the shared counter hooks are missing");
            var create = AccessTools.Method(typeof(InstantiateManager), "Create");
            if (create != null) h.Patch(create, postfix: new HarmonyMethod(typeof(SpecialCommands), nameof(Create_Postfix)));
            PrKit.Harness.Register("leapcheck", a => LeapCheck(a), "leapcheck [teach|forget] [rage ids]: in battle, the game's own command check for " +
                "Gau's Leap (BNW's limits on); teach / forget: Gau learns / un-learns this fight's BNW rages (or just the ids given) first (memory only)");
        }

        static string LeapCheck(string[] a)
        {
            var battle = BattlePlugManager.Instance();
            if (battle == null || !battle.IsBattle()) return "error: not in a battle";
            var gau = battle.GetPlayerUnits().FirstOrDefault(u => u?.ownedCharacterData?.characterStatusId == GauRages.Gau)?.ownedCharacterData;
            var p = FightParty(battle);
            if (gau == null || p == null) return "error: no Gau or no monster party";
            var only = a.Select(x => int.TryParse(x, out int n) ? n : 0).Where(n => n > 0).ToList();   // rage ids: just these
            var rages = FightRages(p).Where(id => GauRages.Bnw.Contains(id) && (only.Count == 0 || only.Contains(id))).ToList();
            string did = $"fight rages [{string.Join(" ", FightRages(p))}]; ";
            if (a.Contains("teach")) { foreach (int id in rages) PrKit.Ff6.StartSkills.Teach(gau, id); did += $"taught [{string.Join(" ", rages)}]; "; }
            if (a.Contains("forget")) { var f = PrKit.Ff6.StartSkills.Forget(gau, rages.Contains); did += $"forgot [{string.Join(" ", f)}]; "; }
            return "leapcheck: " + did + (BattleCheck() ?? "no check yet");
        }

        // --- Leap ----------------------------------------------------------------------------

        // The fight's monster party. BattlePlugManager.MonsterParty is unset in some battles (harness and event
        // battles, 2026-11-28: "party unknown" in a harness encount 2009), so the party InstantiateManager.Create made
        // the battle from stands in (as in the kit's SnesAiHost).
        static int createdParty;
        public static void Create_Postfix(int __0)
        {
            if (!BnwGate.Active) return;
            createdParty = __0;
        }

        // the battle's own party first (kit SnesRages.CurrentParty): MonsterParty is unset in random encounters, and
        // createdParty kept an earlier battle's party there (Deck 2026-12-09: Onion Kids 4091, then Templar + 2 Flans
        // 4694 read as 4091, so Leap was off with the Templar rage unknown)
        internal static int FightPartyId(BattlePlugManager battle) =>
            PrKit.Ff6.SnesRages.CurrentParty()?.Id ?? createdParty;

        static MonsterParty FightParty(BattlePlugManager battle)
        {
            var p = PrKit.Ff6.SnesRages.CurrentParty();
            if (p != null) return p;
            return createdParty > 0 ? MasterManager.Instance?.GetData<MonsterParty>(createdParty) : null;
        }

        static List<int> FightRages(MonsterParty p) =>
            PrKit.Ff6.SnesRagesRules.Rages(PrKit.Ff6.SnesRages.PartyMonsters(p));

        internal static int TeachFightRages(BattlePlugManager battle, OwnedCharacterData character)
        {
            var party = FightParty(battle);
            if (party == null || character == null) return 0;
            return FightRages(party).Count(id => GauRages.Bnw.Contains(id) && PrKit.Ff6.StartSkills.TeachNew(character, id));
        }

        static readonly HashSet<int> leapParties = new HashSet<int>();
        static object leapTable;

        // the parties of the Veldt's formations, from the table the game loaded
        static bool Leapable(int partyId)
        {
            var table = global::Misc.MiscAssetDescAccessor.Desc?.beast_field_encount_table;
            if (table == null) return true;   // no table: leave Leap to the game
            if (!ReferenceEquals(table, leapTable))
            {
                leapParties.Clear();
                foreach (var g in table)
                {
                    if (g?.party_table == null) continue;
                    foreach (var e in g.party_table)
                    {
                        if (e == null) continue;
                        leapParties.Add(e.monster_party_id);
                        leapParties.Add(e.encount_target_party_id);
                        if (e.encount_target_other_ids != null)
                            foreach (var id in e.encount_target_other_ids) leapParties.Add(id);
                    }
                }
                leapTable = table;
            }
            return leapParties.Contains(partyId);
        }

        // BNW's LeapDis (c2.asm C2/6535, Bropedio): Leap is off when every monster of the formation is in the rage list
        // ($1D2C). A monster with no BNW rage has nothing to teach, so it counts as learned (on the SNES one Leap would
        // set its bit; the port un-learns rages outside BNW's 64, GauRages.Sync).
        internal static bool AllRagesKnown(BattlePlugManager battle, OwnedCharacterData c)
        {
            var p = FightParty(battle);
            if (p == null || c == null) return false;
            return RagesKnown(FightRages(p), GauRages.Bnw.Contains, id => PrKit.Ff6.StartSkills.Knows(c, id));
        }

        // the rule itself: no rage left to learn among the fight's rages
        internal static bool RagesKnown(IEnumerable<int> rages, Func<int, bool> isRage, Func<int, bool> knows) =>
            rages.All(id => !isRage(id) || knows(id));

        static readonly ConditionType[] Gone =
        {
            ConditionType.UnableFight, ConditionType.Mineralization, ConditionType.Zombie, ConditionType.Dive,
            ConditionType.Escape, ConditionType.Hide, ConditionType.Withdraw, ConditionType.Withdrawal,
        };

        // party members present and alive (SNES $3A76)
        internal static int Standing(BattlePlugManager battle)
        {
            int n = 0;
            foreach (var u in battle.GetPlayerUnits())
            {
                var info = u?.BattleUnitDataInfo;
                if (info?.Parameter == null || info.Parameter.CurrentHP <= 0) continue;
                var conditions = info.GetConfirmedConditionType();
                bool gone = false;
                if (conditions != null)
                    foreach (var c in Gone)
                        if (conditions.Contains(c)) { gone = true; break; }
                if (!gone) n++;
            }
            return n;
        }

        static bool? ChooseAvailability(PrKit.Ff6.CommandUse check)
        {
            if (!BnwGate.Active) return null;
            var command = check.Command;
            var targetData = check.Character;
            if (!Enabled || !check.NativeAvailable || command == null || command.Id != LeapCommandId) return null;
            try
            {
                var battle = BattlePlugManager.Instance();
                if (battle == null || !battle.IsBattle()) return null;
                int party = FightPartyId(battle);
                string why = party > 0 && !Leapable(party) ? $"party {party} is no Veldt formation"
                    : AllRagesKnown(battle, targetData) ? $"{targetData?.Name} knows every rage in party {party}" : null;
                if (why == null) return null;
                Hooks.NoteOnce("leap-" + (why.StartsWith("party") ? "formation" : "known") + "-" + party,
                    () => $"[commands] Leap off for {targetData?.Name}: {why} (BNW)");
                return false;
            }
            catch (Exception e) { Hooks.WarnOnce("SpecialCommands.Leap", e); }
            return null;
        }

        // --- Mimic ---------------------------------------------------------------------------

        public static bool Copy_Prefix(BattleUnitData attackUnitData, BattleActData targetActData, ref BattleActData __result)
        {
            if (!BnwGate.Active) return true;
            if (!Enabled || targetActData == null || !targetActData.isCopiedAct) return true;
            try
            {
                __result = BattleImpersonationFunctionFF6.CreateFightActData(attackUnitData);
                Hooks.NoteOnce("mimic-copy", () => "[commands] Mimic: the last act was a Mimic's own: Gogo fights (BNW)");
                return false;
            }
            catch (Exception e) { Hooks.WarnOnce("SpecialCommands.Mimic", e); return true; }
        }

        // --- X-Magic -------------------------------------------------------------------------

        sealed class XMagic { public IntPtr FirstAct; public float At; public readonly HashSet<IntPtr> Countered = new HashSet<IntPtr>(); }
        static readonly Dictionary<IntPtr, XMagic> xmagic = new Dictionary<IntPtr, XMagic>();   // by caster

        // the kit's counter eligibility (CounterModule.SetCounter, after the game's IsCounter)
        static bool? ScanAndXMagic(CounterCheck check)
        {
            if (!BnwGate.Active) return null;
            var act = check.Act;
            var caster = act?.AttackUnitData;
            if (!Enabled || caster == null || check.Unit == null) return null;
            // BNW: Scan can't draw a counterattack (Seibaby's fix, readme "Scan Improvements")
            var abilities = act.abilityList;
            if (abilities != null && abilities.Count > 0 && abilities[0]?.Id == ScanAbility)
            {
                Hooks.NoteOnce("scan-counter", () => "[commands] Scan: no counterattack (BNW)");
                return false;
            }
            var type = act.UseActAbilityType;
            if (type == BattleActData.ActAbilityType.ContinuousMagicFirst)
            {
                if (!xmagic.TryGetValue(caster.Pointer, out var x) || x.FirstAct != act.Pointer)
                    xmagic[caster.Pointer] = new XMagic { FirstAct = act.Pointer, At = Time.unscaledTime };
                return null;
            }
            if (type == BattleActData.ActAbilityType.ContinuousMagicSecond
                && xmagic.TryGetValue(caster.Pointer, out var first) && Time.unscaledTime - first.At < 60f
                && first.Countered.Contains(check.Unit.Pointer))
            {
                Hooks.NoteOnce("xmagic-counter", () => "[commands] X-Magic: a unit that countered the first spell doesn't counter the second (BNW)");
                return false;
            }
            return null;
        }

        // a counter queued against an X-Magic's first spell
        static void XMagicFiled(BattleUnitData unit, BattleActData act)
        {
            if (!BnwGate.Active) return;
            var caster = act?.AttackUnitData;
            if (caster == null || unit == null) return;
            if (xmagic.TryGetValue(caster.Pointer, out var x) && x.FirstAct == act.Pointer)
                x.Countered.Add(unit.Pointer);
        }


        // In a battle (once): the game's own command check for Leap, with these limits on (null
        // until a battle runs).
        internal static string BattleCheck()
        {
            if (!Enabled) return "[commands] Leap check: off";
            var battle = BattlePlugManager.Instance();
            if (battle == null || !battle.IsBattle()) return null;
            var units = battle.GetPlayerUnits();
            if (units == null || units.Count == 0) return null;
            var c = (units.FirstOrDefault(u => u?.ownedCharacterData?.characterStatusId == GauRages.Gau) ?? units[0])
                ?.TryCast<BattlePlayerData>()?.ownedCharacterData;
            var data = Serial.ProviderManager.Instance?.CommandAvailableProvider?.serialData
                ?.TryCast<Serial.FF6.Management.CommandAvailableData>();
            var leap = MasterManager.Instance?.GetData<Command>(LeapCommandId);
            if (c == null || data == null || leap == null) return null;
            int party = FightPartyId(battle);
            bool ok = data.IsAvailable(c, leap, null, null);
            // the battle menu's own answer (CommandUtility.IsAvailable: the place's rule as well, kit LeapMenu)
            var members = new Il2CppSystem.Collections.Generic.List<OwnedCharacterData>();
            foreach (var u in units) { var o = u?.TryCast<BattlePlayerData>()?.ownedCharacterData; if (o != null) members.Add(o); }
            bool menu = global::Last.Systems.CommandUtility.IsAvailable(c, leap,
                members.Cast<Il2CppSystem.Collections.Generic.IEnumerable<OwnedCharacterData>>(),
                new Il2CppSystem.Collections.Generic.List<OwnedItemData>().Cast<Il2CppSystem.Collections.Generic.IEnumerable<OwnedItemData>>());
            int own = battle.InstantiateManager?.battleEnemyInstanceData?.monsterParty?.Id ?? -1;
            return $"[commands] Leap check in battle: party {(party > 0 ? party.ToString() : "unknown")} {(party <= 0 ? "(no formation rule)" : Leapable(party) ? "is a Veldt party" : "isn't a Veldt party")}, " +
                   $"{(AllRagesKnown(battle, c) ? "all its rages known" : "a rage to learn")}, {Standing(battle)} standing -> Leap {(ok ? "on" : "off")}, menu {(menu ? "on" : "off")} " +
                   $"(battle party {own}, MonsterParty {battle.MonsterParty?.Id ?? -1}, created {createdParty}); kit {PrKit.Ff6.LeapMenu.LastCheck}";
        }

        // Startup check: the PR's Mimic exclusions (they come from static data, unseen in the
        // decompile) and the Veldt table's party count.
        internal static string Check()
        {
            if (!Enabled) return "[commands] limits: off";
            var cmds = BattleImpersonationFunctionFF6.ExcludeCommandIds;
            var abilities = BattleImpersonationFunctionFF6.ExcludeAbilityIds;
            if (cmds == null || abilities == null) return null;
            Leapable(0);
            return $"[commands] limits on: Leap in {leapParties.Count} Veldt parties; Mimic skips commands [{string.Join(",", cmds)}], " +
                   $"abilities [{string.Join(",", abilities)}]";
        }
    }
}
