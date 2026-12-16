using HarmonyLib;
using Last.Defaine;
using Last.Entity.Field;
using Last.Management;
using Last.Map;
using PrKit;
using UnityEngine;

namespace BraveNewWorld.PR
{
    static class FieldMoveProbe
    {
        static string label = "idle";
        static int moves, entries, heals;

        internal static void Register(Harmony harmony)
        {
            Hooks.Patch(harmony, typeof(FieldController), nameof(FieldController.OnPlayerMoveFinished),
                typeof(FieldMoveProbe), postfix: nameof(AfterMoveFinished),
                args: new[] { typeof(FieldEntity) });
            FieldCellEntry.Observe(harmony, Entered);
            Harness.Register("cellprobe", Run, "cellprobe reset <label> | report | route <x> <y> [<x> <y>...]");
        }

        static string SceneState() => Last.Management.SceneManager.Instance?.GetCurrentSubSceneManager()
            ?.TryCast<SubSceneManagerMainGame>()?.GetCurrentState().ToString() ?? "none";

        static string Cell(FieldController field, FieldEntity entity)
        {
            if (field == null || entity == null) return "-";
            var cell = field.ConvertWorldPositionToCellPosition(entity.transform.position);
            return $"{Mathf.RoundToInt(cell.x)},{Mathf.RoundToInt(cell.y)}";
        }

        public static void AfterMoveFinished(FieldController __instance, FieldEntity __0)
        {
            if (!BnwGate.Active) return;
            if (label == "idle") return;
            moves++;
            Plugin.L.LogInfo($"[cell probe] {label}: raw {moves} cell {Cell(__instance, __0)} " +
                $"player {__0?.Pointer == __instance.player?.Pointer} state {SceneState()}/{MapScripts.Busy}");
        }

        static void Entered((int MapId, int Revision, Vector2Int From, Vector2Int To, bool CanContinue) step)
        {
            if (!BnwGate.Active) return;
            if (label == "idle") return;
            entries++;
            Plugin.L.LogInfo($"[cell probe] {label}: entry {entries} {step.From.x},{step.From.y} -> {step.To.x},{step.To.y} " +
                $"next {step.CanContinue} state {SceneState()}/{MapScripts.Busy}");
        }

        static string Run(string[] args)
        {
            if (args.Length == 2 && args[0] == "reset")
            {
                label = args[1];
                moves = 0;
                entries = 0;
                heals = RecoveryPoints.Heals;
            }
            var field = FieldMaps.Controller;
            var player = field?.player;
            if (args.Length >= 3 && args[0] == "route" && args.Length % 2 == 1 && player != null)
            {
                var route = new Il2CppSystem.Collections.Generic.List<Vector3>();
                for (int i = 1; i < args.Length; i += 2)
                {
                    if (!int.TryParse(args[i], out int x) || !int.TryParse(args[i + 1], out int y))
                        return "error: route requires cell coordinates";
                    var pos = field.ConvertCellPositionToWorldPosition(new Vector3(x, y, 0));
                    pos.z = player.transform.position.z;
                    route.Add(pos);
                }
                var speed = new Il2CppSystem.Nullable<FieldEntityConstants.FieldSpriteSpeedID>(FieldEntityConstants.FieldSpriteSpeedID.FieldPlayer);
                int count = route.Count;
                player.MoveTo(route, speed, "", false);
                return $"cell probe: route queued {count}";
            }
            if (args.Length == 0 || (args[0] != "reset" && args[0] != "report"))
                return "error: cellprobe reset <label> | report | route <x> <y> [<x> <y>...]";
            return $"cell probe {label}: raw {moves} entries {entries} heals {RecoveryPoints.Heals - heals} " +
                $"map {UserDataManager.Instance()?.CurrentMapId ?? 0} cell {Cell(field, player)} state {SceneState()}";
        }
    }
}
