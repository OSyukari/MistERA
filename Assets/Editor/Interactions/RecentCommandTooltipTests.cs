using System.Collections.Generic;
using NUnit.Framework;

public class RecentCommandTooltipTests
{
    sealed class FailingTooltipActionPackage : ActionPackage_Interaction
    {
        public string Reason = "没有可以脱下的衣物";
        public bool ShouldPass = false;

        protected override bool PreEvaluate()
        {
            if (ShouldPass) return true;
            tooltip.Add(Reason);
            return false;
        }

        protected override bool Evaluate() => ShouldPass;
    }

    [Test]
    public void RepeatedValidateCalls_DoNotAccumulateDuplicateTooltips()
    {
        var ap = new FailingTooltipActionPackage { Reason = "没有可以脱下的衣物" };

        Assert.IsFalse(ap.Validate());
        Assert.IsFalse(ap.Validate());
        Assert.IsFalse(ap.Validate());

        CollectionAssert.AreEqual(new[] { "没有可以脱下的衣物" }, ap.tooltip);
    }

    [Test]
    public void Validate_ClearsStaleTooltipWhenCommandBecomesValid()
    {
        var ap = new FailingTooltipActionPackage { Reason = "John不在卫生单间里面" };

        Assert.IsFalse(ap.Validate());
        CollectionAssert.AreEqual(new[] { "John不在卫生单间里面" }, ap.tooltip);

        ap.ShouldPass = true;
        Assert.IsTrue(ap.Validate());
        Assert.IsEmpty(ap.tooltip);
    }

    [Test]
    public void Validate_HandlesNullTooltipListWithoutThrowing()
    {
        var ap = new FailingTooltipActionPackage { Reason = "没有可以脱下的衣物" };
        ap.tooltip = null;

        Assert.IsFalse(ap.Validate());
        CollectionAssert.AreEqual(new[] { "没有可以脱下的衣物" }, ap.tooltip);
    }
}
