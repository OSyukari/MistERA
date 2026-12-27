using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using UnityEngine.UI;
using System.Text;

// https://stackoverflow.com/questions/10967786/how-to-encode-and-decode-broken-chinese-unicode-characters
public class scr_tooltip : MonoBehaviour
{
    Encoding Windows1252 = Encoding.GetEncoding("Windows-1252");
    Encoding Utf8 = Encoding.UTF8;


    TMP_Text text;
    RectTransform rectTransform;
    // Start is called before the first frame update
    void Start()
    {
        text = GetComponentInChildren<TMP_Text>();
        rectTransform = GetComponent<RectTransform>();
    }

    private void Update()
    {
        if (text.text == null || text.text.Length < 1)
        {
            this.enabled = false;
        }
        else
        {
            this.enabled = true;
        }
    }


    float x_offset, y_offset;
    int anchor_x, anchor_y;
    public void EnableTooltip(string content)
    {

        text.text = content;
        //text.text = Utf8.GetString(Windows1252.GetBytes(content));

        LayoutRebuilder.ForceRebuildLayoutImmediate(text.rectTransform);
        var rootCanvas = GetComponentInParent<Canvas>()?.rootCanvas;
        float scaleFactor = (rootCanvas != null && rootCanvas.scaleFactor > 0f) ? rootCanvas.scaleFactor : 1f;
        x_offset = 15.0f * scaleFactor;
        y_offset = -15.0f * scaleFactor;
        anchor_x = 0;
        anchor_y = 1;

        while (Screen.width < text.preferredWidth * scaleFactor && text.fontSize > 8)
        {
            text.fontSize -= 1;
        }
        while (Screen.height < text.preferredHeight * scaleFactor && text.fontSize > 8)
        {
            text.fontSize -= 1;
        }

        float prefWidthPx = text.preferredWidth * scaleFactor;
        float prefHeightPx = text.preferredHeight * scaleFactor;

        float i = Screen.width - prefWidthPx - (Input.mousePosition.x + x_offset);
        if (i < 0)
        {
            x_offset += i;
        }

        float j = (Input.mousePosition.y + y_offset) - prefHeightPx;
        if (j < 0)
        {
            y_offset -= j;
        }

        Vector3 targetPos = Input.mousePosition + new Vector3(x_offset, y_offset);
        targetPos.x = Mathf.Clamp(targetPos.x, 0f, Mathf.Max(0f, Screen.width - prefWidthPx));
        targetPos.y = Mathf.Clamp(targetPos.y, prefHeightPx, Screen.height);
        rectTransform.position = targetPos;
        rectTransform.anchorMin = new Vector2(anchor_x, anchor_y);
        rectTransform.anchorMax = new Vector2(anchor_x, anchor_y);
        rectTransform.pivot = new Vector2(anchor_x, anchor_y);
        LayoutRebuilder.ForceRebuildLayoutImmediate(rectTransform);
        this.enabled = true;
    }

    public void DisableTooltip()
    {
        text.text = "";
        //this.enabled = false;
    }
}
