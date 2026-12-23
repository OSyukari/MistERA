using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using System;
public class scr_System_SceneManager : MonoBehaviour
{
    // Singleton
    public static scr_System_SceneManager current;

    public RectTransform menu_Intro;

    private void Awake()
    {
        if (current == null)
        {
            current = this;
        }
        else
        {
            Destroy(gameObject);
        }
        DontDestroyOnLoad(gameObject);

        scene_list = new LinkedList<string>();
        canvasList = new List<RectTransform>();
        targetCanvas = null;
    }

    public void Initialize()
    {
        LoadScene(GlobalValues.IntroScene);
    }

    LinkedList<string> scene_list;
    string scene_last;

    public void LoadScene(string path)
    {
        // clean up all panels
        UnloadAllCanvas();

        StartCoroutine(LoadYourAsyncScene(path));
        scene_list.AddLast(path);
        scene_last = path;
    }

    List<RectTransform> canvasList;
    RectTransform targetCanvas;


    /// <summary>
    /// This will also copy canvas anchor
    /// </summary>
    /// <param name="from"></param>
    /// <param name="prefab"></param>
    /// <returns></returns>
    public RectTransform LoadCanvasIntoScene(scr_Menu from, scr_Menu prefab)
    {
        var instance = Instantiate(prefab);
        PositionCanvas(from, instance);
        return RegisterCanvas(instance);
    }

    internal static void PositionCanvas(scr_Menu from, scr_Menu targetPrefab)
    {
        var targetCanvas = targetPrefab.SelfRect;

        var selfRect = from.ParentCanvas != null ? from.ParentCanvas.PanelAnchor : from.m_Canvas.GetComponent<RectTransform>();
        targetCanvas.SetParent(selfRect, false);
        targetCanvas.localScale = Vector3.one;
        targetCanvas.anchorMin = Vector2.zero;
        targetCanvas.anchorMax = Vector2.one;
        targetCanvas.offsetMin = Vector2.zero;
        targetCanvas.offsetMax = Vector2.zero;

        targetPrefab.ParentCanvas = from.ParentCanvas;
    }

    internal RectTransform RegisterCanvas(scr_Menu instance)
    {
        targetCanvas = instance.SelfRect;
        canvasList.Add(targetCanvas);
        return targetCanvas;
    }
    /// <summary>
    /// This will also copy canvas anchor
    /// </summary>
    /// <param name="from"></param>
    /// <param name="prefab"></param>
    /// <returns></returns>
    public RectTransform LoadCanvasIntoScene(scr_Menu from, RectTransform prefab)
    {

        targetCanvas = Instantiate(prefab) as RectTransform;



        var scr_menu = targetCanvas.GetComponent<scr_Menu>();

        var selfRect = from.ParentCanvas != null ? from.ParentCanvas.PanelAnchor : from.m_Canvas.GetComponent<RectTransform>();
        targetCanvas.SetParent(selfRect, false);
        targetCanvas.localScale = Vector3.one;
        targetCanvas.anchorMin = Vector2.zero;
        targetCanvas.anchorMax = Vector2.one;
        targetCanvas.offsetMin = Vector2.zero;
        targetCanvas.offsetMax = Vector2.zero;

        if (scr_menu != null) scr_menu.ParentCanvas = from.ParentCanvas;
        
        canvasList.Add(targetCanvas);
        return targetCanvas;
    }

    public RectTransform LoadCanvasIntoScene(RectTransform prefab, RectTransform parent = null)
    {
        targetCanvas = Instantiate(prefab) as RectTransform;

        if (parent != null)
        {
            targetCanvas.SetParent(parent, false);
        }
        targetCanvas.localScale = Vector3.one;
        targetCanvas.anchorMin = Vector2.zero;
        targetCanvas.anchorMax = Vector2.one;
        targetCanvas.offsetMin = Vector2.zero;
        targetCanvas.offsetMax = Vector2.zero;
        canvasList.Add(targetCanvas);


        //Debug.Log("SceneManager canvasList[" + canvasList.ToString() + "] length " + canvasList.Count);
        return targetCanvas;
    }

    private void UnloadAllCanvas()
    {
        while (canvasList.Count > 0)
        {
            targetCanvas = canvasList[canvasList.Count - 1];
            canvasList.RemoveAt(canvasList.Count - 1);
            //targetCanvas = canvasList.Pop() as RectTransform;
            if (targetCanvas != null)
            {
                Destroy(targetCanvas.gameObject);
                if (canvasList.Count > 0 ) canvasList[canvasList.Count - 1].GetComponent<scr_Menu>().ValidateAll();
            }
        }
    }

    public Action Observer_OnPageUnload;
    /// <summary>
    /// Closes the most recent canvas matching comp, or the top canvas when comp is null.
    /// </summary>
    /// <param name="comp"></param>
    public void UnloadLastCanvasFromScene(System.Type comp = null)
    {
        int index = comp == null ? canvasList.Count - 1 :
            canvasList.FindLastIndex(x => x != null && x.GetComponent(comp) != null);
        if (index < 0)
        {
            if (comp == null)
                Debug.LogWarning("UnloadLastCanvasFromScene: canvas stack is empty, nothing to unload.");
            return;
        }

        RectTransform target = canvasList[index];
        canvasList.RemoveAt(index);
        if (target == null) return;

        var menu = target.GetComponent<scr_Menu>();
        Destroy(target.gameObject);
        // Destroy is deferred. Normal-close callbacks must not run from OnDestroy during shutdown.
        if (menu != null) menu.NotifyClosed();
        Observer_OnPageUnload?.Invoke();

        var campaign = scr_System_CampaignManager.current;
        if (campaign != null && campaign.Map != null && campaign.CurrentRoom != null)
            campaign.NotifyUpdate();

        if (canvasList.Count > 0 && canvasList[canvasList.Count - 1] != null)
        {
            var remainingMenu = canvasList[canvasList.Count - 1].GetComponent<scr_Menu>();
            if (remainingMenu != null) remainingMenu.ValidateAll();
        }
    }

    int pendingSceneLoads = 0;

    /// <summary>
    /// True while any LoadScene call is still loading additively in the background. Callers that need the
    /// scene's objects (e.g. the Game scene's panels before running an opening event) wait on this instead of
    /// assuming a fixed number of frames.
    /// </summary>
    public bool SceneLoading => pendingSceneLoads > 0;

    private IEnumerator LoadYourAsyncScene(string path)
    {
        // The Application loads the Scene in the background as the current Scene runs.
        // This is particularly good for creating loading screens.
        // You could also load the Scene by using sceneBuildIndex. In this case Scene2 has
        // a sceneBuildIndex of 1 as shown in Build Settings.

        pendingSceneLoads++;
        AsyncOperation asyncLoad = SceneManager.LoadSceneAsync(path, LoadSceneMode.Additive);

        // Wait until the asynchronous scene fully loads
        while (asyncLoad != null && !asyncLoad.isDone)
        {
            yield return null;
        }
        pendingSceneLoads--;
    }

    public void UnloadScene(string path)
    {
        if (path != null) UnloadScene(SceneManager.GetSceneByPath(path));
    }

    protected void UnloadScene(Scene scene)
    {
        if (SceneManager.sceneCount > 1 && scene_list.Contains(scene.path))
        {
            scene_list.Remove(scene.path);
            SceneManager.UnloadSceneAsync(scene.buildIndex);
        }
    }

   /// <summary>
   /// First unload target scene, then load target scene
   /// </summary>
   /// <param name="path"></param>
    public void ReloadScene(string path)
    {
        UnloadScene(path);
        LoadScene(path);
    }



}

