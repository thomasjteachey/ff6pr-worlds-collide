using System;
using System.IO;
using System.Text.Json;
using HarmonyLib;
using PrKit.Ff6;   // SnesAi: the kit's FF6 AI interpreter; SnesAiHost: the battle it runs in

namespace BraveNewWorld.PR
{
    // BNW's monsters run their own SNES AI scripts the way BNW's engine runs them (the user, 2026-11-19:
    // "Start putting BNW's monsters on the kit's AI interpreter"): bnw_data.json's snes_ai (the porter's
    // tools/port_ai.py snes_ai_data, profile_bnw.snes_ai) holds every monster's script with BNW's rules
    // (Rules: c2.asm's counter rules, MP-low x128, vindictive targeting, bosses that die only by
    // script), and the kit's SnesAiHost runs the ones the porter shimmed. Monsters the porter couldn't
    // shim keep their compiled or the PR's own script.
    static class BnwEnemyAi
    {
        sealed class Bnw : SnesAiMod
        {
            public SnesAiData D;
            public override SnesAiData Data => D;
            public override bool Active => BnwGate.Active && D != null;   // a host mod's own AI runs while BNW's rules are off
            public override string Tag => "bnw";
            public override bool Verbose => FormulaProbe.Running || PrKit.TestRun.Running;   // BNW's headless runs log every turn
            // the scripts' timers on BNW's battle clock: held in Wait's menus and while nATB holds time, x2 under Quickfill
            public override float BattleClockDt() => PrKit.Ff6.SnesBattleClock.Dt();
        }

        internal static SnesAiData Data;
        // BNW's engine rules; bnw_data.json's snes_ai names them "bnw" (profile_bnw.snes_ai_rules)
        internal static readonly SnesAiRules Rules = new SnesAiRules
        {
            Name = "bnw", MpTimes128 = true, CounterRules = true, VindictiveCharactersOnly = true, BossDeathByScript = true,
            AttackFirst = new[] { 0x36, 0x51, 0x55, 0x5D, 0x65, 0x7D, 0x82, 0x83, 0x84, 0xEE, 0xF0 },
            AttackCmd = new[] { 0x19, 0x02, 0x07, 0x0A, 0x0C, 0x09, 0x1B, 0x1D, 0x0C, 0x00, 0x02 },
        };

        public static void Apply(Harmony h, string dataPath)
        {
            SnesAiRules.Register("bnw", Rules);
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(dataPath));
                if (!doc.RootElement.TryGetProperty("snes_ai", out var sai) || sai.ValueKind != JsonValueKind.Object)
                {
                    Plugin.L.LogInfo("[bnw] enemy AI: no snes_ai in bnw_data.json (monsters keep their compiled scripts)");
                    return;
                }
                Data = SnesAiData.Parse(sai);
            }
            catch (Exception e)
            {
                Plugin.L.LogWarning($"[bnw] enemy AI: can't read {dataPath}: {e.Message}");
                return;
            }
            SnesAiHost.Patch(h, new Bnw { D = Data });
            Plugin.L.LogInfo($"[bnw] enemy AI: {Data.Plugin.Count} monsters on their BNW scripts, {Data.BossDeath.Count} bosses die by script");
        }

        public static void Update()
        {
            if (Data != null) SnesAiHost.Update();
        }
    }
}
