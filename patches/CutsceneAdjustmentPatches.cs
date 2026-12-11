using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using PhoA_AP_client.util;
using UnityEngine;

namespace PhoA_AP_client.patches;

[HarmonyPatch]
public class CutsceneAdjustmentPatches
{
    private class APCheckReplacement(int itemId, long apId, bool permaCheckOnExclusion)
    {
        public readonly int ItemId = itemId;
        public readonly long APid = apId;
        public readonly bool PermaCheckOnExclusion = permaCheckOnExclusion;
    }

    private static readonly Dictionary<string, APCheckReplacement[]> CheckReplacementsPerLevel = new()
    {
        { "p1_duri_forest_06", [new(30, 7676008, true)] },
        { "p1_museum", [new(25, 7676482, false)] },
    };

    private static readonly int[] LunarArtifactIds = [88, 92, 99, 100, 144, 145, 155, 156, 157, 158, 159, 160];

    // TODO: Edit level files in a way to handle the cutscene without interference of patches
    [HarmonyPatch(typeof(LevelBuildLogic), "_LoadLevel")]
    [HarmonyPostfix] // Patch to manipulate the slingshot cutscene
    private static void LoadLevelAnuriTempleEntrancePostfix(string new_level_name)
    {
        if (new_level_name.ToLower() != "p1_duri_forest_06") return;
        if (PT2.save_file.QL_EvaluateExpression("ITEM_HAVE,int_list(30)")) return;

        PT2.GIS_ProcessInstructions(
            "put,alex2,name(alex)+vec3(3/0/0)|put,alex,tmx(2/23)|override_npc_anim,alex2,alex_slingshot",
            Vector3.zero);
    }

    [HarmonyPatch(typeof(DirectorLogic), "IntroSetDifficultyLevel")]
    [HarmonyPrefix] // Patch to apply game state dependant options from AP at the start of the playthrough
    private static void IntroSetDifficultyLevelPrefix()
    {
        if (!APHelpers.IsConnectedToAP()) return;

        PT2.GIS_ProcessInstructions("FILE_MARK_SI,CH2_D1_GOT_WINE_QUEST,true", Vector3.zero);
        PT2.GIS_ProcessInstructions("FILE_MARK_SI,CH_2_A_MET_LISA,true", Vector3.zero);
        PT2.GIS_ProcessInstructions("FILE_MARK_SI,CH_2_B_MET_MAYOR,true", Vector3.zero);
        PT2.GIS_ProcessInstructions("FILE_MARK_SI,CH_2_C_LISA_ENLISTED,true", Vector3.zero);
        PT2.GIS_ProcessInstructions("FILE_MARK_SI,CH2_D2_GOT_ID_QUEST,true", Vector3.zero);
        PT2.GIS_ProcessInstructions("FILE_MARK_SI,CH2_E1_GOT_BOMB_QUEST,true", Vector3.zero);
        PT2.GIS_ProcessInstructions("FILE_MARK_SI,SAW_TOWER_ILLUSION,true", Vector3.zero);
        PT2.GIS_ProcessInstructions("FILE_MARK_SI,CH_3_LC_BART_DEBRIEF,true", Vector3.zero);
        PT2.GIS_ProcessInstructions("FILE_MARK_SI,MET_ASTRID,true", Vector3.zero);

        if (PhoaAPClient.APConnection.SessionContext.Login.SlotData.TryGetValue("franway_unlock_mode",
                out var franwayUnlockMode) && (long)franwayUnlockMode == 4)
            PT2.GIS_ProcessInstructions(
                "FILE_MARK_SI,WARP_OPEN_PANSELO,true|FILE_MARK_SI,WARP_OPEN_ATAI,true|FILE_MARK_SI,WARP_OPEN_CROP,true",
                Vector3.zero);

        if (PhoaAPClient.APConnection.SessionContext.Login.SlotData.TryGetValue("open_panselo_gates",
                out var openPanseloGates) && (long)openPanseloGates == 1)
            PT2.GIS_ProcessInstructions(
                "FILE_MARK_SI,PANSELO_GATE_W_OPENED,true|FILE_MARK_SI,PANSELO_GATE_E_OPENED,true", Vector3.zero);
    }

    [HarmonyPatch(typeof(SaveFile), "QL_EvaluateExpression")]
    [HarmonyPrefix] // Patch to alter evaluations depending on inventory state
    private static void QLEvaluateExpressionPrefix(ref string expression)
    {
        if (!CheckReplacementsPerLevel.TryGetValue(LevelBuildLogic.level_name, out var matchingLevels)) return;

        if (!APHelpers.IsConnectedToAP())
            PhoaAPClient.Logger.LogWarning(
                "This room was loaded while disconnected from the AP server. Wrong level state might be loaded");

        foreach (APCheckReplacement matchingLevel in matchingLevels)
        {
            if (!expression.Contains($"_HAVE,int_list({matchingLevel.ItemId})")) continue;

            long targetId = matchingLevel.APid;

            bool locationExcluded =
                !PhoaAPClient.APConnection.SessionContext.Session.Locations.AllLocations.Contains(targetId);
            bool locationChecked =
                PhoaAPClient.APConnection.SessionContext.Session.Locations.AllLocationsChecked.Contains(targetId);

            if (locationExcluded && !matchingLevel.PermaCheckOnExclusion) continue;

            expression = expression
                .Replace($"ITEM_HAVE,int_list({matchingLevel.ItemId})",
                    locationChecked || locationExcluded ? "ALWAYS_TRUE" : "ALWAYS_FALSE");
            expression = expression
                .Replace($"ITEM_DONT_HAVE,int_list({matchingLevel.ItemId})",
                    locationChecked || locationExcluded ? "ALWAYS_FALSE" : "ALWAYS_TRUE");
        }
    }

    [HarmonyPatch(typeof(SaveFile), "SellToolEquippedItem")]
    [HarmonyPrefix] // Patch to remove lunar artifact from inventory when selling to Astrid
    private static void SellToolEquippedItemPrefix(SaveFile __instance)
    {
        if (LevelBuildLogic.level_name != "p1_museum") return;
        if (!LunarArtifactIds.Contains(__instance.tool_hud_ID)) return;
        PT2.GIS_ProcessInstructions($"ITEM_remove,{__instance.tool_hud_ID},1", Vector3.zero);
    }

    [HarmonyPatch(typeof(DirectorLogic), "StartCommand")]
    [HarmonyPrefix] // Patch to remove save message canceling movement
    private static bool StartCommandCancelSaveTextPrefix(int speech_id)
    {
        return speech_id != 155;
    }

    [HarmonyPatch(typeof(SaveCircleLogic), "InformStringEvent")]
    [HarmonyPostfix] // Patch to add replacement message when saving
    private static void InformStringEventPostfix(string message)
    {
        if (message == "fx2")
            PT2.display_messages.DisplayMessage("Game saved!", DisplayMessagesLogic.MSG_TYPE.GALE_PLUS_STATUS);
    }

    [HarmonyPatch(typeof(PT2), "_GIS_HandleDisplaySmallMsg")]
    [HarmonyPrefix] // Patch to remove the 'Keycard used' message when using Master Keycard
    private static bool GISHandleDisplaySmallMsgPrefix(string[] args)
    {
        if (args[1] != "USED_ITEM" ||
            args[3] != "USED_INVENTORY" ||
            !(args[2] == "item/119" || args[2] == "item/120" || args[2] == "item/121")) return true;

        return PhoaAPClient.APConnection.SessionContext.Login.SlotData.TryGetValue("bundle_keycards",
            out var bundleGuardKeys) && (long)bundleGuardKeys == 0;
    }
}