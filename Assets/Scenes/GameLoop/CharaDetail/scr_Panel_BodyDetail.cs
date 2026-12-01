using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using UnityEngine.UI;
using System;

public class scr_Panel_BodyDetail : MonoBehaviour
{
    int ownerRefID;
    string bodyBaseID;
    string internalBaseID;

    public int imageSize = 75;
    public RectTransform selfRect;

    BodyInternal_Instance instance;
    public Image selfImage;
    scr_Menu_CharaDetail parent;

    public LayoutElement layout;

    protected void Awake()
    {
        selfImage.color = scr_System_CentralControl.current.DisplaySetting.BackgroundColor_Transparent.Color;
    }
    public void InitializeWithArgument(BodyInternal_Instance inst)
    {
        this.instance = inst;

        //boxName.text = "Body Part: "+instance.DisplayName;
        boxName.text = instance.DisplayName;

        // INCREASE SCROLL SPEED

        
        if (instance.canFuck)
        {
            boxDepth.gameObject.SetActive(true);
            boxDepth.text = "Length [" + instance.Depth.ToString("N1") + "]";

        }
        else if (instance.canBeFucked)
        {
            boxDepth.gameObject.SetActive(true);
            boxDepth.text = "Depth " + instance.Rank_Depth + "[" + (instance.Depth != 0 ? instance.Depth.ToString("N1")+"/"+instance.MaxDepth.ToString("N1") : " - ") + "]";
        }
        else
        {
            boxDepth.gameObject.SetActive(false);
        }

        var size = instance.SizeTrait;
        var sizestring = size == null || !size.isDisplayable ? "" : size.displaynameFull;
        if (instance.canFuck) sizestring += (sizestring.Length > 0 ? " " : "") + instance.Size.ToString("N1");
        else if (instance.canBeFucked) sizestring += (sizestring.Length > 0 ? " " : "") + instance.Rank_Size + "[" + (instance.Size != 0 ? instance.Size.ToString("N1") + "/" + instance.MaxSize.ToString("N1") : " - ") + "]";

        var sizeTooltip = size?.tooltip ?? "";
        if (!String.IsNullOrEmpty(instance.Base.lubricationStatID))
        {
            sizestring += (sizestring.Length > 0 ? " | " : "") + LocalizeDictionary.QueryThenParse("ui_bodyLubrication_value")
                .Replace("$value$", instance.EffectiveLubrication.ToString("N1"));
            var lubricationTooltip = LocalizeDictionary.QueryThenParse("ui_bodyLubrication_breakdown")
                .Replace("$derived$", instance.DerivedLubrication.ToString("N1"))
                .Replace("$liquid$", instance.ContainedLiquidLubricationBonus.ToString("N1"))
                .Replace("$amount$", instance.CurrentlyContainedLiquid.ToString("N1"))
                .Replace("$stat$", LocalizeDictionary.QueryThenParse(instance.Base.lubricationStatID));
            sizeTooltip += (sizeTooltip.Length > 0 ? "\n\n" : "") + lubricationTooltip;
        }

        if (sizestring.Length > 0) 
        {
            boxSize.gameObject.SetActive(true);
            boxSize.SetText($"Size: {sizestring}");
            boxSize.SetExternalTooltip(sizeTooltip);
        }
        else boxSize.gameObject.SetActive(false);

        var sensitivityTrait = instance.Owner.Stats.GetTraitByGroupID($"trait_Sensitivity_{instance.traitID}");
        if (sensitivityTrait == null) boxSensitivity.gameObject.SetActive(false);
        else
        {
            boxSensitivity.gameObject.SetActive(true);
            boxSensitivity.SetText(sensitivityTrait.displaynameFull, false, sensitivityTrait.TooltipID);
        }

        instance.Draw_FirstExperience(firstExp);
        instance.Draw_LastExperience(lastExp);


        if (instance.canContain && instance.volume_capacity > 0.01f)
        {
            float totalVolume = 0;
            List<string> volumeTooltip = new List<string>();

            foreach (var i in instance.Contains)
            {
                volumeTooltip.Add($"name [{i.DisplayName}] amount [{i.Comp_Ingestible.amount.ToString("N1")}]");
                totalVolume += i.Comp_Ingestible.amount;
            }


            boxVolume.SetText($"Content: {totalVolume.ToString("N1")}ml / {instance.VolumeCapacity.ToString("N0")}ml|{instance.VisiblyExpandedCapacity.ToString("N0")}ml|{instance.MaxCapacity.ToString("N0")}ml");
            if (volumeTooltip.Count > 0) boxVolume.SetExternalTooltip(String.Join("\n", volumeTooltip));
        }
        else if (instance.canCum)
        {
            boxVolume.SetText($"Cum Amount: {instance.CumVolume.ToString("N1")}ml");
            boxVolume.SetExternalTooltip($"volume_capacity {instance.volume_capacity} | height {instance.Owner.Body.Height} / 100 * weight {instance.Owner.Body.Weight} * volumeRatio {instance.Base.volumeRatio}");
        }
        else
        {
            boxVolume.gameObject.SetActive(false);
        }

        //this.mostExp.gameObject.SetActive(false);

        // items worn on this organ (piercings...): listed here, each item's tooltip and the organ's combined effects on hover
        var descLines = new List<string>();
        var descTooltip = new List<string>();
        var worn = new List<Item_Instance>();
        instance.GetWornItems(worn);
        if (worn.Count > 0)
        {
            var names = new List<string>(worn.Count);
            foreach (var item in worn)
            {
                names.Add(item.DisplayName);
                descTooltip.Add($"{item.DisplayName}\n{item.Tooltip}");
            }
            descLines.Add(LocalizeDictionary.QueryThenParse("bodyInternal_tooltip_equipped").Replace("$items$", String.Join(", ", names)));
            var effects = new List<string>();
            instance.DescribeOrganStats(effects);
            if (effects.Count > 0)
                descTooltip.Add(LocalizeDictionary.QueryThenParse("bodyInternal_tooltip_organMods").Replace("$mods$", String.Join(", ", effects)));
        }
        if (instance.womb != null) descLines.Add(instance.womb.debugTooltip);

        if (descLines.Count > 0)
        {
            description.gameObject.SetActive(true);
            description.SetText(String.Join("\n", descLines));
            description.SetExternalTooltip(String.Join("\n\n", descTooltip));
        }
        else
        {

            description.gameObject.SetActive(false);
        }

        imagepath = instance.Image;
    }

    string imagepath = "";

    protected void Start()
    {
        if (imagepath != "")
        {
            layout.minHeight = imageSize + 5 + 5;
            imageAnchor.gameObject.SetActive(true);
            if (co != null)
            {
                StopCoroutine(co);
                co = null;
            }
            co = StartCoroutine(loadImage(imagepath));
        }
        else
        {
            if (co != null)
            {
                StopCoroutine(co);
                co = null;
            }
            layout.minHeight = 0;
            imageAnchor.gameObject.SetActive(false);
            textRect.sizeDelta = new Vector2(textRect.sizeDelta.x + imageSize, textRect.sizeDelta.y);
        }
    }

    Coroutine co;

    public IEnumerator loadImage(string a)
    {
        if (scr_System_CentralControl.current.GetSprite(a, out var sprite))
        {
            image.sprite = sprite;
        }
        else
        {
            Texture2D loaded = null;
            yield return AssetsLoader.LoadTextureCoroutine(a, texture => loaded = texture);
            image.sprite = scr_System_CentralControl.current.MakeSprite(a, loaded);
        }
    }

    public RectTransform imageAnchor;
    public Image image;
    public RectTransform textRect;


    public TMP_Text boxName,  boxDepth;
    public scr_HoverableText boxSize,  boxSensitivity;
    public scr_HoverableText boxVolume;
    public scr_HoverableText description;

    public scr_HoverableText firstExp, lastExp;
}
