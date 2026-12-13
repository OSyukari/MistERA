using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MistEraAutomation
{
    // Batch Editor checks. No scene, campaign registry, localization or live saves needed.
    public static class InventoryLinkChecks
    {
        const string Item = "link_test";
        const string Tag = "food_meal";

        sealed class Stock : Item_Instance
        {
            public Stock(int count, bool token)
            {
                parentID = Item;
                parent = new Item_Base { id = Item };
                parent.Tags.Add(Tag);
                if (token) parent.itemComps_Template.Add(new ItemComponentTemplate { compType = "ItemComponent_Degradable" });
                SetCount(count);
            }
        }

        sealed class Owner : Manageable
        {
            public Owner(string id, bool player = true)
            {
                ID = FactionDisplayName = id;
                _managerRefs = new List<int>();
                if (player) _managerRefs.Add(0);
                _inventory = new FactionInventory(this);
                // The real tracker would ask the live campaign for today's registered characters.
                typeof(FactionInventory).GetField("tracker_cache", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(_inventory, new Dictionary<string, int> { [Tag] = 0 });
            }

            public void LoadLinked() => JsonConvert.PopulateObject("{\"faction_inventory_link\":true}", this);

            // Seed the persisted refs and the hydrated cache. Whole-stack tests avoid
            // calls into WorldManager to register new items or resolve remaining refs.
            public Stock Seed(int count, bool token = false)
            {
                var stack = new Stock(count, token);
                stack.RegisterItem(Inventory.ContentRefs.Count + 1);
                Inventory.Contents.Add(stack);
                Inventory.ContentRefs.Add(stack.RefID);
                Inventory.tracker[Tag] += count;
                return stack;
            }
        }

        static void Check(bool pass, string message)
        {
            if (!pass) throw new InvalidOperationException("Inventory link: " + message);
        }

        static long Total(Manageable.DailyReportHandler report, string partner, string direction)
        {
            var json = JObject.FromObject(report);
            return (long?)json["inventoryLinkRecords"]?[partner]?[direction]?[Item] ?? 0;
        }

        public static string Run()
        {
            var a = new Owner("A");
            var b = new Owner("B");
            var c = new Owner("C");
            var npc = new Owner("NPC", false);
            var all = new[] { c, npc, b, a };
            var own = a.Seed(2);
            var first = b.Seed(3);
            c.Seed(4);
            npc.Seed(20);
            var inv = a.Inventory;
            Check(!a.InventoryLinked && inv.GetItemCount(Item) == 2, "old save default");
            foreach (var f in all) f.LoadLinked();
            Manageable.RebuildInventoryLinks(all);
            Check(!npc.InventoryLinked && npc.InventoryPartners.Count == 0 && npc.Inventory.GetItemCount(Item) == 20, "NPC isolation");
            Check(a.InventoryPartners.Count == 2 && a.InventoryPartners[0] == b && a.InventoryPartners[1] == c, "stable provider order");
            Check(inv.GetItemCount(Item) == 9 && inv.GetItemCountByTag(Tag) == 9 && inv.GetLocalItemCountByTag(Tag) == 2, "combined stock");
            Check(inv.AvailableContents.Count == 3 && inv.Contents.Count == 1 && inv.GetItem(Item) == own, "independent storage");
            var cost = new ItemEntry(Item, "", 5, false);
            Check(inv.HasRequiredItems(cost, 1) && !inv.HasRequiredItems(cost, 1, true) &&
                  !inv.HasRequiredItems(cost, 2) && inv.GetLocalItemCount(Item) == 2, "non-mutating affordability");
            var taken = inv.RemoveItem(Item, 5);
            Check(taken.Count == 2 && taken[0] == own && taken[1] == first, "local first then B");
            Check(inv.ContentRefs.Count == 0 && b.Inventory.ContentRefs.Count == 0 && c.Inventory.GetLocalItemCount(Item) == 4,
                "persisted stock after withdrawal");
            Check(inv.RemoveLocal(Item, 1).Count == 0 && inv.GetItemCount(Item) == 4, "internal transfer local only");
            b.Seed(1);
            Check(inv.RemoveItem(i => i.BaseID == Item, 5).Count == 2 && inv.GetItemCount(Item) == 0, "multi-provider predicate");
            Check(Total(a.DailyReport, "B", "received") == 4 && Total(b.DailyReport, "A", "provided") == 4 &&
                  Total(a.DailyReport, "C", "received") == 4 && Total(c.DailyReport, "A", "provided") == 4, "bilateral totals");
            var restored = JsonConvert.DeserializeObject<Manageable.DailyReportHandler>(JsonConvert.SerializeObject(a.DailyReport));
            restored.AddInventoryLinkRecord(b, Item, -2);
            restored.FinalizeReport();
            Check(Total(restored, "B", "received") == 4 && Total(restored, "B", "provided") == 2 &&
                  restored.tradeLogs.Count == 0, "report round trip and independent directions");
            restored.Clear();
            Check(Total(restored, "B", "received") == 0 && restored.InventoryLinkSummary() == "", "new day");

            var meal = a.Seed(2, true);
            var reserve = b.Seed(4, true);
            var extras = new List<Item_Instance>();
            var messages = new List<string>();
            Check(inv.ConsumeDaily(Tag, -5, null, extras, messages) == 0 && meal.Count == 0 && reserve.Count == 1,
                "local first daily consumption");
            Check(b.Inventory.ConsumeDaily(Tag, -3, null, extras, messages) == -2 && reserve.Count == 0 &&
                  inv.GetItemCountByTag(Tag) == 0, "daily shortage without double spending");
            Check(Total(a.DailyReport, "B", "received") == 7 && Total(b.DailyReport, "A", "provided") == 7, "daily notes");
            c.Seed(8);
            // The interactive setter depends on a live campaign. Simulate its bit
            // change here, then run the production membership rebuild below.
            typeof(Manageable).GetField("inventoryLink", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(c, false);
            b.ManagerRefs.Clear();
            Manageable.RebuildInventoryLinks(all);
            Check(!b.InventoryLinked && a.InventoryPartners.Count == 0 && c.Inventory.GetLocalItemCount(Item) == 8 &&
                  inv.GetItemCount(Item) == 0, "unlink and management loss");

            CheckPayments();
            var rich = new Owner("Rich");
            var bank = new Owner("Bank");
            rich.LoadLinked();
            bank.LoadLinked();
            rich.Seed(1500000000);
            bank.Seed(1500000000);
            Manageable.RebuildInventoryLinks(new[] { bank, rich });
            Check(rich.Inventory.GetItemCount(Item) == int.MaxValue &&
                  rich.Inventory.GetItemCountByTag(Tag) == int.MaxValue &&
                  rich.Inventory.HasRequiredItems(new ItemEntry(Item, "", 1800000000, false), 1), "large combined balance");
            Check(rich.Inventory.GetItemByTag(Tag).Count == 2, "tag lookup includes both sources");
            var transfer = new Manageable.TradeOrder(rich, bank, cost, new ItemEntry(), 1, 0, true);
            var purchase = new Manageable.TradeOrder(rich, bank, cost, cost, 1, 0);
            Check(transfer.IsInternalTransfer && !purchase.IsInternalTransfer, "only explicit transfers restrict payment");
            return " correctness=passed " + Measure(false) + " " + Measure(true);
        }

        // Exercise both live payment routes against the real disposal inventory.
        // Keep the object inactive so it never starts campaign services.
        static void CheckPayments()
        {
            Check(scr_System_CampaignManager.current == null, "requires an empty isolated Editor");
            var host = new UnityEngine.GameObject("InventoryLinkChecks");
            host.SetActive(false);
            try
            {
                var campaign = host.AddComponent<scr_System_CampaignManager>();
                scr_System_CampaignManager.current = campaign;
                var payer = new Owner("payer");
                var bank = new Owner("bank");
                var shop = new Owner("shop", false);
                payer.LoadLinked();
                bank.LoadLinked();
                Manageable.RebuildInventoryLinks(new[] { payer, shop, bank });
                var charge = new ItemEntry(Item, "", 3, false);
                var payment = new TradeManager();
                var funds = bank.Seed(3);
                Check(payment.TryChargeObligation(payer, null, charge, out _) &&
                      campaign.Recycler.ContentRefs.Contains(funds.RefID) && bank.Inventory.ContentRefs.Count == 0,
                      "fee paid from linked stock");
                campaign.Recycler = new FactionInventory();
                funds = bank.Seed(3);
                var order = new Manageable.TradeOrder(payer, shop, new ItemEntry(), charge, 1, 0);
                Check(order.ProcessOrder(out _) && order.Count == 0 &&
                      campaign.Recycler.ContentRefs.Contains(funds.RefID) && bank.Inventory.ContentRefs.Count == 0,
                      "trade paid from linked stock");
                Check(Total(payer.DailyReport, bank.ID, "received") == 6 &&
                      Total(bank.DailyReport, payer.ID, "provided") == 6, "combined trade and fee notes");
            }
            finally
            {
                scr_System_CampaignManager.current = null;
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        static string Measure(bool linked)
        {
            const int iterations = 10000;
            var group = new[] { new Owner("A"), new Owner("B"), new Owner("C") };
            foreach (var owner in group)
            {
                if (linked) owner.LoadLinked();
                for (int i = 0; i < 16; i++) owner.Seed(1);
            }
            Manageable.RebuildInventoryLinks(group);
            var inventory = group[0].Inventory;
            var cost = new ItemEntry(Item, "", 17, false);
            var times = new long[10];
            long bytes = 0;
            for (int sample = -1; sample < times.Length; sample++)
            {
                int sum = 0;
                long startBytes = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                for (int i = 0; i < iterations; i++)
                {
                    sum += inventory.GetItemCount(Item);
                    if (inventory.HasRequiredItems(cost, 1)) sum++;
                }
                long ticks = Stopwatch.GetTimestamp() - start;
                long allocated = GC.GetAllocatedBytesForCurrentThread() - startBytes;
                Check(sum == iterations * (linked ? 49 : 16), "benchmark checksum");
                if (sample < 0) continue;
                times[sample] = ticks;
                bytes += allocated;
            }
            Array.Sort(times);
            double ns = 1e9 / Stopwatch.Frequency / iterations;
            return $"linked={linked} count+affordability 10x{iterations} min/median/max ns={times[0]*ns:F1}/{(times[4]+times[5])*ns/2:F1}/{times[9]*ns:F1} totalBytes={bytes}";
        }
    }
}
