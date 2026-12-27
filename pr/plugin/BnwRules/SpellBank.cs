using System;
using System.Collections.Generic;
using System.Linq;
using BraveNewWorld.Rules;
using Last.Data.Master;
using PrKit.Ff6;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Last.Data.User;
using Last.Defaine.Audio;
using Last.Management;
using Serial.FF6.UI;
using UnityEngine;
using UnityEngine.UI;
using DetailsController = Serial.FF6.UI.KeyInput.MagicStoneDetailsController;
using DetailsView = Serial.FF6.UI.KeyInput.MagicStoneDetailsView;
using Row = Serial.FF6.UI.KeyInput.MagicStoneDetailsContentController;
using Object = UnityEngine.Object;
using Hooks = PrKit.Hooks;

namespace BraveNewWorld.PR
{
    // BNW's SP bank on the esper details screen (c3.asm Pressed_A / Blue_Bank_Txt / MPCost):
    //  * spell rows as BNW's: name, MP cost, SP cost (blank once learned), under "Learn";
    //    no progress or rate (BNW learns nothing in battle; the port sets those rates to 0);
    //  * "SP 20/30" in the footer beside the esper bonuses;
    //  * Confirm on a spell row pays the full cost from the bank and teaches it at once
    //    (cha-ching), or buzzes.
    // EsperMenu owns the cursor; this class does the spell rows' text and the learning.
    static class SpellBank
    {
        const int Mastered = 100;  // OwnedAbility.SkillLevel of a learned spell (100%)
        static BnwData D => EsperHooks.D;

        struct Ctx
        {
            public OwnedCharacterData Target;
            public Esper Esper;
            public int Sid;
            public bool Banks => Target != null && EsperRules.BanksSp(D, Sid);
        }

        static Ctx Of(DetailsController c)
        {
            var target = c?.targetCharacter;
            var stone = c?.targetmagicStone;
            return new Ctx
            {
                Target = target,
                Sid = target?.characterStatusId ?? 0,
                Esper = stone != null && stone.IsOwned ? D.EsperByContent(stone.ContentId) : null,
            };
        }

        // Spell rows take Confirm (learn) only for characters with an SP bank and a BNW esper.
        internal static bool Active(DetailsController c)
        {
            var x = Of(c);
            return x.Banks && x.Esper != null && x.Esper.Spells.Length > 0;
        }

        static int AbilityIdOf(Row row) => row?.AbilityData?.OwnedAbility?.Ability?.Id ?? -1;

        static OwnedAbility Owned(OwnedCharacterData target, int abilityId)
        {
            var list = target?.OwnedAbilityList;
            if (list == null) return null;
            foreach (var a in list)
                if (a?.Ability != null && a.Ability.Id == abilityId) return a;
            return null;
        }

        // known in the character's list, its menu's copy (StartSkills: AbilityDictionary) or the row shown
        static bool Known(OwnedCharacterData target, Row row)
        {
            var shown = row?.AbilityData?.OwnedAbility;
            int id = AbilityIdOf(row);
            var real = Real(target);
            return StartSkills.Shown(target, id) || (Owned(target, id)?.SkillLevel ?? 0) >= Mastered || (shown?.SkillLevel ?? 0) >= Mastered ||
                   (real != null && StartSkills.Shown(real, id));
        }

        // The saved character behind a menu's: the menus work on clones (UserDataManager.GetOwnedCharactersClone;
        // the esper screen's targetCharacter is one), and the game's own writes go to UserDataManager's character by
        // id (OwnedCharacterClient.AddAbility, SetMagicStone). null if not found.
        internal static OwnedCharacterData Real(OwnedCharacterData c)
        {
            var list = UserDataManager.Instance()?.OwnedCharacterList;
            if (c == null || list == null) return null;
            foreach (var x in list) if (x != null && x.Id == c.Id) return x;
            return null;
        }

        static Row RowAt(DetailsController c, int index)
        {
            var rows = EsperMenu.Rows(c?.view);
            return index >= 0 && index < rows.Count ? rows[index] : null;
        }

        // --- learning -------------------------------------------------------------------

        internal static void Learn(DetailsController c, int index)
        {
            var x = Of(c);
            var row = RowAt(c, index);
            if (row == null || x.Target == null) return;
            int abilityId = AbilityIdOf(row);
            var spell = x.Esper?.SpellByAbility(abilityId);
            var p = EsperStore.Get(x.Sid);
            var result = EsperRules.TryLearn(D, ref p, x.Sid, x.Esper, abilityId, Known(x.Target, row), out int cost);
            if (result == EsperRules.LearnResult.Learned && !EsperStore.Available) result = EsperRules.LearnResult.NoSpBank;
            if (result != EsperRules.LearnResult.Learned)
            {
                EsperMenu.Sound(SystemSeDefine.BeepId);
                Plugin.L.LogInfo($"[spell bank] {x.Target.Name} can't learn {spell?.Name ?? abilityId.ToString()} ({cost} SP, " +
                                 $"bank {EsperStore.Get(x.Sid).SpBank}): {result}");
                return;
            }
            var owned = Teach(x.Target, abilityId);
            if (owned == null)
            {
                EsperMenu.Sound(SystemSeDefine.BeepId);
                Plugin.L.LogWarning($"[spell bank] couldn't add ability {abilityId} to {x.Target.Name}; no SP taken");
                return;
            }
            EsperStore.Put(x.Sid, p);
            EsperMenu.Sound(SystemSeDefine.ShopAccounting);
            Plugin.L.LogInfo($"[spell bank] {x.Target.Name} learned {spell?.Name} for {cost} SP: SP {EsperRules.SpBankText(D, p)} " +
                             $"(skill level now {Owned(x.Target, abilityId)?.SkillLevel}; saved character: " +
                             $"{StartSkills.Level(Real(x.Target), abilityId)}, Magic {HasMagic(Real(x.Target))})");
            try { row.SetData(x.Target, new MagicStoneAbilityData(owned, row.AbilityData?.AcquisitionValue ?? 0)); }
            catch (Exception e) { Hooks.WarnOnce("SpellBank.Refresh", e); }
            Decorate(c);
        }

        // The character learns the spell at 100% in both of the PR's copies, and can cast it. A character's abilities
        // are held twice: OwnedAbilityList, and AbilityDictionary (command -> its abilities), which the Magic menu
        // reads and the save keeps. Writing the list alone (AddAbility, as before 2026-11-29) left the menu's copy
        // without the spell, so the esper screen offered it again and the Magic menu didn't list it. And the PR gives
        // a character the Magic command on a first magicite equip (MagicStoneDetailsController.EquipMagicStone); BNW
        // banks SP for characters who never equip one, so a spell bought with SP left them with no Magic command
        // ("Cannot use magic.", the user's Deck: Locke's Cure from Kirin, bought three times).
        // 0.26.37 still taught only the screen's character, which is a clone (Real): the spell showed as learned
        // until the screen rebuilt its clone, and the saved character never had it (the user's Deck again, 11-29).
        // So the saved character learns it (and gets Magic); the screen's clone too, for the rows. Returns the
        // screen's entry.
        internal static OwnedAbility Teach(OwnedCharacterData target, int abilityId)
        {
            try
            {
                var real = Real(target) ?? target;
                bool clone = real.Pointer != target.Pointer;
                var owned = TeachOne(real, abilityId, true);
                if (owned == null) return null;
                if (!clone) return owned;
                Hooks.NoteOnce("spellbank-clone", () => $"[spell bank] the esper screen's {target.Name} is a menu copy: the saved character learns too");
                return TeachOne(target, abilityId, false) ?? owned;
            }
            catch (Exception e) { Hooks.WarnOnce("SpellBank.Teach", e); return null; }
        }

        static OwnedAbility TeachOne(OwnedCharacterData c, int abilityId, bool saved)
        {
            if (!StartSkills.Teach(c, abilityId)) return null;   // list + the menu's copy
            if (saved) GiveMagic(c);   // by id: the saved character
            FileInMagic(c, abilityId);
            var owned = Owned(c, abilityId);
            if (owned != null && owned.SkillLevel < Mastered) owned.SkillLevel = Mastered;
            return owned;
        }

        const int MagicCommand = 7, XMagicCommand = 31, MagicGroup = 1;   // command.ability_group_id of both

        static bool HasMagic(OwnedCharacterData c)
        {
            if (c?.CommandList == null) return false;
            foreach (var x in c.CommandList) if (x != null && (x.Id == MagicCommand || x.Id == XMagicCommand)) return true;
            return false;
        }

        // the Magic command, as EquipMagicStone gives it (WC's RestoreMagicCommands does the same); true if added
        static bool GiveMagic(OwnedCharacterData c)
        {
            if (c == null || HasMagic(c)) return false;
            var client = new OwnedCharacterClient();
            client.AddCommand(c.Id, MagicCommand);
            client.UpdateChangeCommandForAccessory(c.Id);
            bool ok = HasMagic(c);
            Plugin.L.LogInfo($"[spell bank] {c.Name}: Magic command {(ok ? "added" : "NOT added")} (a spell learned with SP, no magicite equipped yet)");
            return ok;
        }

        // the list's entry into the menu copy's Magic group when no group there has the spell (StartSkills.Teach
        // files a spell only beside another spell, so a first spell had no group to go to); a Magic group is made
        // for the Magic command when the dictionary has none
        static void FileInMagic(OwnedCharacterData c, int abilityId)
        {
            var dict = c?.AbilityDictionary;
            var owned = Owned(c, abilityId);
            if (dict == null || owned == null || owned.Ability.AbilityGroupId != MagicGroup ||
                StartSkills.Entries(c, false, true).Any(a => a.Ability.Id == abilityId)) return;
            Il2CppSystem.Collections.Generic.List<OwnedAbility> group = null;
            foreach (var kv in dict)
                if (kv.Key != null && kv.Key.AbilityGroupId == MagicGroup && kv.Value != null) { group = kv.Value; break; }
            string how = "its Magic group";
            if (group == null)
            {
                Command magic = null;
                if (c.CommandList != null)
                    foreach (var x in c.CommandList) if (x != null && (x.Id == MagicCommand || x.Id == XMagicCommand)) { magic = x; break; }
                if (magic == null) return;
                group = new Il2CppSystem.Collections.Generic.List<OwnedAbility>();
                dict[magic] = group;
                how = $"a new group for command {magic.Id}";
            }
            group.Add(owned);
            Plugin.L.LogInfo($"[spell bank] {c.Name}: ability {abilityId} filed in the Magic menu's list ({how})");
        }

        // Older saves (before 2026-11-29): a spell bought with SP known in one copy only, or known with no Magic
        // command. On the field every few seconds: such a spell is taught again (both copies, Magic). Gogo (13) and
        // Umaro (14) are left alone (their commands are their own).
        internal static string LastRepair = "";

        internal static void Repair()
        {
            try
            {
                if (global::PrKit.SaveRoster.Current == null) return;
                var notes = new List<string>();
                var taught = EquipmentTaught();
                foreach (var c in StartSkills.Owned().ToList())
                {
                    var dropped = DropStaleProgress(c, taught);
                    if (dropped.Count > 0) notes.Add($"{c.Name}: progress on [{string.Join(" ", dropped)}] cleared (nothing in BNW teaches them)");
                    if (c.characterStatusId >= 13) continue;
                    // magic only (ability group 1): ids 31-84 also hold abilities BNW made non-magic (StrayMagic)
                    var spells = StartSkills.Known(c, SnesNaturalMagic.First, SnesNaturalMagic.Last)
                        .Where(id => StartSkills.Entries(c, id).Any(a => a.Ability.AbilityGroupId == MagicGroup)).ToList();
                    if (spells.Count == 0) continue;
                    var mend = spells.Where(id => !StartSkills.Knows(c, id) || !StartSkills.Entries(c, false, true).Any(a => a.Ability.Id == id)).ToList();
                    bool noMagic = !HasMagic(c);
                    if (mend.Count == 0 && !noMagic) continue;
                    if (c.AbilityDictionary == null && !noMagic) continue;   // a join this session: the game builds it
                    foreach (var id in mend) Teach(c, id);
                    if (noMagic) { GiveMagic(c); foreach (var id in spells) FileInMagic(c, id); }
                    notes.Add($"{c.Name}: spells [{string.Join(" ", mend)}] mended{(noMagic ? ", Magic command given" : "")}");
                }
                if (notes.Count == 0) return;
                LastRepair = string.Join("; ", notes);
                Plugin.L.LogInfo("[spell bank] older save: " + LastRepair);
            }
            catch (Exception e) { Hooks.WarnOnce("SpellBank.Repair", e); }
        }

        // BNW learns no spell in battle except from equipment rows that still teach (learning.csv type 4, a rate
        // above 0: Memento Ring's Rerise). Saves from before the kit read those rows (BNW 0.26.127 and older) could
        // pick up progress from the PR's stock equipment (Iceguard's Ice 2 ...), which BNW disables: that progress
        // could never finish and left a greyed spell in the Magic list. Such progress goes back to 0.
        const int EquipmentLearning = 4, AbilityContent = 4;   // learning.csv type_id; content.csv type_id of an ability

        static HashSet<int> EquipmentTaught()
        {
            var mm = MasterManager.Instance;
            var rows = mm?.GetList<Learning>();
            if (rows == null) return null;
            var taught = new HashSet<int>();
            foreach (var row in rows.Values)
            {
                if (row == null || row.TypeId != EquipmentLearning || row.Value2 <= 0) continue;
                var content = mm.GetData<Content>(row.ContentId);
                if (content != null && content.TypeId == AbilityContent) taught.Add(content.TypeValue);
            }
            return taught;
        }

        static List<int> DropStaleProgress(OwnedCharacterData c, HashSet<int> taught)
        {
            var dropped = new List<int>();
            if (taught == null) return dropped;
            foreach (var a in StartSkills.Entries(c).ToList())
            {
                if (a.SkillLevel <= 0 || a.SkillLevel >= Mastered || a.Ability.AbilityGroupId != MagicGroup || taught.Contains(a.Ability.Id)) continue;
                // a spell bought with SP is at 100 in some copy: Repair mends the other copy, leave it
                if (StartSkills.Entries(c, a.Ability.Id).Any(x => x.SkillLevel >= Mastered)) continue;
                a.SkillLevel = 0;
                if (!dropped.Contains(a.Ability.Id)) dropped.Add(a.Ability.Id);
            }
            return dropped;
        }

        // Harness `spells [status id] [learn <ability>]`: each character's commands and spells in both copies;
        // learn = the SP bank's Teach (no SP taken). Test runs never save.
        internal static string HarnessSpells(string[] a)
        {
            int only = a.Length > 0 && int.TryParse(a[0], out var s) ? s : 0;
            string did = "";
            if (only > 0 && a.Length >= 3 && a[1] == "learn" && int.TryParse(a[2], out var learn))
            {
                var who = StartSkills.Owned().FirstOrDefault(c => c.characterStatusId == only);
                var owned = who == null ? null : Teach(who, learn);
                did = $"learn {learn}: {(owned == null ? "FAILED" : "taught, level " + owned.SkillLevel)} | ";
            }
            // learnclone: as the esper screen does it, on a menu clone (UserDataManager.GetOwnedCharactersClone)
            if (only > 0 && a.Length >= 3 && a[1] == "learnclone" && int.TryParse(a[2], out var learnc))
            {
                OwnedCharacterData clone = null;
                var clones = UserDataManager.Instance()?.GetOwnedCharactersClone(false);
                if (clones != null) foreach (var c in clones) if (c != null && c.characterStatusId == only) clone = c;
                var owned = clone == null ? null : Teach(clone, learnc);
                var real = Real(clone);
                did = $"learnclone {learnc}: clone {(clone == null ? "none" : clone.Pointer != real?.Pointer ? "separate" : "same object")}, " +
                      $"{(owned == null ? "FAILED" : "clone level " + owned.SkillLevel)}, saved level {StartSkills.Level(real, learnc)} | ";
            }
            if (only > 0 && a.Length >= 2 && a[1] == "repair") { Repair(); did = $"repair: {(LastRepair.Length > 0 ? LastRepair : "nothing")} | "; }
            var parts = new List<string>();
            foreach (var c in StartSkills.Owned())
            {
                if (only > 0 && c.characterStatusId != only) continue;
                var cmds = new List<int>();
                if (c.CommandList != null) foreach (var x in c.CommandList) if (x != null) cmds.Add(x.Id);
                string Spells(bool list, bool menu) => string.Join(" ", StartSkills.Entries(c, list, menu)
                    .Where(x => SnesNaturalMagic.IsSpell(x.Ability.Id)).Select(x => $"{x.Ability.Id}:{x.SkillLevel}"));
                var groups = new List<string>();
                if (c.AbilityDictionary != null)
                    foreach (var kv in c.AbilityDictionary)
                        groups.Add($"{kv.Key?.Id}(g{kv.Key?.AbilityGroupId})x{kv.Value?.Count ?? 0}");
                parts.Add($"{c.Name} ({c.characterStatusId}): commands [{string.Join(" ", cmds)}] magic {HasMagic(c)}; " +
                          $"list [{Spells(true, false)}]; menu [{Spells(false, true)}]; groups [{string.Join(" ", groups)}]");
            }
            return did + string.Join(" | ", parts);
        }

        // --- text -------------------------------------------------------------------------

        // BNW's spell rows (c3.asm MPCost/SPCost, "skip drawing spell progress"):
        //   Bolt ★        2 MP      1 SP        (SP cost blank once learned; the star marks it)
        // under a "Learn" heading. The PR's number texts keep
        // the digits; the "MP"/"SP" units are small copies of a heading placed after them.
        // Cheap enough to run every few frames (the game rewrites row texts as it redraws).
        internal static Vector3? Decorate(DetailsController c)
        {
            if (!EsperHooks.Levels) return null;
            var v = c?.view;
            if (v == null) return null;
            var x = Of(c);
            var rows = EsperMenu.Rows(v);
            try
            {
                if (x.Esper == null) return ShowBank(v, null);
                Set(v.SkillLevelText, "");
                Set(v.AcquisitionRatetext, LearnHeader);
                foreach (var row in rows)
                {
                    var spell = x.Esper.SpellByAbility(AbilityIdOf(row));
                    var rv = row.view;
                    if (spell == null || rv == null) continue;
                    bool known = Known(x.Target, row);
                    Set(rv.ColonText, "");
                    Set(rv.PercentText, "");
                    Set(rv.MultiplicationText, "");
                    Set(rv.SkillLevelText, MpCost(row));
                    Set(rv.AcquisitionRateText, known ? "" : spell.Sp.ToString());
                    Unit(rv.SkillLevelText, v.AcquisitionRatetext, "MP");
                    Unit(rv.AcquisitionRateText, v.AcquisitionRatetext, known ? null : "SP");
                }
            }
            catch (Exception e) { Hooks.WarnOnce("SpellBank.Rows", e); }
            try { return ShowBank(v, rows.Count > 0 && x.Banks ? EsperRules.SpBankText(D, EsperStore.Get(x.Sid)) : null); }
            catch (Exception e) { Hooks.WarnOnce("SpellBank.Bank", e); return null; }
        }

        const string LearnHeader = "Learn";
        const string UnitName = "BnwUnit", BankName = "BnwSpBank";

        static string MpCost(Row row)
        {
            var ability = row?.AbilityData?.OwnedAbility?.Ability;
            return ability == null ? "" : ability.UseValue.ToString();
        }

        static void Set(Text t, string s)
        {
            if (t != null && t.text != s) t.text = s;
        }

        // A unit label ("MP", "SP") just after a number's visible end, styled like `style`;
        // a child of the number text so it moves with its row. null hides it.
        static void Unit(Text number, Text style, string text)
        {
            if (number == null || style == null) return;
            var found = number.transform.Find(UnitName);
            if (text == null || number.text.Length == 0)
            {
                if (found != null) found.gameObject.SetActive(false);
                return;
            }
            var t = found != null ? found.GetComponent<Text>() : Copy(style, number.transform, UnitName, TextAnchor.MiddleLeft);
            t.gameObject.SetActive(true);
            Set(t, text);
            var r = number.rectTransform.rect;
            float gap = Math.Max(4f, t.fontSize * 0.35f);
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(EndInRect(number) + gap, 0f);
            rt.sizeDelta = new Vector2(t.preferredWidth + 2f, r.height);
        }

        // Where a text's visible characters end, measured from its rect's left edge.
        static float EndInRect(Text t)
        {
            var r = t.rectTransform.rect;
            float w = t.preferredWidth;
            var a = t.alignment;
            return a == TextAnchor.UpperRight || a == TextAnchor.MiddleRight || a == TextAnchor.LowerRight ? r.width
                : a == TextAnchor.UpperCenter || a == TextAnchor.MiddleCenter || a == TextAnchor.LowerCenter ? (r.width + w) / 2
                : w;
        }

        // A plain copy of a game text (its font, color, outline and shadow), without children.
        static Text Copy(Text style, Transform parent, string name, TextAnchor align)
        {
            var go = Object.Instantiate(style.gameObject);
            go.name = name;
            go.transform.SetParent(parent, false);
            for (int i = go.transform.childCount - 1; i >= 0; i--) Object.Destroy(go.transform.GetChild(i).gameObject);
            var t = go.GetComponent<Text>();
            t.fontSize = EsperMenu.BaseSize(style);  // the bonus text may be shrunk to fit its row
            t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        // Put the balance on the EL/Equip row and return the right limit for the bonus text.
        static Vector3? ShowBank(DetailsView v, string bank)
        {
            var learn = v?.AcquisitionRatetext;
            if (learn == null) return null;
            var footer = v.LevelUpText;
            var arrow = v.rightArrowAnimator;
            var holder = learn.transform.Find(BankName);
            if (bank == null || footer == null || arrow == null)
            {
                if (holder != null) holder.gameObject.SetActive(false);
                return null;
            }
            Text label, value;
            if (holder == null)
            {
                var go = new GameObject(BankName);
                go.AddComponent<RectTransform>();
                go.transform.SetParent(learn.transform, false);
                label = Copy(learn, go.transform, "Label", TextAnchor.MiddleRight);
                value = Copy(v.ParameterValueText ?? learn, go.transform, "Value", TextAnchor.MiddleRight);
                holder = go.transform;
            }
            else
            {
                label = holder.Find("Label")?.GetComponent<Text>();
                value = holder.Find("Value")?.GetComponent<Text>();
                if (label == null || value == null) return null;
            }
            holder.gameObject.SetActive(true);
            Set(label, "SP");
            Set(value, bank);

            var footerRect = footer.rectTransform;
            var center = footerRect.TransformPoint(footerRect.rect.center);
            float valueScale = value.rectTransform.lossyScale.x;
            float fontWidth = value.fontSize * valueScale;
            float gap = 0.4f * fontWidth;
            float bob = fontWidth / Math.Max(1e-4f, Math.Abs(footerRect.lossyScale.x));   // one character, in the footer's units
            float underArrow = footerRect.TransformPoint(new Vector3(ArrowX(footerRect, arrow, bob), footerRect.rect.center.y, 0f)).x + fontWidth;
            float valueRight = Math.Min(underArrow, MenuRight(footerRect) - fontWidth);
            float labelRight = valueRight - value.preferredWidth * valueScale - gap;
            float labelLeft = labelRight - label.preferredWidth * label.rectTransform.lossyScale.x;
            float height = learn.rectTransform.rect.height;
            Place(label, labelRight, center.y, learn.transform.position.z, height);
            Place(value, valueRight, center.y, learn.transform.position.z, height);
            Hooks.NoteOnce("sp-bank-layout", () =>
                $"[spell bank] 'SP {bank}' in the footer at y {center.y:0.00}, x {labelLeft:0.00}..{valueRight:0.00}" +
                (valueRight < underArrow ? $" (held inside the panel; the arrow would put it at {underArrow:0.00})" : ""));
            return new Vector3(labelLeft - 2f * gap, center.y, center.z);
        }

        // The page arrow bobs (its Animator moves it every frame), and the balance followed it:
        // "SP 30/30" wobbled back and forth (the user's Deck, 2026-12-23). Take the arrow's x once
        // per footer, in the footer's own space, and keep it while the arrow only bobs (moves less than
        // `bob`). A bigger move is the arrow placed anew (Extra Options' classic styles move it after the
        // page opens; a once-only x left "SP 30/30" half off the panel): take that x.
        static readonly Dictionary<IntPtr, float> arrowRest = new Dictionary<IntPtr, float>();
        static float ArrowX(RectTransform footer, Animator arrow, float bob)
        {
            float now = footer.InverseTransformPoint(arrow.transform.position).x;
            if (!arrowRest.TryGetValue(footer.Pointer, out var x) || Math.Abs(now - x) > bob)
            {
                if (arrowRest.ContainsKey(footer.Pointer))
                    Hooks.NoteOnce("sp-bank-arrow-moved", () => $"[spell bank] page arrow placed anew: x {x:0.0} -> {now:0.0} (bob limit {bob:0.0})");
                arrowRest[footer.Pointer] = x = now;
            }
            return x;
        }

        // The right edge of the menu's frame: the outermost of the footer's parents narrower than the
        // canvas (menu_base). In the game's own style the page arrow sits on the panel's border, so a
        // balance hung under it was drawn past the panel (BNW main 1314f70..20e2279); held one
        // character inside this edge it lines up with the panel's content. Extra Options' classic
        // styles draw their own frame (wider than the game's rects) and put the arrow well inside it,
        // where this changes nothing. The nearer parents won't do: the footer row is resized to fit
        // around the balance, and the details panel's rect is narrower than the classic frame.
        static float MenuRight(RectTransform footer)
        {
            var c = new Il2CppStructArray<Vector3>(4);
            var canvas = footer.GetComponentInParent<Canvas>()?.rootCanvas;
            var canvasRect = canvas != null ? canvas.transform.TryCast<RectTransform>() : null;
            if (canvasRect == null) return float.PositiveInfinity;
            canvasRect.GetWorldCorners(c);
            float canvasWidth = c[2].x - c[0].x, right = float.PositiveInfinity;
            for (var t = footer.parent; t != null && t.Pointer != canvasRect.Pointer; t = t.parent)
            {
                var r = t.TryCast<RectTransform>();
                if (r == null) break;
                r.GetWorldCorners(c);
                if (c[2].x - c[0].x < canvasWidth - 0.01f) right = c[2].x;
            }
            return right;
        }

        static void Place(Text t, float right, float y, float z, float height)
        {
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.sizeDelta = new Vector2(t.preferredWidth + 2f, height);
            rt.position = new Vector3(right, y, z);
        }

    }
}
