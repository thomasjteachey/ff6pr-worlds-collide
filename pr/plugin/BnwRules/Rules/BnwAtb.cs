using PrKit.Ff6;

namespace BraveNewWorld.Rules
{
    // BNW's battle clock numbers and its command waits in seconds, game-free (Rules.Tests; the plugin's AtbRules and
    // WaitGauge apply them).
    //  * Speed Balance (c2.asm C2/09D2 ATBMultipliers): characters k 75 / Haste 90 / Slow 60 (Slow wins) x (Speed + 51)
    //    / 16 a tick, monsters (k + k/2) x (Speed + 20) / 16, no battle-speed term: the kit's SnesAtbRules with these.
    //  * Command waits (c2.asm C2/067B CommandWaitTimes, BNW's table; C2/1195 -> C0/D990 WaitTimer): a chosen
    //    command's wait timer gains half the ATB's add a tick ($3AC8 / 2) until it reaches the command's wait x 256,
    //    the same rule as vanilla's (SnesAtbRules.WaitSeconds) on BNW's add and BNW's table. Jump's air time is its
    //    table entry, $70 (vanilla $E0). Palidor's riders gain a fixed $C8 a tick instead (C0/D990)
    //    toward their own $70 wait (C2/0B7D).
    //  * Who waits (as vanilla, SnesAtbRules.ChantOf): monsters and manipulated acts keep the game's (none);
    //    Jump's going up, Berserk/Muddle turns and Rage's auto turns act at once; BNW's Dance keeps the dancer under
    //    control (CommandRules.Dance), so a Dance is a chosen command with its wait, never an automatic one.
    public static class BnwAtb
    {
        public const int NormalK = 75, HasteK = 90, SlowK = 60, CharBias = 51, MonsterBias = 20;
        public const int JumpCommand = 30;   // the PR's Jump (bnw_data.json command_waits: vanilla 224, BNW 112)
        public const int PalidorLandingAbility = 104, PalidorWait = 0x70;
        const int PalidorPerTick = 0xC8;
        public static double PalidorSeconds => ((PalidorWait * 256 + PalidorPerTick - 1) / PalidorPerTick) / SnesAtbRules.TicksPerSecond;

        // the kit's SNES ATB math with BNW's numbers (one mod's plugin per game: a static setting is safe)
        public static void UseBnwNumbers()
        {
            SnesAtbRules.NormalK = NormalK;
            SnesAtbRules.HasteK = HasteK;
            SnesAtbRules.SlowK = SlowK;
            SnesAtbRules.CharBias = CharBias;
            SnesAtbRules.MonsterBias = MonsterBias;
            SnesAtbRules.MonsterBattleSpeed = false;
            SnesAtbRules.MonsterHalfMore = true;
        }

        public enum Wait
        {
            Game,      // the game's own chant stays (a monster's, a manipulated act's)
            Now,       // acts at once
            Timed,     // BNW's wait (`wait`, the table's value; 0 = at once)
            Unknown,   // a command BNW's table doesn't have: the game's chant stays
        }

        // What BNW waits before an act, from what the plugin reads off it: its first ability's type, its command, who
        // acts and how. `wait` = the SNES table value ($322C) for Timed.
        public static Wait WaitFor(CommandWaits table, int abilityType, int command, bool monster, bool manipulated,
                                   bool wild, bool rampage, bool autoDance, bool copied, out int wait)
        {
            wait = 0;
            if (abilityType == SnesAtbRules.LandingAbility)
            {
                wait = table.Commands.TryGetValue(JumpCommand, out var j) ? j.Bnw : 0x70;
                return Wait.Timed;
            }
            if (monster || manipulated) return Wait.Game;
            if (abilityType == SnesAtbRules.UpAtOnceAbility || wild || rampage || autoDance) return Wait.Now;
            if (abilityType == table.SummonAbilityType)
            {
                wait = table.SummonBnw;
                return Wait.Timed;
            }
            int cmd = SnesAtbRules.WaitCommand(command, copied);
            if (!table.Commands.TryGetValue(cmd, out var c)) return Wait.Unknown;
            wait = c.Bnw;
            return Wait.Timed;
        }

        // a character's wait in seconds of battle clock (UseBnwNumbers first)
        public static double Seconds(int wait, int speed, bool haste, bool slow) =>
            SnesAtbRules.WaitSeconds(wait, speed, false, 0, haste, slow);

        // nATB's hold after a pick: a command chosen from the menu queues the character's step back, an animation, so
        // $3A8F stays up (C1/953B MagicFunction1) and C2/1124 (`LDA $2F41 : ORA $3A8F`) skips the battle loop for
        // 24 frames: every timer stands still, the chooser's wait timer and every gauge alike, then the wait runs.
        // tools/snes_command_wait.py (BNW 3.0 FRC, Speed 30, $3AC8 379): Fight $10 ready 66-68 frames after the
        // wait was set, Item $10 66-68, Magic $20 110-112, Steal ($00) 26, SwdTech the same (snes_swdtech_charge.py);
        // under Quickfill Fight 46, the hold unchanged. Vanilla's Fight timer moves on the next frame. It is a stop of
        // the whole battle clock, so the PR holds time (SnesActionFreeze.HoldFor), not a longer wait.
        public const int PickHoldFrames = 24;
        public static double PickHoldSeconds => PickHoldFrames / (SnesAtbRules.TicksPerSecond * 2);

        // whether an act was chosen from the menu (a pick, which nATB holds time after): not a monster's or a
        // manipulated one, not Berserk/Muddle, Rage's or an automatic Dance, not Jump's landing (Jump's pick went up)
        public static bool Picked(int abilityType, bool monster, bool manipulated, bool wild, bool rampage, bool autoDance) =>
            !monster && !manipulated && !wild && !rampage && !autoDance && abilityType != SnesAtbRules.LandingAbility;

        // from the pick to the act ready, in real seconds: the hold, then the wait on the battle clock (x2 under Quickfill)
        public static double ReadySeconds(int wait, int speed, bool haste, bool slow, bool quickfill) =>
            PickHoldSeconds + Seconds(wait, speed, haste, slow) / (quickfill ? 2 : 1);
    }
}
