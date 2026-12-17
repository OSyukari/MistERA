using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public static class CalculatorFoldTests
{
    public static void RouteDetailsFoldTogetherAndResetOnReuse()
    {
        var update = typeof(scr_Menu_DuelCanvas).GetMethod("SetRoutePanels",
            BindingFlags.Static | BindingFlags.NonPublic);
        Assert.IsNotNull(update);
        var prefab = Resources.Load<GameObject>("Duel/ComboResult");
        Assert.IsNotNull(prefab);
        var route = Object.Instantiate(prefab);
        try
        {
            var field = route.transform.Find("ResultField");
            var steps = route.transform.Find("ResultSteps");
            var summary = route.transform.Find("ResultSummary");
            void Check(string key, bool expanded, bool fieldVisible, bool stepsVisible,
                bool live = false, bool board = true, bool actions = true)
            {
                var label = update.Invoke(null, new object[] { field, steps, live, board, actions, expanded });
                Assert.AreEqual(key, label);
                Assert.AreEqual(fieldVisible, field.gameObject.activeSelf);
                Assert.AreEqual(stepsVisible, steps.gameObject.activeSelf);
                Assert.IsTrue(summary.gameObject.activeSelf);
            }

            Check("expandRoute", false, false, false);
            Check("collapseRoute", true, true, true);
            Check("expandRoute", false, false, false);
            Check("collapseRoute", true, true, false, actions: false);
            Check("collapseRoute", true, false, true, board: false);
            Check(null, false, false, false, board: false, actions: false);
            Check("expand", false, true, false, live: true);
            Check("collapse", true, true, true, live: true);
            Check(null, false, true, false, live: true, actions: false);
        }
        finally
        {
            Object.DestroyImmediate(route);
        }
    }
}
