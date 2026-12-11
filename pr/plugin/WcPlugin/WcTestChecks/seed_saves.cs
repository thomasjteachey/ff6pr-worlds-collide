// The seedsaves test (2026-12-11, issue 13): each seed its own save list. Needs savesandbox=<copy of a save
// folder> (it writes there), seed= and seed2=. At the title: the flat WorldsCollide_* saves were sorted into
// WorldsCollide/<list>/ folders, each with a system_slot; the game lists the current list's saves. Then seed A
// made: an empty list; a save in it lands in A's folder; seed B made: empty again, a save there too;
// Delete A takes its saves; no seed shows the default list again; B's save loads from B's folder.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Last.Management;
using PrKit;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        static bool SeedSavesRun => req != null && req.GetValueOrDefault("seedsaves", "0") == "1";

        static List<(float, Func<bool>)> SeedSavesPlan()
        {
            var steps = new List<(float, Func<bool>)>();   // becomes the run's plan: the steps below insert into it
            SaveSlotData donor = null;
            int baseCount = -1;
            string a = null, b = null;

            int Listed()
            {
                var mgr = SaveSlotManager.Instance();
                int n = mgr.SaveSlotDataList.ToArray().Count(sd => sd != null && !string.IsNullOrEmpty(sd.TimeStamp));
                if (!string.IsNullOrEmpty(mgr.AutoSlot?.TimeStamp)) n++;
                if (!string.IsNullOrEmpty(mgr.SuspendedSlot?.TimeStamp)) n++;
                return n;
            }
            bool Has20() => !string.IsNullOrEmpty(SaveSlotManager.Instance().GetTargetSaveSlotData(20)?.TimeStamp);
            string Slot20(string list) => Path.Combine(ModSaves.ListDir(list), ModSaves.FileName("slot20.sav"));

            // a generated seed applied (WcScreen applies it on the title), then its list read
            Func<bool> WaitApplied(string key, Action<string> got, Func<bool> next)
            {
                int polls = 0;
                Func<bool> wait = null;
                wait = () =>
                {
                    var id = made.LastOrDefault();
                    if ((WcGenerator.Running || WcSeeds.Active?.Id != id) && ++polls < 150) { plan.Insert(0, (1f, wait)); return true; }
                    Check(WcSeeds.Active?.Id == id, $"seedsaves: {key} {id} generated and applied ({WcSeeds.LastApply})");
                    if (WcSeeds.Active?.Id != id) return false;
                    got(id);
                    plan.Insert(0, (2f, next));   // CreateSlotList reads the slots
                    return true;
                };
                return wait;
            }

            // save the donor's game into slot 20 of the current list (the game's own Save: the file name
            // comes from the data's Id), and the list's system_slot
            void SaveDonor(string list)
            {
                var mgr = SaveSlotManager.Instance();
                int was = donor.Id;
                donor.Id = 20;
                try { mgr.Save(20, donor); mgr.SaveSlot(); }
                finally { donor.Id = was; }
                Check(File.Exists(Slot20(list)) && ModSaves.CountSaves(list) == 1,
                      $"seedsaves: a save in {list} lands in its folder ({ModSaves.CountSaves(list)} saves there)");
            }

            steps.Add((1f, () =>
            {
                Check(!string.IsNullOrEmpty(ModSaves.Sandbox), $"seedsaves: a save sandbox ({ModSaves.Sandbox ?? "none: the run needs savesandbox="})");
                if (string.IsNullOrEmpty(ModSaves.Sandbox)) return false;
                var mod = ModSaves.ModFolder();
                var lists = Directory.Exists(mod) ? Directory.GetDirectories(mod).Select(Path.GetFileName).ToList() : new List<string>();
                foreach (var l in lists)
                    Plugin.L.LogInfo($"[wc test] seedsaves: list {l}: {ModSaves.CountSaves(l)} saves, system_slot {File.Exists(Path.Combine(mod, l, ModSaves.FileName("system_slot.sav")))}");
                Check(lists.Contains(ModSaves.DefaultList), $"seedsaves: {mod} has the default list ({string.Join(", ", lists)})");
                Check(lists.All(l => ModSaves.CountSaves(l) == 0 || File.Exists(Path.Combine(mod, l, ModSaves.FileName("system_slot.sav")))),
                      "seedsaves: every list with saves has a system_slot");
                var current = WcSeeds.Active?.Id ?? ModSaves.DefaultList;
                baseCount = ModSaves.CountSaves(current);
                Check(Listed() == baseCount, $"seedsaves: the game lists the current list's saves ({current}: {Listed()} listed, {baseCount} in its folder)");
                donor = SaveSlotManager.Instance().GetLatestSaveSlotData(false, false);
                Check(donor != null, $"seedsaves: a save to copy from ({donor?.Id})");
                if (donor == null) return false;
                Generate("seed");
                plan.Insert(0, (1f, WaitApplied("seed", id => a = id, () =>
                {
                    Check(Listed() == 0 && !SaveSlotManager.Instance().IsSaveExist(), $"seedsaves: seed A's list starts empty ({Listed()} listed)");
                    SaveDonor(a);
                    ModSaves.SwitchList();   // Save(slot, data) writes the file only: the list as the title reads it
                    plan.Insert(0, (2f, () =>
                    {
                    Check(Has20(), "seedsaves: the game lists A's new save");
                    Generate("seed2");
                    plan.Insert(0, (1f, WaitApplied("seed2", id => b = id, () =>
                    {
                        Check(Listed() == 0 && !Has20(), $"seedsaves: seed B's list starts empty ({Listed()} listed)");
                        SaveDonor(b);
                        var first = WcSeeds.Load(a);
                        var err = WcSeeds.Delete(first);
                        Check(err == null && !Directory.Exists(first?.Dir) && !Directory.Exists(ModSaves.ListDir(a)) && File.Exists(Slot20(b)),
                              $"seedsaves: Delete seed A takes its saves, B's stay ({err ?? "deleted"})");
                        var verr = WcSeeds.Apply(null);
                        plan.Insert(0, (2f, () =>
                        {
                            Check(verr == null && Listed() == ModSaves.CountSaves(ModSaves.DefaultList),
                                  $"seedsaves: no seed lists the default list again ({Listed()} listed, {ModSaves.CountSaves(ModSaves.DefaultList)} there)");
                            var berr = WcSeeds.Apply(WcSeeds.Load(b));
                            plan.Insert(0, (2f, () =>
                            {
                                Check(berr == null && Listed() == 1 && Has20(), $"seedsaves: back on seed B, its one save listed ({Listed()})");
                                var slot = SaveSlotManager.Instance().GetTargetSaveSlotData(20);
                                loadedSlotData = slot;
                                var why = ModSaves.LoadAtTitle(slot);
                                Check(why == null, $"seedsaves: loading B's save: {why ?? "started"}");
                                if (why != null) return false;
                                int polls = 0;
                                Func<bool> loaded = null;
                                loaded = () =>
                                {
                                    var ready = SaveRoster.Current;
                                    if (ready == null && ++polls < 60) { plan.Insert(0, (1f, loaded)); return true; }
                                    Check(ready != null && ready.Value.Field.MapId == ModSaves.MapId(slot),
                                          $"seedsaves: B's save loaded from its folder (map {ready?.Field.MapId}, saved on {ModSaves.MapId(slot)})");
                                    return false;
                                };
                                plan.Insert(0, (2f, loaded));
                                return true;
                            }));
                            return true;
                        }));
                        return true;
                    })));
                    return true;
                    }));
                    return true;
                })));
                return true;
            }));
            return steps;
        }
    }
}
