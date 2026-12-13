#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class ShopPriceWorkbookTests
{
    static readonly XNamespace S = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    byte[] baseline;
    List<ShopPriceWorkbookSync.Target> targets;
    readonly Dictionary<ScriptableObject, ScriptableObject> copies = new();
    [SetUp] public void Setup()
    {
        ShopPriceWorkbookWatcher.Suspended = true;
        baseline = ShopPriceWorkbookSync.ReadFile();
        targets = ShopPriceWorkbookSync.Discover().Select(t =>
        {
            if (!copies.TryGetValue(t.Asset, out var copy)) { copy = Object.Instantiate(t.Asset); copy.name = t.Asset.name; copies.Add(t.Asset, copy); }
            return new ShopPriceWorkbookSync.Target { Asset = copy, Id = t.Id, Kind = t.Kind, Prefix = t.Prefix };
        }).ToList();
    }
    [TearDown] public void Cleanup()
    {
        foreach (var copy in copies.Values) Object.DestroyImmediate(copy);
        copies.Clear(); ShopPriceWorkbookWatcher.Suspended = false;
    }
    ScriptableObject Asset(string id) => targets.Single(t => t.Id == id).Asset;
    [Test] public void AuthoredWorkbookCoversEveryShopProductAndPreservesCurrentBalance()
    {
        using var plan = ShopPriceWorkbookSync.Prepare(baseline, targets);
        Assert.That(plan.ProductCount, Is.EqualTo(36)); Assert.That(plan.RegionCount, Is.EqualTo(15));
        Assert.That(plan.Apply(false), Is.Zero, "Initial workbook must preserve current SO balance.");
    }
    [Test] public void AllProductTypesAndDollarDecimalsApplyToTheirOwnAssets()
    {
        var bytes = Edit(baseline, (zip, docs) =>
        {
            Set(Find(zip, docs[0], "daily_gold_1000"), "E", "45");
            Set(Find(zip, docs[0], "daily_gold_1000"), "F", "2222");
            Set(Find(zip, docs[0], "normal_shop_box"), "E", "90");
            Set(Find(zip, docs[0], "gold_pouch"), "E", "35");
            Set(Find(zip, docs[0], "gems_chest"), "G", "400");
            Set(Find(zip, docs[1], "gems_handful", "US"), "E", "2.49");
        });
        var box = (ShopBoxData)Asset("normal_shop_box");
        int before = box.GemPrice;
        using var plan = ShopPriceWorkbookSync.Prepare(bytes, targets);
        Assert.That(box.GemPrice, Is.EqualTo(before), "Preparing must not mutate live SOs.");
        Assert.That(plan.Apply(false), Is.EqualTo(5));
        Assert.That(box.GemPrice, Is.EqualTo(90));
        var daily = (DailydealsDefinition)Asset("daily_gold_1000"); daily.TryGetItem("daily_gold_1000", out var deal);
        Assert.That(deal.Price, Is.EqualTo(45)); Assert.That(deal.RewardCount, Is.EqualTo(2222));
        Assert.That(((ShopCurrencyProduct)Asset("gold_pouch")).gemCost, Is.EqualTo(35));
        Assert.That(((ShopCurrencyProduct)Asset("gems_chest")).TotalAmount, Is.EqualTo(1600));
        Assert.That(((ShopCurrencyProduct)Asset("gems_handful")).PlannedPrice("US").amountMinor, Is.EqualTo(249));
        using var repeated = ShopPriceWorkbookSync.Prepare(bytes, targets);
        Assert.That(repeated.Apply(false), Is.Zero);
    }
    [TestCase("negative")]
    [TestCase("blank")]
    [TestCase("fraction")]
    [TestCase("duplicate")]
    [TestCase("missing")]
    [TestCase("unknown")]
    [TestCase("formula")]
    [TestCase("region_missing")]
    [TestCase("region_duplicate")]
    [TestCase("cents")]
    [TestCase("header")]
    [TestCase("box_policy")]
    public void InvalidWorkbookChangesNothingEvenWhenEarlierRowsWereValid(string failure)
    {
        var before = targets.Select(t => t.Asset).Distinct().ToDictionary(a => a, EditorJsonUtility.ToJson);
        var bytes = Edit(baseline, (zip, docs) =>
        {
            Set(Find(zip, docs[0], "daily_energy_5"), "E", "17");
            var row = Find(zip, docs[0], "gold_vault");
            switch (failure)
            {
                case "negative": Set(row, "E", "-1"); break;
                case "blank": Set(row, "E", ""); break;
                case "fraction": Set(row, "E", "1.5"); break;
                case "duplicate": row.Parent.Add(new XElement(row)); break;
                case "missing": row.Remove(); break;
                case "unknown": Inline(row, "A", "missing_product"); break;
                case "formula": Set(row, "E", "600"); Cell(row,"E").Add(new XElement(S+"f", "1+1")); break;
                case "region_missing": Find(zip, docs[1], "gems_handful", "US").Remove(); break;
                case "region_duplicate": var region=Find(zip, docs[1], "gems_handful", "US"); region.Parent.Add(new XElement(region)); break;
                case "cents": Set(Find(zip, docs[1], "gems_handful", "US"), "E", "1.999"); break;
                case "header": Inline(docs[0].Descendants(S+"row").Single(r=>(string)r.Attribute("r")=="7"), "E", "changed_header"); break;
                case "box_policy": Set(Find(zip,docs[0],"normal_shop_box"),"F","10"); break;
            }
        });
        Assert.Throws<InvalidDataException>(() => { using var plan = ShopPriceWorkbookSync.Prepare(bytes, targets); plan.Apply(false); });
        foreach (var pair in before) Assert.That(EditorJsonUtility.ToJson(pair.Key), Is.EqualTo(pair.Value));
    }
    [Test] public void RowOrderAndInlineStringsDoNotChangeIdentityMapping()
    {
        var bytes = Edit(baseline, (zip, docs) =>
        {
            var row = Find(zip, docs[0], "gold_pouch"); Inline(row, "A", "gold_pouch"); Set(row, "E", "42");
            var data = docs[0].Descendants(S+"sheetData").Single();
            var rows = data.Elements(S+"row").Where(r=>(int)r.Attribute("r")>=8).ToArray();
            foreach(var r in rows) r.Remove(); foreach(var r in rows.Reverse()) data.Add(r);
        });
        using var plan = ShopPriceWorkbookSync.Prepare(bytes, targets); plan.Apply(false);
        Assert.That(((ShopCurrencyProduct)Asset("gold_pouch")).gemCost, Is.EqualTo(42));
        Assert.That(((ShopCurrencyProduct)Asset("gold_basket")).gemCost, Is.EqualTo(150));
    }
    [Test] public void NewRegionalPriceIsAddedWithoutReplacingExistingMarkets()
    {
        var bytes=Edit(baseline,(zip,docs)=>
        {
            var original=Find(zip,docs[1],"gems_handful","US"); var row=new XElement(original);
            row.SetAttributeValue("r",23);
            foreach(var cell in row.Elements(S+"c")) cell.SetAttributeValue("r",new string(((string)cell.Attribute("r")).TakeWhile(char.IsLetter).ToArray())+"23");
            Inline(row,"C","DE"); Inline(row,"D","EUR"); Set(row,"E","1.79"); original.Parent.Add(row);
        });
        using var plan=ShopPriceWorkbookSync.Prepare(bytes,targets); plan.Apply(false);
        var product=(ShopCurrencyProduct)Asset("gems_handful");
        Assert.That(product.plannedPrices.Length,Is.EqualTo(4));
        Assert.That(product.PlannedPrice("DE").amountMinor,Is.EqualTo(179));
        Assert.That(product.PlannedPrice("KR").amountMinor,Is.EqualTo(1500));
    }
    [Test] public void ExcelFloatingPointSerializationKeepsTheIntendedCents()
    {
        var bytes=Edit(baseline,(zip,docs)=>Set(Find(zip,docs[1],"gems_chest","US"),"E","19.989999999999998"));
        using var plan=ShopPriceWorkbookSync.Prepare(bytes,targets);plan.Apply(false);
        Assert.That(((ShopCurrencyProduct)Asset("gems_chest")).PlannedPrice("US").amountMinor,Is.EqualTo(1999));
    }
    public static byte[] Edit(byte[] bytes, Action<ZipArchive,XDocument[]> edit)
    {
        using var memory=new MemoryStream(); memory.Write(bytes,0,bytes.Length); memory.Position=0;
        using(var zip=new ZipArchive(memory,ZipArchiveMode.Update,true))
        {
            var entries=new[]{"xl/worksheets/sheet1.xml","xl/worksheets/sheet2.xml"};
            var docs=entries.Select(p=>{using var s=zip.GetEntry(p).Open();return XDocument.Load(s);}).ToArray();
            edit(zip,docs);
            for(int i=0;i<entries.Length;i++) { zip.GetEntry(entries[i]).Delete(); using var s=zip.CreateEntry(entries[i]).Open(); docs[i].Save(s); }
        }
        return memory.ToArray();
    }
    public static XElement Find(ZipArchive zip,XDocument doc,string id,string country=null)
    {
        var strings=Array.Empty<string>(); var entry=zip.GetEntry("xl/sharedStrings.xml");
        if(entry!=null) { using var s=entry.Open(); strings=XDocument.Load(s).Root.Elements(S+"si").Select(e=>string.Concat(e.Descendants(S+"t").Select(t=>t.Value))).ToArray(); }
        string Text(XElement c) => (string)c?.Attribute("t")=="s" ? strings[int.Parse(c.Element(S+"v").Value)] : (string)c?.Attribute("t")=="inlineStr" ? string.Concat(c.Descendants(S+"t").Select(t=>t.Value)) : c?.Element(S+"v")?.Value;
        return doc.Descendants(S+"row").Single(r=>Text(Cell(r,"A"))==id && (country==null||Text(Cell(r,"C"))==country));
    }
    static XElement Cell(XElement row,string col) => row.Elements(S+"c").SingleOrDefault(c=>new string(((string)c.Attribute("r")).TakeWhile(char.IsLetter).ToArray())==col);
    public static void Set(XElement row,string col,string value)
    {
        var cell=Cell(row,col); if(cell==null) {cell=new XElement(S+"c",new XAttribute("r",col+(string)row.Attribute("r")));row.Add(cell);}
        cell.Attribute("t")?.Remove();cell.RemoveNodes();cell.Add(new XElement(S+"v",value));
    }
    static void Inline(XElement row,string col,string text)
    {
        Set(row,col,""); var cell=Cell(row,col);cell.SetAttributeValue("t","inlineStr");cell.RemoveNodes();cell.Add(new XElement(S+"is",new XElement(S+"t",text)));
    }
}
#endif
