using Newtonsoft.Json;
using System;
using System.Buffers.Text;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class scr_Canvas_Console : scr_Menu, IPointerClickHandler
{

    public CanvasGroup selfCanvas, parentCanvas;
    public int consoleCount;

    public scr_HoverableText targetName, baseID, targetCurrentJob, targetparty;
    public scr_HoverableText currentRoom;
    public scr_HoverableText blacklist;

    public scr_HoverableText portrait_neutral, portrait_active, portrait_combat;

    public scr_HoverableText storedCommand;

    protected void Update()
    {
        if (scr_System_CentralControl.current.isSafeMode) return;
        if (Input.GetKeyDown(KeyCode.BackQuote) )
        {
            ToggleDisplay();
        }

        if ((Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.DownArrow)) && scr_System_CentralControl.current.allusedConsoleCommands.Count > 0)
        {
            if (Input.GetKeyDown(KeyCode.UpArrow))
            {
                consoleCount = Math.Min(consoleCount + 1, scr_System_CentralControl.current.allusedConsoleCommands.Count);
                if(consoleCount > 0) consoleInput.text = scr_System_CentralControl.current.allusedConsoleCommands[consoleCount - 1];
            }else if (Input.GetKeyDown(KeyCode.DownArrow))
            {
                consoleCount = Math.Max(consoleCount - 1, 1);
                if (consoleCount > 0) consoleInput.text = scr_System_CentralControl.current.allusedConsoleCommands[consoleCount - 1];
            }
            consoleInput.caretPosition = consoleInput.text.Length;
        }
    }

    protected void ToggleDisplay(bool turnOff = false)
    {
        if (turnOff || selfCanvas.interactable)
        {
            selfCanvas.interactable = false;
            selfCanvas.alpha = 0;
            selfCanvas.blocksRaycasts = false;
            consoleInput.text = string.Empty;

           // parentCanvas.interactable = false;
            //parentCanvas.alpha = 0;
           // parentCanvas.blocksRaycasts = false;
            scr_System_CampaignManager.current.UpdateScene();
        }
        else
        {
            selfCanvas.interactable = true;
            selfCanvas.alpha = 1;
            selfCanvas.blocksRaycasts = true;
            consoleInput.text = string.Empty;
            ActivateUI();
        }
    }

    protected override void Awake()
    {
        base.Awake();
    }

    public override void Initialize()
    {
        base.Initialize();


        foreach (scr_SelectableText button in GetComponentsInChildren<scr_SelectableText>(true))
        {
            // Debug.Log("Button " + button + " " + button.optionID);
            switch (button.optionID)
            {
                case 1000: button.Initialize(this, new Button_StoreCommand(this)); break;
                case 1001: button.Initialize(this, new Button_LoadCommand(this)); break;
                default: break;
            }
            if (button.optionID != -1)
            {
                buttonsByID.Add(button.optionID, button);
                validatorsByID.Add(button.optionID, button.Validator);
            }

        }

        foreach(var str in validConsoleCommands) MakeCommandButton(str, rect_validConsoleCommands);

        if (!scr_System_CentralControl.current.isSafeMode)
        {
            foreach (var str in devConsoleCommands) MakeCommandButton(str, rect_nsfwConsoleCommands);
        }

#if UNITY_EDITOR
        foreach (var str in editorConsoleCommands) MakeCommandButton(str, rect_editorConsoleCommands);
#endif

        ValidateAll();

        // consoleCount = scr_System_CentralControl.current.allusedConsoleCommands.Count;
        // https://discussions.unity.com/t/submit-inputfield-when-enter-is-clicked/124549/8
    }


    public RectTransform rect_validConsoleCommands, rect_nsfwConsoleCommands, rect_editorConsoleCommands;
    public consoleEntry consolebtnprefab;
    protected void MakeCommandButton(string s, RectTransform rect)
    {
        var btn = Instantiate(consolebtnprefab);
        btn.selfRect.SetParent(rect);

        btn.selfButton.Initialize(this, new ButtonValidator_ConsoleButton(this, btn.selfButton, s));
        btn.selfButton.SetText(s);
        btn.selfButton.optionID = AssertUniqueHash(btn.selfButton.GetHashCode());
        buttonsByID.Add(btn.selfButton.optionID, btn.selfButton);
        validatorsByID.Add(btn.selfButton.optionID, btn.selfButton.Validator);

    }

    string[] validConsoleCommands = new string[]
    {
        "modstatderived",
        "modstatus",
        "statusrankup",
        "resetAllActorJobs",
        "spawnChara",
        "spawnResident",
        "addItemToChara",
        "addItemToFaction",
        "modkojovariable",
        "loadevent",
        "modexperience",
        "modrelationshipwith",
        "modpersonalityscore",
        "ingestItem",
        "ascii",
        "showQuestStages",
        "furnitureUnpack",
        "forceConscious",
        "advanceTime",
        "setCalendar",
        "regenBody",
        "restoreENST"
    };

    string[] devConsoleCommands = new string[]
    {
        "advReproCycle",
        "wombAddSpermByRef",
        "wombAddSpermByID",
        "ovulate",
        "forceBirth"
    };

    string[] editorConsoleCommands = new string[]
    {
        "debug_refuse_salary_payment",
        "debug_force_joinFaction_Agree",
        "debug_activityChanceMult",
        "debug_activityChanceAdd",
        "debug_activityChanceClear",
        "listallvalidbookings",
        "genFaction",
        "collectActorTags",
        "collectSceneTags",
        "collectScenePromptJson",
        "generateSceneImage",
        "remotecall",
        "dummymenu"
    };

    protected void ActivateUI()
    {
        consoleCount = 0;
        consoleInput.ActivateInputField();
        CurrentTarget = scr_System_CampaignManager.current.ConsoleTargetEX && scr_System_CampaignManager.current.CurrentTargetEX != null ? scr_System_CampaignManager.current.CurrentTargetEX : scr_System_CampaignManager.current.CurrentTarget;
        var room = scr_System_CampaignManager.current.Map.FindRoomByChara(CurrentTarget.RefID);// scr_System_CampaignManager.current.CurrentRoom;
        targetName.SetText("CurrentTarget: " + (CurrentTarget == null ? "null" : $"{CurrentTarget.RefID} {CurrentTarget.FullName}, isImprisoned {CurrentTarget.isImprisoned} isRestrained {CurrentTarget.isRestrained}"));
        
        baseID.SetText($"BaseID [{(CurrentTarget == null ? "null" :CurrentTarget.BaseID)}]");
        targetCurrentJob.SetText("CurrentJob: " + (CurrentTarget.CurrentJob == null ? "null" : CurrentTarget.CurrentJob.RefID + " " + CurrentTarget.CurrentJob.DisplayName + " " + (CurrentTarget.CurrentJob.ParentRoom == null ? "nullRoom" : CurrentTarget.CurrentJob.ParentRoom.RefID + " " + CurrentTarget.CurrentJob.ParentRoom.DisplayName)));

        targetparty.SetText($"CurrentParty {(CurrentTarget.FactionManager.CurrentParty == null ? "null" : CurrentTarget.FactionManager.CurrentParty.Job.RefID)}, LockedParty {(CurrentTarget.FactionManager.CurrentLockedParty == null ? "null" : CurrentTarget.FactionManager.CurrentLockedParty.Job.RefID)}, CurrentActive {(CurrentTarget.FactionManager.CurrentActiveParty == null ? "null" : CurrentTarget.FactionManager.CurrentActiveParty.Job.RefID)} isLocked {(CurrentTarget.FactionManager.isPartyLocked)}");

        currentRoom.SetText($"CurrentRoom: {(room == null ? "null" : $"{room.RefID} {room.DisplayName}, isPrison? {room.isRoomPrison} isPrivate? {room.isRoomPrivate}")}");

        portrait_neutral.SetText($"Neutral Portrait Tags [{(CurrentTarget == null ? "null" : String.Join(" ", CurrentTarget.PortraitManager.tags_neutral))}]");
        portrait_active.SetText($"Activity Portrait Tags [{(CurrentTarget == null ? "null" : String.Join(" ", CurrentTarget.PortraitManager.tags_active))}]");
        portrait_combat.SetText($"Combat Portrait Tags [{(CurrentTarget == null ? "null" : String.Join(" ", CurrentTarget.PortraitManager.tags_combat))}]");

        blacklist.SetText($"Blacklist: {CurrentTarget.Memory.PrintBlacklist()}");

        UpdateStoredCommandText();

        /*
        foreach(var c in ConsoleButtonList.GetComponentsInChildren<scr_HoverableText>())
        {
            c.SetText(c.replaceText);
        }*/
        ValidateAll();
    }



    [SerializeField] public Character_Trainable CurrentTarget = null;

    protected override void Start()
    {
        base.Start();

        ToggleDisplay(true);
    }

    public void ParseConsoleCommand(string command)
    {
        UtilityEX.ParseConsoleCommand(command);
        ToggleDisplay(true);
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        //if (consoleInput != null) consoleInput.onEndEdit.RemoveListener(ParseConsoleCommand);
    }

    protected void OnDisable()
    {
       // if (consoleInput != null) consoleInput.onEndEdit.RemoveListener(ParseConsoleCommand);
    }

    public override void Notify(int optionID)
    {
        //Debug.Log("Parent Notified ! [" + optionID + "]");
        ButtonValidator validator = validatorsByID[optionID];
        I_ButtonClickable button = validator as I_ButtonClickable;
        if (button != null)
        {
            button.OnClickButton();
        }
        else
        {
            switch (optionID)
            {
                default: break;
            }
        }
        ValidateAll();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        // if click outside box
        if (eventData.button == PointerEventData.InputButton.Right && UtilityEX.isClickBelowDragThreshold(eventData)) ToggleDisplay(true);
    }


    public InputField consoleInput;


    public class ButtonValidator_ConsoleButton : ButtonValidator, I_ButtonClickable
    {
        new scr_Canvas_Console parent;
        scr_SelectableText text;
        string command;
        public ButtonValidator_ConsoleButton(scr_Menu parent, scr_SelectableText text, string command) : base(parent)
        {
            this.parent = parent as scr_Canvas_Console;
            this.text = text;
            this.command = command;

            this.tooltip = LocalizeDictionary.QueryThenParse($"console_{command}_tooltip");
        }
        public override bool IsButtonValid()
        {
            return true;
        }
        public void OnClickButton()
        {
            parent.InsertCommand(command);
        }
    }

    public void InsertCommand(string command)
    {
        SetInputAndFocus(command + " ");
    }

    protected void SetInputAndFocus(string text)
    {
        consoleInput.text = text;
        consoleInput.ActivateInputField();
        StartCoroutine(MoveCaretToEndNextFrame());
    }

    protected void UpdateStoredCommandText()
    {
        if (storedCommand == null) return;
        storedCommand.SetText($"Stored: {scr_System_CentralControl.current.storedConsoleCommand}");
    }

    public class Button_StoreCommand : ButtonValidator, I_ButtonClickable
    {
        new scr_Canvas_Console parent;
        public Button_StoreCommand(scr_Canvas_Console parent) : base(parent)
        {
            this.parent = parent;
        }
        public override bool IsButtonValid()
        {
            return true;
        }
        public void OnClickButton()
        {
            scr_System_CentralControl.current.storedConsoleCommand = parent.consoleInput.text;
            parent.UpdateStoredCommandText();
            parent.SetInputAndFocus(parent.consoleInput.text);
        }
    }

    public class Button_LoadCommand : ButtonValidator, I_ButtonClickable
    {
        new scr_Canvas_Console parent;
        public Button_LoadCommand(scr_Canvas_Console parent) : base(parent)
        {
            this.parent = parent;
        }
        public override bool IsButtonValid()
        {
            return !string.IsNullOrEmpty(scr_System_CentralControl.current.storedConsoleCommand);
        }
        public void OnClickButton()
        {
            parent.SetInputAndFocus(scr_System_CentralControl.current.storedConsoleCommand);
        }
    }

    // ActivateInputField focuses during LateUpdate and selects all text (onFocusSelectAll),
    // so the caret has to be moved to the end on the following frame or typing would replace the command
    IEnumerator MoveCaretToEndNextFrame()
    {
        yield return null;
        consoleInput.MoveTextEnd(false);
    }

}
