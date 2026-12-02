using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;


public static class SideRectUtility
{

    public static void LoadCycleData(Character_Trainable c,
        RectTransform cycleRect,
        scr_HoverableText cycle_total,
        scr_HoverableText cycle_current,
        scr_HoverableText cycle_ovum,
        scr_HoverableText cycle_fertility)
    {
        if (c.ReproTemplate != null && c.ReproCycle != null)
        {

            int currentCycleRemaining = -1;
            // cycle type
            // 
            cycleRect.gameObject.SetActive(true);

            cycle_total.SetText(LocalizeDictionary.QueryThenParse("charaDetail_panel_cycle_total")
                .Replace("$total$", $"{c.ReproTemplate.cycleThreshold}"));

            var title_tooltips = new List<string>();
            c.ReproCycle.GetReproTemplateTooltip(c, c.ReproTemplate, title_tooltips);
            cycle_total.SetExternalTooltip(String.Join("\n", title_tooltips));

            currentCycleRemaining = c.ReproCycle.CurrentCycleRemaining(c.ReproTemplate);
            cycle_current.SetText(LocalizeDictionary.QueryThenParse("charaDetail_panel_cycle_current")
                .Replace("$count$", currentCycleRemaining == -1 ? "-" : $"{currentCycleRemaining}"), false, currentCycleRemaining == -1 ? "charaDetail_panel_cycle_current_none" : "");

            var ovucount = c.ReproTemplate.ovulationQuantityAverage * c.ReproTemplate.fertility / c.ReproTemplate.ovulationQuantityAverage;

            cycle_ovum.SetText(LocalizeDictionary.QueryThenParse("charaDetail_panel_cycle_ovumCount")
                .Replace("$count$", $"{ovucount}"));

            cycle_fertility.SetText(LocalizeDictionary.QueryThenParse("charaDetail_panel_cycle_ovumFertility")
                .Replace("$fertility$", $"{c.ReproTemplate.fertilizationChance}"));
        }
        else
        {
            cycleRect.gameObject.SetActive(false);
        }
    }

    public static void LoadHistoryLogsData(Character_Trainable c,
        RectTransform parent,
        Func<scr_memoryDaySplit> addDaySplit,
        Func<scr_memoryBox> addMemoryBox
        )
    {
        DateTime current = scr_System_Time.current.getCurrentTime();
        DateTime lastTime = scr_System_Time.current.getCurrentTime();
        bool first = true;
        bool shorten = false;
        string lastString = Utility.GetRelativeDayString(current, lastTime);

        for (int i = c.Memory.Entries.Count - 1; i >= 0; i--)// Memory_Entry mem in chara.MemoryManager.entries)
        {
            var currEntry = c.Memory.Entries[i];
            if (currEntry.noDisplay) continue;
            if (shorten || (current - currEntry.FinalEndTime).Days >= 7)
            {
                shorten = true;
            }
            var last2 = Utility.GetRelativeDayString(current, currEntry.FinalEndTime);

            if (first || lastString != last2)
            {
                first = false;
                lastTime = currEntry.FinalEndTime;
                lastString = last2;
                var rect = addDaySplit.Invoke();// Instantiate(prefab_DaySplit);
                rect.selfRect.SetParent(parent, false);
                rect.text.SetText($"{lastString}");
            }
            //if (!chara.Memory.Entries[i].isValid) continue;
            scr_memoryBox line = addMemoryBox.Invoke();// Instantiate(prefab_MemoryEntry);
            line.gameObject.transform.SetParent(parent, false);
            c.Memory.Entries[i].Draw(line, shorten);
            //line.SetText(chara.MemoryManager.entries[i]);

            //if (entry.Tags.Count > 0) prefab_MemoryEntry.GetComponent<scr_HoverableText>().SetExternalTooltip("Relevant Tags: " + String.Join(" ", entry.Tags));
        }
    }

    public static void LoadBodyInternalData(
        Character_Trainable chara,
        //List<BodyInternal_Instance> listInternal,
        //Dictionary<int, BodyInternal_Instance> internalIndex,
        Func<scr_Panel_BodyDetail> addBodyDetail,
        Func<scr_panel_wombdata> addWombDetail
        )
    {

        var listInternal = new List<BodyInternal_Instance>();

        foreach (BodyPart_Instance b in chara.Body.Body)
        {
            foreach (BodyInternal_Instance i in b.internals)
            {
                //if (i != null && i.canBeFucked || i.canFuck)
                //{
                listInternal.Add(i);
                //}
            }
        }

        listInternal.Sort((x, y) => x.sortOrder.CompareTo(y.sortOrder));
        //int j = 0;
        foreach (BodyInternal_Instance i in listInternal)
        {
            //internalIndex.Add(j, i);

            var box = addBodyDetail.Invoke();
            box.InitializeWithArgument(i);

            //j++;
        }

        foreach (var womb in chara.wombs)
        {
            var box = addWombDetail.Invoke();// Instantiate(initSexRecords.prefab_panel_womb);
           // box.selfRect.SetParent(initSexRecords.HealthTab_Pregnancy, false);
            box.InitializeWithArgument(womb);
        }
    }


    public static void LoadScheduleData(Character_Trainable c,
        List<scr_ScheduleBox> boxes)
    {
        if (boxes == null && boxes.Count < 24) return;
        for (int i = 0; i < 24; i++)
        {
            scr_ScheduleBox box = boxes[i];
            if (box != null)
            {
                box.Refresh(c, null);
            }
        }
    }

    /// <summary>The button AddButton just appended to box (its last child) gets tooltip on hover.</summary>
    static bool SetLastTooltip(RectTransform box, string tooltip)
    {
        if (box.childCount < 1) return true;
        var hover = box.GetChild(box.childCount - 1).GetComponent<scr_HoverableText>();
        if (hover != null) hover.SetExternalTooltip(tooltip);
        return true;
    }

    public static void LoadEquipmentData(
        Character_Trainable chara, 
        scr_HoverableText description,
        Func<RectTransform> instantiate_gear, 
        Func<RectTransform, RectTransform> instantiate_equip,
        Func<RectTransform, string, bool,bool> AddText,
        Func<RectTransform, string, bool, bool> AddButton)
    {
        // every equipment button shows its item's tooltip on hover
        bool AddItem(RectTransform box, Item_Instance item, bool dim) => AddButton.Invoke(box, item.DisplayName, dim) && SetLastTooltip(box, item.Tooltip);

        bool safeMode = scr_System_CentralControl.current.isSafeMode;

        // appearance prose + exposed organs (all in x-ray / debug), Docs/Body/Plan_CharacterDescription.md
        var descLines = new List<string>();
        CharacterDescriptionUtility.BuildAppearance(chara, descLines);
        if (!safeMode) descLines.AddRange(chara.Body.BodyDescription);
        var desctext = string.Join("\n", descLines);

        // visible body traces per location (Docs/Body/Plan_BodyTraces.md), covered ones too in x-ray / debug mode
        bool seeCovered = scr_System_CampaignManager.current.XrayMode || scr_System_CampaignManager.current.DebugMode;
        var traceText = TraceUtility.BuildDescription(chara.Body, !seeCovered, out var traceTooltip);
        if (!string.IsNullOrEmpty(traceText)) desctext += "\n" + traceText;

        description.SetText(desctext);
        description.SetExternalTooltip(traceTooltip);

        foreach (BodyPart_Instance b in chara.Body.Body)
        {
            if (b.availableSlots.Count < 1) continue;
            RectTransform rect = instantiate_gear.Invoke();

            RectTransform childRect = rect.GetComponent<scr_BodyInstanceGears>().Instantiate(b.DisplayName);

            foreach (BodyPartEquipSlot slot in b.availableSlots)
            {
                RectTransform box = instantiate_equip.Invoke(childRect);

                if (slot != BodyPartEquipSlot.None) AddText.Invoke(box, LocalizeDictionary.QueryThenParse("equip_slot_" + Utility.GetEnumString(typeof(BodyPartEquipSlot), slot)), false);

                int score = b.GetSlotRevealingScore(slot, BodyEquipLayer.Skin);

                Item_Instance skin, inner, outer;

                if (!safeMode)
                {
                    if (score > 1
                        && !scr_System_CampaignManager.current.XrayMode
                        && !scr_System_CampaignManager.current.DebugMode) AddText.Invoke(box, "(" + score + ")", false);
                    else if (b.TryGetEquip(out skin, BodyEquipLayer.Skin, slot)) AddItem(box, skin, false);
                    else if (b.TryGetCover(out skin, BodyEquipLayer.Skin, slot)) AddItem(box, skin, true);
                    else AddText.Invoke(box, " - ", false);

                }

                if (b.TryGetEquip(out inner, BodyEquipLayer.Inner, slot)) AddItem(box, inner, false);
                else if (b.TryGetCover(out inner, BodyEquipLayer.Inner, slot)) AddItem(box, inner, true);
                else AddText.Invoke(box, " - ", false);

                if (b.TryGetEquip(out outer, BodyEquipLayer.Outer, slot)) AddItem(box, outer, false);
                else if (b.TryGetCover(out outer, BodyEquipLayer.Outer, slot)) AddItem(box, outer, true);
                else AddText.Invoke(box, " - ", false);


                /*int l = b.GetEquip(BodyEquipLayer.Shell, slot);
                if (l > 0) AddBox(buttonBox, box, scr_System_CampaignManager.current.FindItemInstanceByID(l).DisplayName);
                else AddBox(textBox, box, " - ");*/

            }

            if (safeMode) continue;

            foreach (BodyInternal_Instance ins in b.internals)
            {
                foreach (BodyPartEquipSlot slot in ins.availableSlots)
                {
                    bool hasEquip = false;
                    RectTransform box = instantiate_equip.Invoke(childRect);
                    box.SetParent(childRect, false);

                    if (slot != BodyPartEquipSlot.None) AddText.Invoke(box, LocalizeDictionary.QueryThenParse("equip_slot_" + Utility.GetEnumString(typeof(BodyPartEquipSlot), slot)), false);

                    int score = ins.GetRevealingScore(BodyEquipLayer.Skin);
                    bool xray = scr_System_CampaignManager.current.XrayMode;
                    Item_Instance skinEquip = null;
                    bool hasVisibleSkinEquip = ins.equipLayers.Contains(BodyEquipLayer.Skin)
                        && ins.TryGetEquip(out skinEquip, BodyEquipLayer.Skin, slot)
                        && chara.Body.IsOrganEquipmentVisible(skinEquip, ins, xray);
                    if (score > 1 && !xray && !hasVisibleSkinEquip)
                    {
                        AddText.Invoke(box, " " + score + " ", false);
                        AddText.Invoke(box, " " + score + " ", false);
                        //AddBox(textBox, box, " ??? ");
                    }
                    else
                    {
                        if (ins.equipLayers.Contains(BodyEquipLayer.Skin))
                        {
                            if (skinEquip != null && (score <= 1 || xray || hasVisibleSkinEquip))
                            {
                                hasEquip = true;
                                AddItem(box, skinEquip, false);
                            }
                            else
                            {
                                AddText.Invoke(box, " - ", false);
                            }
                        }
                        else AddText.Invoke(box, " ", false);

                        if (ins.equipLayers.Contains(BodyEquipLayer.Inner))
                        {
                            if (ins.TryGetEquip(out var equipped, BodyEquipLayer.Inner, slot))
                            {
                                hasEquip = true;
                                AddItem(box, equipped, false);
                            }
                            else
                            {
                                AddText.Invoke(box, " - ", false);
                            }
                        }
                        else AddText.Invoke(box, " ", false);

                        AddText.Invoke(box, " ", false);
                    }


                    if (!hasEquip) box.gameObject.SetActive(false);
                }
            }
        }
    }

}

