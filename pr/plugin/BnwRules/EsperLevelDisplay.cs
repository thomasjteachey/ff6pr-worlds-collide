using System;
using BraveNewWorld.Rules;
using HarmonyLib;
using Last.Data.User;
using Last.Management;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using PanelController = Serial.FF6.UI.KeyInput.StatusWindowContentController;
using HeaderController = Serial.FF6.UI.KeyInput.AbilityCharaStatusController;
using StatusController = Serial.FF6.UI.KeyInput.StatusDetailsController;
using ResultStatusUp = Serial.FF6.UI.KeyInput.ResultStatusUpController;
using ResultRow = Serial.FF6.UI.KeyInput.ResultCharacterListContentController;
using ResultCharacter = Last.Data.BattleResultData.BattleResultCharacterData;
using Hooks = PrKit.Hooks;

namespace BraveNewWorld.PR
{
    // Where BNW shows Esper Levels outside the esper screen (keyboard/gamepad UI):
    //  * "EL 10" right after the level ("LV 35  EL 10") in the main-menu party panels and
    //    the character header of the ability/status screens. The two texts are copies of
    //    the game's own level text (so font and outline match), kept as children of it so
    //    no layout group moves anything else;
    //  * on the status screen the "Level Up Bonus" row (meaningless in BNW, which replaced
    //    level-up bonuses with ELs) becomes "Next EL" with the EP still needed (0 at max).
    // Both only once the party owns an esper, and never for Gogo, Umaro or guests (as in BNW).
    static class EsperLevelDisplay
    {
        const string ContainerName = "BnwEl";
        static string originalBonusLabel;

        static BnwData D => EsperHooks.D;

        public static void Apply(Harmony h)
        {
            Hooks.Patch(h, typeof(PanelController), "SetData", typeof(EsperLevelDisplay), postfix: nameof(Panel_Postfix));
            Hooks.Patch(h, typeof(HeaderController), "UpdateView", typeof(EsperLevelDisplay), postfix: nameof(Header_Postfix));
            // Not StatusDetailsController.UpdateView: it is tiny and shares its machine code with
            // other methods, so a hook on it ran for unrelated objects and crashed the game.
            Hooks.Patch(h, typeof(StatusController), "SetParameter", typeof(EsperLevelDisplay), postfix: nameof(Status_Postfix));
            Hooks.Patch(h, typeof(StatusController), "SetMagicStoneBouns", typeof(EsperLevelDisplay), postfix: nameof(Status_Postfix));
            // InitDisplay (opening the status screen) calls SetParameter first, then writes the esper's bonus text
            // into the row itself: an inlined copy of SetMagicStoneBouns (tools/decomp/status_next_el, pattern
            // pr/tools/ghidra/status_next_el.txt), so neither hook above saw it and the row showed the bonus
            Hooks.Patch(h, typeof(StatusController), "InitDisplay", typeof(EsperLevelDisplay), postfix: nameof(Status_Postfix));
            Hooks.Patch(h, typeof(ResultStatusUp), "SetData", typeof(EsperLevelDisplay), postfix: nameof(ResultStatusUp_Postfix));
            Hooks.Patch(h, typeof(ResultRow), "SetData", typeof(EsperLevelDisplay), postfix: nameof(ResultRow_Postfix));
        }

        static bool Shows(OwnedCharacterData c)
        {
            if (!EsperHooks.Levels || c == null) return false;
            var owned = UserDataManager.Instance()?.OwnedMagicStoneList;
            return EsperRules.ShowsEl(D, c.characterStatusId, owned != null && owned.Count > 0);
        }

        // --- EL beside LV -----------------------------------------------------------------

        public static void Panel_Postfix(PanelController __instance, OwnedCharacterData data)
        {
            if (!BnwGate.Active) return;
            if (!Hooks.IsA<PanelController>(__instance)) return;
            var v = __instance.view;
            if (v != null) ShowEl(v.fixedLevelText, v.CurrentLevelText, data, "party panel");
        }

        public static void Header_Postfix(HeaderController __instance, OwnedCharacterData data)
        {
            if (!BnwGate.Active) return;
            if (!Hooks.IsA<HeaderController>(__instance)) return;
            var v = __instance.view;
            if (v != null) ShowEl(v.fixedLevelText, v.CurrentLevelText, data, "header");
        }

        static void ShowEl(Text levelLabel, Text level, OwnedCharacterData c, string where)
        {
            try
            {
                if (level == null) return;
                var existing = level.transform.Find(ContainerName);
                if (!Shows(c) || !level.gameObject.activeInHierarchy)
                {
                    if (existing != null) existing.gameObject.SetActive(false);
                    return;
                }
                var container = existing != null ? existing.gameObject : Build(levelLabel, level);
                var label = container.transform.Find("Label").GetComponent<Text>();
                var value = container.transform.Find("Value").GetComponent<Text>();
                value.text = EsperStore.Get(c.characterStatusId).El.ToString();
                Layout(container, level, label, value);
                container.SetActive(true);
                Hooks.NoteOnce("el-" + where, () => $"[esper levels] EL beside LV in the {where}: " +
                    $"LV label {Span(levelLabel)} level {Span(level)} ('{level.text}', {level.alignment}) EL {Span(label)}..{Span(value)}");
            }
            catch (Exception e) { Hooks.WarnOnce("EsperLevels." + where, e); }
        }

        // Two copies of the level text: "EL" styled like the "LV" label, and the number.
        static GameObject Build(Text levelLabel, Text level)
        {
            var labelGo = Object.Instantiate(level.gameObject);
            var valueGo = Object.Instantiate(level.gameObject);
            var container = new GameObject(ContainerName);
            container.AddComponent<RectTransform>();
            container.transform.SetParent(level.transform, false);
            labelGo.name = "Label";
            valueGo.name = "Value";
            labelGo.transform.SetParent(container.transform, false);
            valueGo.transform.SetParent(container.transform, false);
            var label = labelGo.GetComponent<Text>();
            label.text = "EL";
            if (levelLabel != null)
            {
                label.color = levelLabel.color;
                label.font = levelLabel.font;
                label.fontSize = levelLabel.fontSize;
            }
            foreach (var t in new[] { label, valueGo.GetComponent<Text>() })
            {
                t.alignment = TextAnchor.MiddleLeft;
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.raycastTarget = false;
            }
            return container;
        }

        // Just right of where the level number ends, in the level text's own space.
        static void Layout(GameObject container, Text level, Text label, Text value)
        {
            var r = level.rectTransform.rect;
            float width = level.preferredWidth;
            var a = level.alignment;
            float end = a == TextAnchor.UpperRight || a == TextAnchor.MiddleRight || a == TextAnchor.LowerRight ? r.xMax
                : a == TextAnchor.UpperCenter || a == TextAnchor.MiddleCenter || a == TextAnchor.LowerCenter ? r.center.x + width / 2
                : r.xMin + width;
            float gap = level.fontSize * 0.8f;
            float labelWidth = label.preferredWidth, valueWidth = value.preferredWidth;

            var rt = container.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(end - r.xMin + gap, 0f);
            rt.sizeDelta = new Vector2(labelWidth + gap / 2 + valueWidth, r.height);
            Place(label.rectTransform, 0f, labelWidth, r.height);
            Place(value.rectTransform, labelWidth + gap / 2, valueWidth, r.height);
        }

        static void Place(RectTransform t, float x, float width, float height)
        {
            t.anchorMin = t.anchorMax = new Vector2(0f, 0.5f);
            t.pivot = new Vector2(0f, 0.5f);
            t.anchoredPosition = new Vector2(x, 0f);
            t.sizeDelta = new Vector2(width + 2f, height);
        }

        static string Span(Text t)
        {
            if (t == null) return "-";
            var c = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(4);
            t.rectTransform.GetWorldCorners(c);
            return $"x {c[0].x:0.00}..{c[2].x:0.00} y {c[0].y:0.00}..{c[1].y:0.00}";
        }

        // --- Next EL on the status screen --------------------------------------------------

        public static void Status_Postfix(StatusController __instance)
        {
            if (!BnwGate.Active) return;
            if (!EsperHooks.Levels || !Hooks.IsA<StatusController>(__instance)) return;
            try
            {
                var v = __instance.view;
                var c = __instance.statusController?.targetData;
                var name = v?.FixedLevelUpBonusText;
                var value = v?.LevelUpBonusText;
                if (name == null || value == null || c == null) return;
                if (name.text != "Next EL" && name.text.Length > 0) originalBonusLabel = name.text;
                Hooks.NoteOnce("status-texts", () => $"[esper levels] status screen: exp '{v.FixedExpText?.text}' '{v.ExpText?.text}' " +
                    $"next '{v.FixedNextExpText?.text}' '{v.NextExpText?.text}' ({v.NextExpText?.alignment}) magicite '{v.MagicalStoneText?.text}' " +
                    $"bonus row '{originalBonusLabel}' '{value.text}' ({value.alignment}) shown {v.MagicStoneBase?.activeInHierarchy}");
                if (!Shows(c))
                {
                    name.text = "";   // BNW blanks it for Gogo and up
                    value.text = "";
                    return;
                }
                name.text = "Next EL";
                value.text = EsperRules.EpToNextEl(D, EsperStore.Get(c.characterStatusId)).ToString("N0");
                Hooks.NoteOnce("status-next-el-" + c.characterStatusId, () => $"[esper levels] status screen: {c.Name} '{name.text}' '{value.text}'");
            }
            catch (Exception e) { Hooks.WarnOnce("EsperLevels.Status", e); }
        }

        // harness "statustext": the rows as the open status screen draws them now
        internal static string HarnessStatusText()
        {
            var s = Object.FindObjectOfType<StatusController>();
            var v = s?.view;
            if (v == null || !v.gameObject.activeInHierarchy) return "no status screen open";
            var c = s.statusController?.targetData;
            return $"{c?.Name}: exp '{v.ExpText?.text}' next '{v.NextExpText?.text}' magicite '{v.MagicalStoneText?.text}' " +
                   $"'{v.FixedLevelUpBonusText?.text}' '{v.LevelUpBonusText?.text}'" +
                   (c != null ? $" (EP to next EL {EsperRules.EpToNextEl(D, EsperStore.Get(c.characterStatusId)):N0})" : "");
        }

        // --- the victory screen ----------------------------------------------------------------

        // The level-up window's "Magicite" row showed the equipped esper's bonus text ("EL: +1 Speed/+1
        // Magic Equip: Blocks ..."). BNW has no level-up bonuses, so the user (2026-11-29) wants the row
        // gone: hidden for everyone while ELs are on.
        public static void ResultStatusUp_Postfix(ResultStatusUp __instance, ResultCharacter targetData)
        {
            if (!BnwGate.Active) return;
            if (!EsperHooks.Levels || !Hooks.IsA<ResultStatusUp>(__instance)) return;
            try
            {
                var parent = __instance.view?.magicStoneBonusParent;
                if (parent == null) return;
                parent.SetActive(false);
                Hooks.NoteOnce("result-magicite-off", () => $"[esper levels] level-up window: {targetData?.AfterData?.Name} Magicite row hidden");
            }
            catch (Exception e) { Hooks.WarnOnce("EsperLevels.ResultStatusUp", e); }
        }

        // The points page's character list: each row (and the header row, fix_content) is a
        // HorizontalLayoutGroup of fixed-width columns, name 216 / EXP 280 / Next Level in 280, spacing
        // 32, 840 in all (victory row geometry note). Once the party owns an esper a fourth column,
        // "Next EL in", is added after them (a copy of the EXP column, as FF5's rows carry ABP), with
        // the EP still needed after this battle's EP (ApplyBattleProgression has already added it),
        // "-" at EL 25 (FF5's MaxValueHyphen at max job level), blank for Gogo, Umaro and guests. Widths 150 / 170 / 232 / 216, spacing 24:
        // 840 still; "LEVEL UP" (152) and the "18 > 19" arrow (171) fit the narrower Next Level column.
        const string ElColumn = "BnwNextEl";
        static readonly float[] ElWidths = { 150f, 170f, 232f, 216f };
        const float ElSpacing = 24f;
        static float[] origWidths;
        static float origSpacing;
        internal static int RowsShown;
        internal static string LastRowText = "";

        public static void ResultRow_Postfix(ResultRow __instance, ResultCharacter targetData)
        {
            if (!BnwGate.Active) return;
            if (!EsperHooks.Levels || !Hooks.IsA<ResultRow>(__instance)) return;
            try
            {
                var row = __instance.transform;
                var list = row?.parent;
                var c = targetData?.AfterData;
                if (list == null || row.name == "fix_content") return;
                var owned = UserDataManager.Instance()?.OwnedMagicStoneList;
                bool on = owned != null && owned.Count > 0;
                for (int i = 0; i < list.childCount; i++)
                {
                    var r = list.GetChild(i);
                    if (r.GetComponent<HorizontalLayoutGroup>() != null) Columns(r, on, r.name == "fix_content");
                }
                if (!on) return;
                var t = ColumnText(row);
                if (t == null) return;
                t.text = c == null || !Shows(c) ? ""
                    : EsperRules.NextElAt(D, EsperStore.Get(c.characterStatusId).El) < 0 ? "-"
                    : EsperRules.EpToNextEl(D, EsperStore.Get(c.characterStatusId)).ToString("N0");
                if (c == null) return;
                RowsShown++;
                LastRowText = $"{c.Name}: '{t.text}'";
                Plugin.L.LogInfo($"[esper levels] victory row: {c.Name} Next EL in '{t.text}'");
                Hooks.NoteOnce("result-row-geometry", () => "[esper levels] victory row geometry: " + Dump(row, 0));
            }
            catch (Exception e) { Hooks.WarnOnce("EsperLevels.ResultRow", e); }
        }

        // one row's columns: the game's three (narrowed while ours shows) and ours
        static void Columns(Transform row, bool on, bool header)
        {
            var group = row.GetComponent<HorizontalLayoutGroup>();
            var ours = row.Find(ElColumn);
            if (origWidths == null)
            {
                if (ours != null || row.childCount < 3) return;
                origWidths = new float[3];
                for (int i = 0; i < 3; i++) origWidths[i] = row.GetChild(i).TryCast<RectTransform>().sizeDelta.x;
                origSpacing = group.spacing;
                Hooks.NoteOnce("result-columns", () => $"[esper levels] victory rows: columns {string.Join("/", origWidths)} spacing {origSpacing}");
            }
            if (!on && ours == null) return;
            if (on && ours == null)
            {
                var go = Object.Instantiate(row.GetChild(1).gameObject, row, false);   // the EXP column
                go.name = ElColumn;
                ours = go.transform;
                var t = go.GetComponentInChildren<Text>();
                if (t != null) t.text = header ? "Next EL in" : "";
            }
            for (int i = 0; i < 3; i++)
            {
                var rt = row.GetChild(i).TryCast<RectTransform>();
                rt.sizeDelta = new Vector2(on ? ElWidths[i] : origWidths[i], rt.sizeDelta.y);
            }
            var ourRt = ours.TryCast<RectTransform>();
            ourRt.sizeDelta = new Vector2(ElWidths[3], ourRt.sizeDelta.y);
            ours.gameObject.SetActive(on);
            group.spacing = on ? ElSpacing : origSpacing;
            LayoutRebuilder.MarkLayoutForRebuild(row.TryCast<RectTransform>());
        }

        static Text ColumnText(Transform row) => row.Find(ElColumn)?.GetComponentInChildren<Text>();

        // harness "victoryrows": the open victory screen's rows as drawn now
        internal static string HarnessVictoryRows()
        {
            var view = Object.FindObjectOfType<Serial.FF6.UI.KeyInput.ResultCharacterListView>();
            if (view == null || !view.gameObject.activeInHierarchy) return "no victory screen open";
            var parts = new System.Collections.Generic.List<string>();
            foreach (var t in view.GetComponentsInChildren<Text>(false))
                if (t.text.Length > 0) parts.Add(t.text);
            return "victory rows: " + string.Join(" | ", parts);
        }

        static string Dump(Transform t, int depth)
        {
            if (t == null || depth > 6) return "";
            var rt = t.TryCast<RectTransform>();
            var txt = t.GetComponent<Text>();
            var sb = new System.Text.StringBuilder();
            sb.Append($" / {new string(' ', depth * 2)}{t.name} active {t.gameObject.activeSelf}");
            if (rt != null)
            {
                var c = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(4);
                rt.GetWorldCorners(c);
                sb.Append($" pos {rt.anchoredPosition} size {rt.sizeDelta} anchors {rt.anchorMin}..{rt.anchorMax} pivot {rt.pivot} " +
                          $"w {rt.rect.width:0} h {rt.rect.height:0} world x {c[0].x:0.00}..{c[2].x:0.00} y {c[0].y:0.00}..{c[1].y:0.00}");
            }
            if (txt != null) sb.Append($" text '{txt.text}' {txt.alignment} font {txt.fontSize} pref {txt.preferredWidth:0}");
            foreach (var comp in t.GetComponents<Component>())
            {
                var n = comp?.GetIl2CppType()?.Name;
                if (n != null && n != "RectTransform" && n != "Text" && n != "CanvasRenderer") sb.Append($" [{n}]");
            }
            for (int i = 0; i < t.childCount; i++) sb.Append(Dump(t.GetChild(i), depth + 1));
            return sb.ToString();
        }
    }
}
