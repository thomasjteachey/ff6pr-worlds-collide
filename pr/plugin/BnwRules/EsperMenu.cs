using System;
using System.Collections.Generic;
using System.Reflection;
using BraveNewWorld.Rules;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppSystem.Input;
using Last.Data.User;
using Last.Defaine.Audio;
using Last.Management;
using Serial.FF6.UI;
using UnityEngine;
using UnityEngine.UI;
using DetailsController = Serial.FF6.UI.KeyInput.MagicStoneDetailsController;
using DetailsView = Serial.FF6.UI.KeyInput.MagicStoneDetailsView;
using Row = Serial.FF6.UI.KeyInput.MagicStoneDetailsContentController;
using Device = Il2CppSystem.Input.KeyConfig.KeyValue.InputDeviceType;
using KeyHelpController = Last.UI.KeyInput.KeyHelpController;
using KeyIconController = Last.UI.KeyInput.KeyIconController;
using Object = UnityEngine.Object;
using Hooks = PrKit.Hooks;

namespace BraveNewWorld.PR
{
    // BNW's esper details screen (keyboard/gamepad UI), laid out as SNES BNW's: three kinds
    // of cursor stop, each with its own Confirm (c3.asm Pressed_A):
    //  * the esper's name, where the screen opens: equip/remove (the game's own Confirm);
    //  * a spell row: learn it now with banked SP (SpellBank), or buzz;
    //  * the bonus row under the spells ("Unspent EL: 2", gold while there are ELs to
    //    spend): spend one banked EL on this esper's bonus (shop "cha-ching"), or buzz.
    // Up/Down move between them. The description box shows the spell effect or the
    // equip/spend controls, depending on the stop.
    // Everything goes through the game's own keys, so it follows the player's bindings on
    // keyboard and gamepad; keys a stop takes are hidden from the screen's own handling
    // (its Confirm would otherwise equip the esper from any row).
    // Optional: config SpendKey names an extra game key that spends an EL from anywhere.
    static class EsperMenu
    {
        internal static string SpendKeyName = "";
        static Key spendKey;
        static bool spendKeyResolved;

        static int activeFrame = -10;
        static int waitFrames;

        enum Stop { Spells, Name, Bonus }
        static Stop stop = Stop.Spells;
        static int stopIndex, enterFrame;  // the game's cursor index while we hold the hand
        static int shownStone = -1, shownTarget = -1;

        static Color labelColor;
        static bool labelColorKnown;
        static string savedDescription, hintText, originalLabel, nameHint, nameSavedDescription;
        static GameObject anchor;
        // EL status in gold while there are ELs to spend (the label is normally the cyan
        // of the screen's headings)
        static readonly Color Gold = new Color(1f, 0.82f, 0.30f, 1f);

        static BnwData D => EsperHooks.D;

        public static void Apply(Harmony h)
        {
            var t = typeof(DetailsController);
            Hooks.Patch(h, t, "UpdateView", typeof(EsperMenu), postfix: nameof(UpdateView_Postfix));
            Hooks.Patch(h, t, "UpdateStoneDetailsView", typeof(EsperMenu), postfix: nameof(UpdateStoneDetailsView_Postfix));
            Hooks.Patch(h, t, "WaitInputUpdate", typeof(EsperMenu), prefix: nameof(Wait_Prefix), postfix: nameof(Wait_Postfix));
            PrKit.MenuKeys.Apply(h);  // our stops' keys, hidden from the screen
            Hooks.Patch(h, typeof(Serial.FF6.UI.KeyInput.AbilityWindowController), "SetMagicStoneDetailsKeyHelp",
                typeof(EsperMenu), postfix: nameof(KeyHelp_Postfix));
            Hooks.Patch(h, typeof(KeyHelpController), "UpdateView", typeof(EsperMenu), postfix: nameof(KeyBar_Postfix));
            // Battle Options shows its "Free EL Respec" row only beside a BNW with ELs
            AppDomain.CurrentDomain.SetData("pr.bnw.espers", EsperHooks.Levels);
            PrKit.Harness.Register("freerespec", HarnessFreeRespec, "freerespec [on|off]: Battle Options' Free EL Respec for this run " +
                "(memory only), and each party member's EL, unspent ELs and spent bonuses");
            PrKit.Harness.Register("esperdetails", HarnessDetails, "esperdetails [pick <esper>]: the esper details screen's " +
                "stop, game cursor and rows; pick: on the magicite list, move its cursor to that esper");
        }

        // --- harness: the details screen's state, and a shortcut to an esper on the list -----

        static string HarnessDetails(string[] a)
        {
            if (a.Length >= 2 && a[0] == "pick")
            {
                string want = string.Join(" ", a, 1, a.Length - 1);
                foreach (var l in Object.FindObjectsOfType<Serial.FF6.UI.KeyInput.MagicStoneListController>())
                {
                    if (l == null || !l.gameObject.activeInHierarchy || l.contentDataList == null) continue;
                    var list = l.contentDataList;
                    for (int i = 0; i < list.Count; i++)
                        if (list[i] != null && string.Equals(list[i].Name, want, StringComparison.OrdinalIgnoreCase))
                        {
                            l.SelectContent(i, Last.UI.CustomScrollView.WithinRangeType.Non);
                            return $"esperdetails: list for {EsperList.listTarget?.Name}: {want} at {i} of {list.Count}, cursor {l.selectCursor?.Index}";
                        }
                    return $"esperdetails: no {want} on {EsperList.listTarget?.Name}'s list ({list.Count})";
                }
                return "esperdetails: no magicite list open";
            }
            var c = lastDetails;
            if (c == null || c.WasCollected || !c.gameObject.activeInHierarchy) return "esperdetails: no details screen";
            var sb = new System.Text.StringBuilder();
            sb.Append($"esperdetails: {c.targetCharacter?.Name} / {c.targetmagicStone?.Name} ({c.targetmagicStone?.ContentId}); " +
                      $"stop {stop} (index {stopIndex}), game cursor {c.selectCursor?.Index}, rows {RowCount(c.view)}; contents:");
            var contents = c.view?.Contents;
            if (contents != null)
                for (int i = 0; i < contents.Count; i++)
                {
                    var r = contents[i];
                    if (r == null) { sb.Append($" [{i} null]"); continue; }
                    var ab = r.AbilityData?.OwnedAbility?.Ability;
                    sb.Append($" [{i} self {r.gameObject.activeSelf} hier {r.gameObject.activeInHierarchy} data {r.AbilityData != null} " +
                              $"ability {ab?.Id} y {r.CursorParent?.transform.position.y:0.00}]");
                }
            return sb.ToString();
        }

        // --- Battle Options' Free EL Respec -----------------------------------------------
        // On the EL row, Shortcut (normally: open the magicite list) arms a refund of every spent EL and
        // a second press does it (RespecRules.Respec, as Ultros's but one character and no gil). The
        // setting is Battle Options' (its Config row, prmod.battleoptions.cfg FreeElRespec); it tells us
        // through the AppDomain, the two mods share no code. A test run can set it here.

        static bool? freeRespecTest;
        static bool FreeRespec => freeRespecTest ??
            (AppDomain.CurrentDomain.GetData("pr.battleoptions.freerespec") is bool on && on);
        static int respecArmed = -1;   // the character_status id armed, or -1
        static string respecNote;      // the last refund's line, shown until the row is left

        static string HarnessFreeRespec(string[] a)
        {
            if (a.Length > 0 && (a[0] == "on" || a[0] == "off")) freeRespecTest = a[0] == "on";
            var parts = new List<string>();
            var party = UserDataManager.Instance()?.GetPartyMemberData();
            var owned = UserDataManager.Instance()?.OwnedCharacterList;
            if (party != null && owned != null)
                foreach (var m in party)
                    foreach (var c in owned)
                        if (m != null && c != null && c.Id == m.Id)
                        {
                            var p = EsperStore.Get(c.characterStatusId);
                            parts.Add($"{c.Name} EL {p.El} unspent {p.ElBank} spent {p.Spent} HP {c.Parameter?.CurrentHP}/{c.Parameter?.ConfirmedMaxHp()}");
                        }
            return $"freerespec: {(FreeRespec ? "on" : "off")}{(freeRespecTest.HasValue ? " (test)" : "")}; " + string.Join("; ", parts);
        }

        static void FreeRespecPress(DetailsController c)
        {
            var target = c.targetCharacter;
            if (target == null) return;
            int sid = target.characterStatusId;
            var before = EsperStore.Get(sid);
            int spent = RespecRules.SpentEls(before);
            if (!RespecRules.Respecs(sid) || spent <= 0)
            {
                respecArmed = -1;
                Sound(SystemSeDefine.BeepId);
                Plugin.L.LogInfo($"[esper menu] free respec: {target.Name} has no spent ELs");
                return;
            }
            if (respecArmed != sid)
            {
                respecArmed = sid;
                Sound(SystemSeDefine.ChoiceId);
                ShowHint(c);
                return;
            }
            respecArmed = -1;
            var after = RespecRules.Respec(before);
            if (!EsperStore.Put(sid, after)) { Sound(SystemSeDefine.BeepId); return; }
            // the bonuses are gone from the maximums: HP/MP above them come down (no free heal)
            foreach (var ch in new[] { target, SpellBank.Real(target) })
            {
                var p = ch?.Parameter;
                if (p == null) continue;
                p.CurrentHP = Math.Min(p.CurrentHP, p.ConfirmedMaxHp());
                p.CurrentMP = Math.Min(p.CurrentMP, p.ConfirmedMaxMp());
            }
            respecNote = RespecRules.FreeRespecDone(spent, after);
            Sound(SystemSeDefine.ShopAccounting);
            Plugin.L.LogInfo($"[esper menu] free respec: {target.Name} EL {after.El}, {before.Spent} undone, {after.ElBank} to spend");
            Decorate(c);
            if (stop == Stop.Bonus) ShowHint(c);
        }

        static string ShortcutLabel()
        {
            try
            {
                var il = InputListener.Instance;
                if (il != null && il.GetLastInputDeviceType() == Device.KeyBoard)
                {
                    var values = il.KeyConfig?.GetKeyValues(Key.Shortcut.Name);
                    if (values != null)
                        foreach (var v in values)
                            if (v != null && v.DeviceType == Device.KeyBoard) return v.KeyCode.ToString();
                }
            }
            catch (Exception e) { Hooks.WarnOnce("EsperMenu.ShortcutLabel", e); }
            return "Shortcut";
        }

        // --- the button bar: Confirm says what it does on each stop ------------------------

        const string EquipLabel = "MSG_SYSTEM_135", RemoveLabel = "MSG_SYSTEM_185";
        const string LearnLabel = "MSG_BNW_KEY_LEARN", SpendLabel = "MSG_BNW_KEY_SPEND_EL";
        // The bar's buttons hold conclusion keys (key name -> message id -> text), seen 2026-12-04: Equip is
        // MENU_COMMAND_EQUIPMENT, Remove MENU_EQUIPMENT_REMOVE, so the MSG_ ids above never matched and Confirm
        // never said Learn. Ours get conclusion keys of their own (RegisterKeys).
        const string EquipKey = "MENU_COMMAND_EQUIPMENT", RemoveKey = "MENU_EQUIPMENT_REMOVE";
        const string LearnKey = "MENU_BNW_KEY_LEARN", SpendElKey = "MENU_BNW_KEY_SPEND_EL";
        static KeyIconController confirmIcon;

        static bool RegisterKeys()
        {
            var conclusion = MessageManager.Instance?.messageConclusionDictionary;
            if (conclusion == null) return false;
            if (!conclusion.ContainsKey(LearnKey)) conclusion[LearnKey] = LearnLabel;
            if (!conclusion.ContainsKey(SpendElKey)) conclusion[SpendElKey] = SpendLabel;
            return true;
        }
        static string confirmOriginal;

        // The game rebuilt the bar (screen opened, esper equipped/removed): find its button again.
        public static void KeyHelp_Postfix() {
            if (!BnwGate.Active) return; confirmIcon = null; shownLabel = null; }
        static KeyIconController shownIcon;
        static string shownLabel;  // the label we drew on shownIcon, null while it shows the game's own
        static int relabels;

        // The bar redraws its page every 2 s (KeyHelpController.UpdateIcons, for bars with more than
        // one page; it runs for one page too), putting each button's own label back: Spend EL/Learn
        // flashed back to Remove until the next UpdateHelp (seen on the Deck 2026-12-04). Relabel at once.
        static DetailsController lastDetails;
        public static void KeyBar_Postfix()
        {
            if (!BnwGate.Active) return;
            try
            {
                if (!EsperHooks.Levels || Time.frameCount - activeFrame > 2 || lastDetails == null || lastDetails.WasCollected) return;
                shownLabel = null;  // the redraw put the game's own labels back
                UpdateHelp(lastDetails);
                var after = shownLabel ?? confirmOriginal;
                Hooks.NoteOnce("key-bar-redraw-" + stop, () => $"[esper menu] bar redrew on {stop}: Confirm reads {after}");
            }
            catch (Exception e) { Hooks.WarnOnce("EsperMenu.KeyBar", e); }
        }

        static KeyIconController ConfirmIcon()
        {
            if (confirmIcon != null && !confirmIcon.WasCollected && confirmIcon.gameObject.activeInHierarchy) return confirmIcon;
            confirmIcon = null;
            foreach (var bar in Object.FindObjectsOfType<KeyHelpController>())
            {
                if (bar == null || !bar.gameObject.activeInHierarchy || bar.contentList == null) continue;
                foreach (var icon in bar.contentList)
                {
                    var id = icon?.MessageId;
                    if (id != EquipLabel && id != RemoveLabel && id != EquipKey && id != RemoveKey
                        || !icon.gameObject.activeInHierarchy) continue;
                    confirmIcon = icon;
                    confirmOriginal = id;
                    return icon;
                }
            }
            return null;
        }

        static string BarDump()
        {
            var sb = new System.Text.StringBuilder("[esper menu] button bar: no Equip/Remove button found; bars:");
            foreach (var bar in Resources.FindObjectsOfTypeAll<KeyHelpController>())
            {
                if (bar == null) continue;
                sb.Append($" [{bar.gameObject.name} active {bar.gameObject.activeInHierarchy}:");
                if (bar.contentList != null)
                    foreach (var icon in bar.contentList)
                        sb.Append($" {icon?.MessageId}/{icon?.messageId2}{(icon != null && icon.gameObject.activeInHierarchy ? "" : " (hidden)")}");
                sb.Append(']');
            }
            return sb.ToString();
        }

        static void UpdateHelp(DetailsController c)
        {
            try
            {
                var icon = ConfirmIcon();
                if (icon == null) { Hooks.NoteOnce("key-help-none", BarDump); return; }
                bool keys = confirmOriginal != null && !confirmOriginal.StartsWith("MSG_", StringComparison.Ordinal) && RegisterKeys();
                string want = stop == Stop.Bonus ? (keys ? SpendElKey : SpendLabel)
                    : stop == Stop.Spells && SpellBank.Active(c) ? (keys ? LearnKey : LearnLabel) : confirmOriginal;
                Hooks.NoteOnce("key-help-want-" + stop, () => $"[esper menu] button bar on {stop}: Confirm {icon.MessageId} -> {want}");
                if (want == null) return;
                // UpdateView(id, ...) draws the label but keeps MessageId (the game's own id, seen 2026-12-04),
                // so remember what we drew: redrawing each poll hid and re-showed the button's parts.
                bool sameIcon = shownIcon != null && !shownIcon.WasCollected && shownIcon.Pointer == icon.Pointer;
                if (want == confirmOriginal ? shownLabel == null || !sameIcon : sameIcon && shownLabel == want) return;
                icon.UpdateView(want, icon.messageId2, icon.keys, false);
                relabels++;
                shownIcon = icon;
                shownLabel = want == confirmOriginal ? null : want;
                Hooks.NoteOnce("key-help", () => $"[esper menu] button bar: Confirm now reads {want}");
            }
            catch (Exception e) { Hooks.WarnOnce("EsperMenu.KeyHelp", e); }
        }

        // --- input --------------------------------------------------------------------

        static Key SpendKey
        {
            get
            {
                if (spendKeyResolved) return spendKey;
                spendKeyResolved = true;
                if (string.IsNullOrWhiteSpace(SpendKeyName) || SpendKeyName.Equals("None", StringComparison.OrdinalIgnoreCase)) return null;
                spendKey = typeof(Key).GetProperty(SpendKeyName, BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as Key;
                if (spendKey == null) Plugin.L.LogWarning($"[esper menu] unknown SpendKey '{SpendKeyName}'");
                return spendKey;
            }
        }

        // Runs before the screen reads its input: decide what our stops take this frame.
        public static void Wait_Prefix(DetailsController __instance)
        {
            if (!BnwGate.Active) return;
            if (!Hooks.IsA<DetailsController>(__instance)) return;
            PrKit.MenuKeys.Begin();
            if (!EsperHooks.Levels) return;
            try
            {
                var c = __instance;
                var cursor = c.selectCursor;
                if (cursor == null) return;
                int rows = RowCount(c.view);
                if (Time.frameCount - activeFrame > 2)
                    EnterName(c);  // screen opened, or back from a popup or the magicite list
                else if (stop != Stop.Spells && cursor.Index != stopIndex)
                    Drop(c);       // the game moved its own cursor (mouse)
                switch (stop)
                {
                    case Stop.Name:
                        MoveAnchor(c);
                        PrKit.MenuKeys.Hide(Key.Up);
                        PrKit.MenuKeys.Hide(Key.Down);
                        if (PrKit.MenuKeys.Pressed(Key.Down))
                        {
                            PrKit.MenuKeys.Take(Key.Down);
                            if (rows > 0) GoToRow(c, 0);
                            else Enter(c);
                        }
                        break;  // Confirm, Cancel, Left/Right, Shortcut stay the game's
                    case Stop.Spells:
                        if (PrKit.MenuKeys.Pressed(Key.Up) && cursor.Index <= 0)
                        {
                            PrKit.MenuKeys.Take(Key.Up);
                            EnterName(c);
                        }
                        else if (PrKit.MenuKeys.Pressed(Key.Down) && (rows == 0 || cursor.Index >= rows - 1))
                        {
                            PrKit.MenuKeys.Take(Key.Down);
                            Enter(c);
                        }
                        else if (SpellBank.Active(c))
                        {
                            PrKit.MenuKeys.Hide(Key.Action);
                            if (PrKit.MenuKeys.Pressed(Key.Action)) SpellBank.Learn(c, cursor.Index);
                        }
                        break;
                    case Stop.Bonus:
                        MoveAnchor(c);
                        if (Time.frameCount - enterFrame == 10)
                            Hooks.NoteOnce("cursor-follow", () =>
                                $"[esper menu] on the EL row: hand at {cursor.transform.position}, target {anchor?.transform.position} " +
                                (Vector3.Distance(cursor.transform.position, anchor.transform.position) < 0.05f ? "(following)" : "(NOT following)"));
                        PrKit.MenuKeys.Hide(Key.Down);
                        PrKit.MenuKeys.Hide(Key.Up);
                        PrKit.MenuKeys.Hide(Key.Action);
                        if (FreeRespec) PrKit.MenuKeys.Hide(Key.Shortcut);
                        if (PrKit.MenuKeys.Pressed(Key.Action)) Spend(c);
                        else if (FreeRespec && PrKit.MenuKeys.Pressed(Key.Shortcut)) FreeRespecPress(c);
                        else if (PrKit.MenuKeys.Pressed(Key.Up))
                        {
                            PrKit.MenuKeys.Take(Key.Up);
                            if (rows > 0) Leave(c, restoreCursor: true);
                            else EnterName(c);
                        }
                        break;
                }
                var extra = SpendKey;
                if (extra != null)
                {
                    PrKit.MenuKeys.Hide(extra);
                    if (PrKit.MenuKeys.Pressed(extra)) Spend(c);
                }
            }
            catch (Exception e) { Hooks.WarnOnce("EsperMenu.Wait", e); }
        }

        public static void Wait_Postfix(DetailsController __instance)
        {
            if (!BnwGate.Active) return;
            if (!Hooks.IsA<DetailsController>(__instance)) return;
            PrKit.MenuKeys.End();
            activeFrame = Time.frameCount;
            lastDetails = __instance;
            if (++waitFrames == 600) Plugin.L.LogInfo($"[esper menu] keys the details screen polls: {string.Join(", ", PrKit.MenuKeys.Polled)}; " +
                $"Confirm relabelled {relabels} times in 600 frames");
            if (!EsperHooks.Levels) return;
            try
            {
                var c = __instance;
                // The game can redraw the description while the hand is on the name.
                if (stop == Stop.Name) ShowNameHint(c);
                if (waitFrames % 10 == 0) LayoutSpellRows(c);
                if (waitFrames % 5 == 0) UpdateHelp(c);
            }
            catch (Exception e) { Hooks.WarnOnce("EsperMenu.WaitPost", e); }
        }

        // --- stops ------------------------------------------------------------------------

        internal static List<Row> Rows(DetailsView v)
        {
            var rows = new List<Row>();
            var list = v?.Contents;
            if (list == null) return rows;
            foreach (var r in list)
                if (r != null && r.gameObject.activeInHierarchy && r.AbilityData != null) rows.Add(r);
            return rows;
        }

        static int RowCount(DetailsView v) => Rows(v).Count;

        // The esper's name: BNW's equip stop, where the screen opens. The game's own cursor
        // stays on the first spell, so its Confirm (equip/remove) works as always.
        static void EnterName(DetailsController c)
        {
            var v = c?.view;
            if (v?.NameText == null || c.selectCursor == null) { stop = Stop.Spells; return; }
            if (stop == Stop.Bonus) RestoreBonusDescription(v);
            var rows = Rows(v);
            if (rows.Count > 0 && c.selectCursor.Index != 0) c.SelectAbilityDataContent(0);
            foreach (var r in rows) r.SetNameTextFocus(false);
            stop = Stop.Name;
            stopIndex = c.selectCursor.Index;
            enterFrame = Time.frameCount;
            shownStone = c.targetmagicStone?.ContentId ?? -1;
            shownTarget = c.targetCharacter?.Id ?? -1;
            PlaceCursor(c);
            nameSavedDescription = PrKit.TextIcons.SourceText(v.DescriptionText);
            ShowNameHint(c);
            Decorate(c);
            Hooks.NoteOnce("name-stop", () => $"[esper menu] name stop: hand target {anchor?.transform.position}, " +
                $"name '{v.NameText.text}' starts {TextStartX(v.NameText):0.00}, shift {NameShift(c, rows.Count > 0 ? rows[0] : null):0.00}");
        }

        static void ShowNameHint(DetailsController c)
        {
            var desc = c.view?.DescriptionText;
            if (desc == null) return;
            var target = c.targetCharacter;
            var stone = c.targetmagicStone;
            int sid = target?.characterStatusId ?? 0;
            var esper = stone != null && stone.IsOwned ? D.EsperByContent(stone.ContentId) : null;
            bool equipped = target != null && stone != null && target.MagicStoneId == stone.ContentId;
            var want = EsperRules.NameHint(D, EsperStore.Get(sid), sid, esper, equipped);
            if (desc.text == want) return;
            if (desc.text != nameHint) nameSavedDescription = PrKit.TextIcons.SourceText(desc);  // the game's own text
            nameHint = want;
            desc.text = want;
        }

        // From the name or the bonus row back onto a spell row: the game's cursor again.
        static void GoToRow(DetailsController c, int index)
        {
            var v = c.view;
            var desc = v?.DescriptionText;
            if (stop == Stop.Name && desc != null && desc.text == nameHint && nameSavedDescription != null) desc.text = nameSavedDescription;
            stop = Stop.Spells;
            var rows = Rows(v);
            if (rows.Count == 0) return;
            index = Math.Min(Math.Max(index, 0), rows.Count - 1);
            c.SelectAbilityDataContent(index);
            // SelectAbilityDataContent leaves the cursor's index alone (-1 from the name stop): the game's next
            // Down then went -1 -> 0, onto the spell the hand already showed (Down twice past the first spell)
            if (c.selectCursor.Index != index) c.selectCursor.Index = index;
            var row = rows[index];
            if (row.CursorParent != null) c.selectCursor.SetSource(row.CursorParent);
            row.SetNameTextFocus(true);
            Decorate(c);
        }

        // The game moved its cursor itself (a click): follow it.
        static void Drop(DetailsController c)
        {
            if (stop == Stop.Bonus) RestoreBonusDescription(c.view);
            var desc = c.view?.DescriptionText;
            if (stop == Stop.Name && desc != null && desc.text == nameHint && nameSavedDescription != null) desc.text = nameSavedDescription;
            stop = Stop.Spells;
            var rows = Rows(c.view);
            int i = c.selectCursor.Index;
            if (i >= 0 && i < rows.Count && rows[i].CursorParent != null) c.selectCursor.SetSource(rows[i].CursorParent);
            Decorate(c);
        }

        // The bonus row under the spells.
        static void Enter(DetailsController c)
        {
            var v = c.view;
            if (v?.LevelUpText == null) return;
            var desc = v.DescriptionText;
            if (stop == Stop.Name && desc != null && desc.text == nameHint && nameSavedDescription != null) desc.text = nameSavedDescription;
            respecArmed = -1;
            respecNote = null;
            stop = Stop.Bonus;
            stopIndex = c.selectCursor.Index;
            enterFrame = Time.frameCount;
            var rows = Rows(v);
            if (rows.Count > 0) rows[Math.Min(Math.Max(stopIndex, 0), rows.Count - 1)].SetNameTextFocus(false);
            PlaceCursor(c);
            ShowHint(c);
            Decorate(c);
        }

        static void Leave(DetailsController c, bool restoreCursor)
        {
            try
            {
                RestoreBonusDescription(c?.view);
                stop = Stop.Spells;
                if (c == null) return;
                Decorate(c);
                if (restoreCursor) GoToRow(c, stopIndex);
            }
            catch (Exception e) { Hooks.WarnOnce("EsperMenu.Leave", e); }
        }

        static void RestoreBonusDescription(DetailsView v)
        {
            var desc = v?.DescriptionText;
            if (desc != null && desc.text == hintText && savedDescription != null) desc.text = savedDescription;
        }

        // --- the hand cursor --------------------------------------------------------------

        // The hand follows a target object (Cursor.SetSource -> its PositionConstraint);
        // moving its transform does nothing. Our target sits in the spell rows' cursor
        // column, on the name's or the EL label's line (a child of that text, so the
        // panel's layout ignores it).
        static Text AnchorText(DetailsController c) => stop == Stop.Name ? c.view?.NameText : c.view?.LevelUpText;

        static void PlaceCursor(DetailsController c)
        {
            var label = AnchorText(c);
            if (label == null) return;
            if (anchor == null || anchor.WasCollected)
            {
                anchor = new GameObject("BnwMenuCursor");
                anchor.AddComponent<RectTransform>();
            }
            if (anchor.transform.parent == null || anchor.transform.parent.Pointer != label.transform.Pointer)
                anchor.transform.SetParent(label.transform, false);
            MoveAnchor(c);
            c.selectCursor.SetSource(anchor);
        }

        static void MoveAnchor(DetailsController c)
        {
            var label = AnchorText(c);
            if (anchor == null || anchor.WasCollected || label == null) return;
            var rows = Rows(c.view);
            var row = rows.Count > 0 ? rows[Math.Min(Math.Max(stopIndex, 0), rows.Count - 1)] : null;
            var mid = LeftMiddle(label.rectTransform);
            var column = row?.CursorParent != null ? row.CursorParent.transform.position
                : mid - new Vector3(40f * label.rectTransform.lossyScale.x, 0f, 0f);
            float x = column.x + (stop == Stop.Name ? NameShift(c, row) : 0f);
            anchor.transform.position = new Vector3(x, mid.y, column.z);
        }

        // The name row can start further left than the spell rows (the "equipped" check
        // mark): keep the hand as far from it as it is from a spell.
        static float NameShift(DetailsController c, Row row)
        {
            var v = c.view;
            var spell = row?.view?.MagicNameText;
            if (spell == null || v?.NameText == null) return 0f;
            float rowLeft = LeftMiddle(spell.GetComponent<RectTransform>()).x;
            float nameLeft = TextStartX(v.NameText);
            foreach (var icon in new[] { v.EquipIcon, v.TargetEquippedIcon })
                if (icon != null && icon.isActiveAndEnabled) nameLeft = Math.Min(nameLeft, LeftMiddle(icon.rectTransform).x);
            return Math.Min(0f, nameLeft - rowLeft);
        }

        // Where a text's visible characters start, in world space.
        static float TextStartX(Text t)
        {
            var corners = new Il2CppStructArray<Vector3>(4);
            t.rectTransform.GetWorldCorners(corners);
            float left = corners[0].x, right = corners[2].x, w = t.preferredWidth * t.rectTransform.lossyScale.x;
            var a = t.alignment;
            return a == TextAnchor.UpperRight || a == TextAnchor.MiddleRight || a == TextAnchor.LowerRight ? right - w
                : a == TextAnchor.UpperCenter || a == TextAnchor.MiddleCenter || a == TextAnchor.LowerCenter ? (left + right - w) / 2
                : left;
        }

        static Vector3 LeftMiddle(RectTransform rt)
        {
            var corners = new Il2CppStructArray<Vector3>(4);
            rt.GetWorldCorners(corners);
            return new Vector3(corners[0].x, (corners[0].y + corners[1].y) / 2f, corners[0].z);
        }

        // --- the bonus row: spending ELs ---------------------------------------------------

        static void ShowHint(DetailsController c)
        {
            var desc = c.view?.DescriptionText;
            var target = c.targetCharacter;
            var stone = c.targetmagicStone;
            if (desc == null || target == null || stone == null) return;
            if (desc.text != hintText) savedDescription = PrKit.TextIcons.SourceText(desc);
            int sid = target.characterStatusId;
            var esper = stone.IsOwned ? D.EsperByContent(stone.ContentId) : null;
            var progress = EsperStore.Get(sid);
            hintText = EsperRules.SpendHint(D, progress, sid, esper, target.Name);
            if (FreeRespec && RespecRules.Respecs(sid))
            {
                var key = ShortcutLabel();
                var extra = respecArmed == sid ? RespecRules.FreeRespecArmed(progress, key)
                    : respecNote ?? RespecRules.FreeRespecHint(progress, key);
                if (extra.Length > 0) hintText += Environment.NewLine + extra;
            }
            desc.text = hintText;
        }

        static void Spend(DetailsController c)
        {
            var target = c.targetCharacter;
            var stone = c.targetmagicStone;
            if (target == null || stone == null) return;
            var esper = stone.IsOwned ? D.EsperByContent(stone.ContentId) : null;
            int sid = target.characterStatusId;
            var p = EsperStore.Get(sid);
            respecArmed = -1;
            respecNote = null;
            var result = EsperRules.TrySpend(D, ref p, sid, esper, EsperHooks.BaseOf(target.Parameter), out _);
            if (result == EsperRules.SpendResult.Spent && EsperStore.Put(sid, p))
            {
                Sound(SystemSeDefine.ShopAccounting);
                Plugin.L.LogInfo($"[esper menu] {target.Name} spent an EL on {esper?.Name}: EL {p.El}, {p.ElBank} left, totals {p.Spent}");
            }
            else
            {
                Sound(SystemSeDefine.BeepId);
                Plugin.L.LogInfo($"[esper menu] {target.Name} can't spend on {esper?.Name}: {result}");
            }
            Decorate(c);
            if (stop == Stop.Bonus) ShowHint(c);
        }

        internal static void Sound(int id)
        {
            try { AudioManager.Instance?.PlaySe(id, 0f, 0f, 0f); }
            catch (Exception e) { Hooks.WarnOnce("EsperMenu.Sound", e); }
        }

        // --- redraws ----------------------------------------------------------------------

        public static void UpdateView_Postfix(DetailsController __instance)
        {
            if (!BnwGate.Active) return;
            if (!Hooks.IsA<DetailsController>(__instance)) return;
            // another esper or character (Left/Right): back to the esper's name, as BNW
            var c = __instance;
            if (EsperHooks.Levels && ((c.targetmagicStone?.ContentId ?? -1) != shownStone || (c.targetCharacter?.Id ?? -1) != shownTarget))
                EnterName(c);
            Decorate(c);
        }

        public static void UpdateStoneDetailsView_Postfix(DetailsController __instance)
        {
            if (!BnwGate.Active) return;
            if (Hooks.IsA<DetailsController>(__instance)) Decorate(__instance);
        }

        static void Decorate(DetailsController c)
        {
            LayoutSpellRows(c);
            if (!EsperHooks.Levels) return;
            try
            {
                var v = c?.view;
                var target = c?.targetCharacter;
                if (v == null || target == null) return;
                LayoutDescription(v);
                Hooks.NoteOnce("key-config", KeyConfigDump);
                var label = v.LevelUpText;
                if (label == null) { Hooks.NoteOnce("no-label", () => "[esper menu] no level-up label; EL status not shown"); return; }
                if (!IsOurLabel(label.text))
                {
                    originalLabel = label.text;
                    labelColor = label.color;
                    labelColorKnown = true;
                }
                int sid = target.characterStatusId;
                var progress = EsperStore.Get(sid);
                var lines = EsperRules.StatusLines(D, progress, sid, SpendKey != null ? KeyLabel() : "");
                if (lines.Count == 0)
                {
                    if (originalLabel != null) label.text = originalLabel;
                    if (labelColorKnown) label.color = labelColor;
                    return;
                }
                float room = Room(label, v.ParameterValueText);
                foreach (var line in lines)
                {
                    label.text = line;
                    if (room <= 0 || label.preferredWidth <= room) break;
                }
                if (labelColorKnown) label.color = progress.ElBank > 0 ? Gold : labelColor;
            }
            catch (Exception e) { Hooks.WarnOnce("EsperMenu.Decorate", e); }
        }

        // The bonus row's text ("EL: +2 Spirit   Equip: Blocks "Blind"/"Poison"/"Imp"") is
        // one line in a one-line box that wraps: a long line lost everything after the last
        // word that fit ("Equip: Blocks", the user's Deck screenshot 2026-11-29). Shrink the
        // font until the whole line fits the box, down to 60% of the game's size.
        // Since 2026-12-04 the Equip part goes on a second line (the user: "put the equip on a new
        // line"): the shrunk single line was unreadable under the CRT Filter's scanlines. Both lines
        // sit centred on the row at the game's size; shrinking is left for a line still too wide.
        static readonly Dictionary<IntPtr, int> baseSizes = new Dictionary<IntPtr, int>();
        static readonly Dictionary<IntPtr, Rect> baseBoxes = new Dictionary<IntPtr, Rect>();   // anchored position, size
        static void LayoutDescription(DetailsView view)
        {
            var text = view.DescriptionText;
            var mp = view.fixedMpText;
            if (text == null || mp == null) return;

            // Two lines of description share the space beside the larger MP label.
            text.fontSize = Mathf.RoundToInt(mp.fontSize * 0.8f);
            text.resizeTextForBestFit = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.alignment = TextAnchor.UpperLeft;

            // Keep the left edge fixed and reserve the MP cost column.
            var rect = text.rectTransform;
            float right = rect.InverseTransformPoint(LeftMiddle(mp.rectTransform)).x - text.fontSize / 2f;
            float widthChange = right - rect.rect.xMax;
            if (right > rect.rect.xMin && Mathf.Abs(widthChange) > 0.5f)
                rect.offsetMax += new Vector2(widthChange, 0f);
        }

        const string EquipSeparator = "   Equip: ";

        internal static int BaseSize(Text t) =>
            t != null && baseSizes.TryGetValue(t.Pointer, out var s) ? s : t?.fontSize ?? 0;

        static string LayoutInfo(Text t)
        {
            var g = t.GetComponentInParent<LayoutGroup>();
            if (g == null) return "no layout group";
            string kind = g.TryCast<VerticalLayoutGroup>() != null ? "vertical" : g.TryCast<HorizontalLayoutGroup>() != null ? "horizontal"
                : g.TryCast<GridLayoutGroup>() != null ? "grid" : "other";
            var sb = new System.Text.StringBuilder($"layout {kind} on '{g.gameObject.name}' align {g.childAlignment}");
            var hv = g.TryCast<HorizontalOrVerticalLayoutGroup>();
            if (hv != null) sb.Append($" control {hv.childControlWidth}/{hv.childControlHeight} expand {hv.childForceExpandWidth}/{hv.childForceExpandHeight}");
            sb.Append(" children:");
            for (int i = 0; i < g.transform.childCount; i++)
            {
                var ch = g.transform.GetChild(i).TryCast<RectTransform>();
                if (ch != null) sb.Append($" {ch.name} {ch.rect.size} at {ch.anchoredPosition}{(ch.gameObject.activeSelf ? "" : " (off)")}");
            }
            return sb.ToString();
        }

        static void LayoutSpellRows(DetailsController c) =>
            FitBonusText(c?.view?.ParameterValueText, SpellBank.Decorate(c));

        static void FitBonusText(Text t, Vector3? rightLimit)
        {
            if (t == null) return;
            try
            {
                if (!baseSizes.TryGetValue(t.Pointer, out var size)) baseSizes[t.Pointer] = size = t.fontSize;
                if (t.fontSize != size) t.fontSize = size;
                var text = t.text ?? "";
                int split = text.IndexOf(EquipSeparator, StringComparison.Ordinal);
                if (split > 0) t.text = text.Substring(0, split) + "\n" + text.Substring(split + 3);
                // two lines get a box two lines high, centred on the row: Extra Options' pixel fonts best-fit
                // into the box (an overflowing box let best fit draw them at full size, wider than the box)
                // and 35% wider to the right where space permits so longer Equip bonuses can fit
                var rt = t.rectTransform;
                if (!baseBoxes.TryGetValue(t.Pointer, out var box))
                    baseBoxes[t.Pointer] = box = new Rect(rt.anchoredPosition, rt.rect.size);
                bool two = t.text.IndexOf('\n') >= 0;
                var want = two ? new Vector2(box.width * 1.35f, box.height * 2) : box.size;
                if (rightLimit.HasValue)
                {
                    float roomToBalance = rt.InverseTransformPoint(rightLimit.Value).x - rt.rect.xMin;
                    want.x = Mathf.Clamp(roomToBalance, 1f, want.x);
                }
                if (box.width > 0 && box.height > 0 && (rt.rect.size - want).sqrMagnitude > 0.25f)
                {
                    rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, want.x);
                    rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, want.y);
                    // the row (bouns_root) is a horizontal layout aligned UpperLeft: a taller box hung down from the
                    // row's top. MiddleLeft centres it on the row (the one-line label is as tall as the row: unmoved)
                    var row = rt.parent != null ? rt.parent.GetComponent<HorizontalLayoutGroup>() : null;
                    if (row != null && row.childAlignment == TextAnchor.UpperLeft) row.childAlignment = TextAnchor.MiddleLeft;
                    Hooks.NoteOnce("bonus-box", () =>
                        $"[esper menu] bonus box {box.size} at {box.position} -> {rt.rect.size} at {rt.anchoredPosition}; pivot {rt.pivot} " +
                        $"anchors {rt.anchorMin}..{rt.anchorMax} align {t.alignment} vOverflow {t.verticalOverflow} bestfit {t.resizeTextForBestFit} " +
                        $"parent {rt.parent?.name} {LayoutInfo(t)}");
                }
                if (t.resizeTextForBestFit) return;   // someone else's fitting (Extra Options): it shrinks to the box
                float room = t.rectTransform.rect.width, need = t.preferredWidth;
                if (room <= 0 || need <= room) return;
                int fit = (int)Math.Floor(size * room / need * 0.98f);
                t.fontSize = Math.Max((int)Math.Ceiling(size * 0.6f), Math.Min(size, fit));
                Hooks.NoteOnce("bonus-fit", () =>
                    $"[esper menu] bonus text shrunk {size} -> {t.fontSize} (width {need:0} in {room:0}): '{t.text}'");
            }
            catch (Exception e) { Hooks.WarnOnce("EsperMenu.FitBonusText", e); }
        }

        // our label texts, as opposed to the game's own "At level up:"
        static bool IsOurLabel(string text) =>
            text.StartsWith("Unspent EL", StringComparison.Ordinal) || text.StartsWith("EL", StringComparison.Ordinal);

        static string KeyLabel()
        {
            try
            {
                var il = InputListener.Instance;
                if (il != null && il.GetLastInputDeviceType() == Device.KeyBoard && SpendKey != null)
                {
                    var values = il.KeyConfig?.GetKeyValues(SpendKey.Name);
                    if (values != null)
                        foreach (var v in values)
                            if (v != null && v.DeviceType == Device.KeyBoard) return v.KeyCode.ToString();
                }
            }
            catch (Exception e) { Hooks.WarnOnce("EsperMenu.KeyLabel", e); }
            return SpendKeyName;
        }

        // Width the label can use before it would run into the bonus text on the same row
        // (in the label's own units), or -1 if the value isn't to its right on that row.
        static float Room(Text label, Text value)
        {
            if (value == null) return -1;
            var lc = new Il2CppStructArray<Vector3>(4);
            var vc = new Il2CppStructArray<Vector3>(4);
            label.rectTransform.GetWorldCorners(lc);
            value.rectTransform.GetWorldCorners(vc);
            float scale = label.rectTransform.lossyScale.x;
            float vScale = value.rectTransform.lossyScale.x;
            if (scale <= 0 || vScale <= 0) return -1;
            float vLeft = vc[0].x, vRight = vc[2].x, textWidth = value.preferredWidth * vScale;
            var a = value.alignment;
            float start = a == TextAnchor.UpperRight || a == TextAnchor.MiddleRight || a == TextAnchor.LowerRight ? vRight - textWidth
                : a == TextAnchor.UpperCenter || a == TextAnchor.MiddleCenter || a == TextAnchor.LowerCenter ? (vLeft + vRight - textWidth) / 2
                : vLeft;
            float vMidY = (vc[0].y + vc[1].y) / 2;
            bool sameRow = vMidY >= lc[0].y && vMidY <= lc[1].y;
            float room = sameRow && start > lc[0].x ? (start - lc[0].x) / scale - 12 : -1;
            Hooks.NoteOnce("label-geometry", () =>
                $"[esper menu] label x {lc[0].x:0.00}..{lc[2].x:0.00} y {lc[0].y:0.00}..{lc[1].y:0.00} scale {scale:0.####} align {label.alignment} " +
                $"width {label.preferredWidth:0} ('{label.text}') overflow {label.horizontalOverflow}; " +
                $"value x {vLeft:0.00}..{vRight:0.00} y {vc[0].y:0.00}..{vc[1].y:0.00} align {a} width {value.preferredWidth:0} " +
                $"overflow {value.horizontalOverflow} text starts {start:0.00}; room {room:0.0}");
            return room;
        }

        static string KeyConfigDump()
        {
            var parts = new List<string>();
            try
            {
                var cfg = InputListener.Instance?.KeyConfig;
                foreach (var name in new[] { "Action", "Cancel", "Up", "Down", "Menu", "Shortcut", "Start", "Select", "PageUp", "PageDown" })
                {
                    var keys = new List<string>();
                    var values = cfg?.GetKeyValues(name);
                    if (values != null)
                        foreach (var v in values)
                            if (v != null) keys.Add(v.DeviceType == Device.KeyBoard ? v.KeyCode.ToString() : $"{v.DeviceType}:{v.KeyName}");
                    parts.Add($"{name}=[{string.Join("/", keys)}]");
                }
            }
            catch (Exception e) { parts.Add(e.Message); }
            return $"[esper menu] extra spend key = '{SpendKeyName}'; key config: {string.Join(" ", parts)}";
        }
    }
}
