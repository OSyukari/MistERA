using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Launches the face-to-face DialogueGreeting event when talking to an in-room target
/// from scr_panel_COMmanager, resolves the fetched DialogueGreeting_* kojo (or non-responsive
/// status line), and opens Canvas_ChangeRel (scr_menu_changeRel) with greetingMSG populated.
/// </summary>
public static class DialogueGreetingUtility
{
    public const string EventID_DialogueGreeting = "DialogueGreeting";
    public const string Callback_OpenFaceToFaceDialogue = "openFaceToFaceDialogue";
    public const string AppendKey_DialogueGreeting = "dialogueGreeting";
    public const string AppendKey_DialogueGreetingKey = "dialogueGreetingKey";

    /// <summary>
    /// Runs the DialogueGreeting event synchronously to fetch the target's face-to-face greeting
    /// (or localized non-responsive status line) and opens Canvas_ChangeRel.
    /// Falls back to opening Canvas_ChangeRel with an empty greeting if the event cannot run.
    /// </summary>
    public static bool TryStartFaceToFaceDialogue(scr_panel_COMmanager parent, Character_Trainable player, Character_Trainable target)
    {
        if (parent == null || player == null || target == null || player == target) return false;

        var handler = scr_UpdateHandler.current?.EventHandler;
        var ev = new EventInstance(player, EventID_DialogueGreeting, "", forbidGeneration: true);
        if (handler == null || !ev.isValid)
        {
            Debug.LogWarning($"DialogueGreetingUtility.TryStartFaceToFaceDialogue: event '{EventID_DialogueGreeting}' unavailable; opening Canvas_ChangeRel without greeting");
            return OpenFaceToFaceDialogueCanvas(parent, player, target, "");
        }

        bool opened = false;
        ev.Targets["target"] = new List<Character_Trainable> { target };
        ev.FunctionCalls[Callback_OpenFaceToFaceDialogue] = new List<Action>
        {
            () =>
            {
                string greeting = ResolveGreetingLine(ev);
                opened = OpenFaceToFaceDialogueCanvas(parent, player, target, greeting);
                if (opened && !target.isSleeping && !target.Stats.isConsciousnessUnconscious && !target.isTimeStopped)
                {
                    target.Relationships?.MarkDailyGreeted(player);
                    player.Relationships?.MarkDailyGreeted(target);
                }
            }
        };

        if (!handler.StartEvent(ev, false))
        {
            Debug.LogWarning($"DialogueGreetingUtility.TryStartFaceToFaceDialogue: event '{EventID_DialogueGreeting}' rejected on start; opening Canvas_ChangeRel without greeting");
            return OpenFaceToFaceDialogueCanvas(parent, player, target, "");
        }

        handler.Run();

        if (!opened)
        {
            opened = OpenFaceToFaceDialogueCanvas(parent, player, target, "");
        }

        return opened;
    }

    static string ResolveGreetingLine(EventInstance ev)
    {
        if (ev == null || ev.AppendStrings == null) return "";

        if (ev.AppendStrings.TryGetValue(AppendKey_DialogueGreeting, out var lines) && lines != null && lines.Count > 0)
        {
            return string.Join("\n", lines);
        }

        if (ev.AppendStrings.TryGetValue(AppendKey_DialogueGreetingKey, out var keys) && keys != null && keys.Count > 0)
        {
            var resolved = new List<string>(keys.Count);
            for (int i = 0; i < keys.Count; i++)
            {
                if (string.IsNullOrEmpty(keys[i])) continue;
                string localized = LocalizeDictionary.QueryThenParse(keys[i]);
                resolved.Add(UtilityEX.ParseEventEntry(ev, localized));
            }
            if (resolved.Count > 0) return string.Join("\n", resolved);
        }

        return "";
    }

    /// <summary>
    /// Opens Canvas_ChangeRel (scr_menu_changeRel) in face-to-face mode with greetingLine injected into greetingMSG.
    /// </summary>
    public static bool OpenFaceToFaceDialogueCanvas(scr_panel_COMmanager parent, Character_Trainable player, Character_Trainable target, string greetingLine)
    {
        var sm = scr_System_SceneManager.current;
        if (parent == null || parent.prefab_ChangeRel == null || sm == null || player == null || target == null) return false;

        var rect = sm.LoadCanvasIntoScene(parent, parent.prefab_ChangeRel);
        if (rect == null) return false;

        var detail = rect.GetComponent<scr_menu_changeRel>();
        if (detail == null) return false;

        detail.InitializeWithArgument(target, player, greetingLine ?? "");
        return true;
    }
}
