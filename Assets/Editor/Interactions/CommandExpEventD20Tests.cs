using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using NUnit.Framework;

public class CommandExpEventD20Tests
{
    static ActionPackage CreatePackage(bool executeSuccessful, Memory_Response injectResult, params Memory_Response[] epResponses)
    {
        var ap = new ActionPackage_Interaction();
        ap.executeSuccessful = executeSuccessful;
        SetField(ap, "injectResult", injectResult);

        var list = new List<EvaluationPackage>();
        foreach (var resp in epResponses)
        {
            var ep = (EvaluationPackage)FormatterServices.GetUninitializedObject(typeof(EvaluationPackage));
            SetField(ep, "response", resp);
            list.Add(ep);
        }
        SetField(ap, "packages", list);
        return ap;
    }

    static void SetField(object target, string fieldName, object value)
    {
        var type = target.GetType();
        FieldInfo fi = null;
        while (type != null && fi == null)
        {
            fi = type.GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            type = type.BaseType;
        }
        Assert.IsNotNull(fi, $"Field '{fieldName}' not found on {target.GetType().Name}");
        fi.SetValue(target, value);
    }

    static COM.COM_ExpEventConfig MakeConfig(bool withFailurePool, bool allowOnFailure)
    {
        return new COM.COM_ExpEventConfig
        {
            expEventIDs = new List<string> { "exp_event_training_drill" },
            expEventIDs_onFailure = withFailurePool
                ? new List<string> { "exp_event_training_drill_fail" }
                : new List<string>(),
            triggerChance = 1f,
            allowOnFailure = allowOnFailure
        };
    }

    [Test]
    public void RefusedCommand_SkipsExpEvent_EvenWithFailurePoolOrAllowOnFailure()
    {
        var ap = CreatePackage(false, Memory_Response.None, Memory_Response.Refuse);
        Assert.IsNull(ap.SelectCommandExpEventPool(MakeConfig(withFailurePool: true, allowOnFailure: true)));
    }

    [TestCase(Memory_Response.Accept)]
    [TestCase(Memory_Response.Success)]
    [TestCase(Memory_Response.CriticalSuccess)]
    public void AcceptedCommand_WithPassingOrNoDC_SelectsSuccessPool(Memory_Response resp)
    {
        var ap = CreatePackage(true, resp, resp);
        var cfg = MakeConfig(withFailurePool: true, allowOnFailure: false);
        CollectionAssert.AreEqual(cfg.expEventIDs, ap.SelectCommandExpEventPool(cfg));
    }

    [TestCase(Memory_Response.Failure)]
    [TestCase(Memory_Response.CriticalFailure)]
    public void AcceptedCommand_WithFailedD20_SelectsFailurePool(Memory_Response resp)
    {
        var ap = CreatePackage(true, resp, resp);
        var cfg = MakeConfig(withFailurePool: true, allowOnFailure: false);
        CollectionAssert.AreEqual(cfg.expEventIDs_onFailure, ap.SelectCommandExpEventPool(cfg));
    }

    [Test]
    public void AcceptedCommand_WithFailedD20AndNoFailurePool_HonorsAllowOnFailure()
    {
        var ap = CreatePackage(true, Memory_Response.Failure, Memory_Response.Failure);
        Assert.IsNull(ap.SelectCommandExpEventPool(MakeConfig(withFailurePool: false, allowOnFailure: false)));

        var allowCfg = MakeConfig(withFailurePool: false, allowOnFailure: true);
        CollectionAssert.AreEqual(allowCfg.expEventIDs, ap.SelectCommandExpEventPool(allowCfg));
    }

    [Test]
    public void AcceptedCommand_WithMixedPairDCFailure_SelectsFailurePool()
    {
        var ap = CreatePackage(true, Memory_Response.None, Memory_Response.Success, Memory_Response.Failure);
        var cfg = MakeConfig(withFailurePool: true, allowOnFailure: false);
        CollectionAssert.AreEqual(cfg.expEventIDs_onFailure, ap.SelectCommandExpEventPool(cfg));
    }
}
