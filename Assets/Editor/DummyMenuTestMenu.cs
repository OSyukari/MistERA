using UnityEditor;
using UnityEngine;

public static class DummyMenuTestMenu
{
    [MenuItem("Tools/UI/Open Dummy Menu Test")]
    public static void OpenDummyMenuTest()
    {
        if (!Application.isPlaying)
        {
            Debug.LogError("Open Dummy Menu Test requires PlayMode.");
            return;
        }
        scr_Canvas_DummyMenuTest.Open();
    }
}
