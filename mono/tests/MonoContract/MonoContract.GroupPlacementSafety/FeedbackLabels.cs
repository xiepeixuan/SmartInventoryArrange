using Il2Cpp;
using SmartInventoryArrange;

// The feedback did not specify whether an unmatched neighbour was dragged.
// Keep single, homogeneous, two named and named + N drops as separate controls.
public static partial class GroupMatrix
{
    private sealed record LabelCase(string Name, string Id, string Tags, string Page1, string Page2,
        string Role, bool ByName, bool Experiment, int Selected, string Batch, string Resident,
        string Other = "", string OtherTags = "", string FirstSprite = "", string SecondSprite = "")
    {
        internal GameItemElement Incoming(char key, int x)
        {
            var value = key switch
            {
                '1' => (Other, OtherTags),
                '2' => ("kotton_fabric", "MATERIAL,FILTER"),
                '3' => ("probe_unclassified", "UNKNOWN"),
                _ => (Id, Tags)
            };
            var large = key == '3' && Resident is "tight" or "spare";
            var item = Make(value.Item1, x, 1, large ? 2 : 1);
            item.itemTypes = value.Item2.Split(',').ToList();
            if (FirstSprite.Length != 0) item.spritePath = key == '1' ? SecondSprite : FirstSprite;
            return item;
        }
    }

    // Receipt inputs are independent of the linked dictionary: every arm gets
    // exactly the same captions, item types, source and initial landing capacity.
    private static IEnumerable<LabelCase> SameIdCases(string sheet)
    {
        bool[] both = {false, true};
        foreach (string line in System.IO.File.ReadAllLines(sheet))
        {
            var cells = line.Split('\t');
            foreach (string role in new[] {"grid","output"})
            foreach (bool names in both)
            foreach (bool exp in both)
            foreach (string stock in new[]{"openSame","closeSame"})
            foreach (string batch in new[]{"0","00","03","30"})
                yield return new(cells[0],cells[1],cells[2],cells[3],cells[4],role,names,exp,2,batch,stock);
        }
    }

    private static IEnumerable<LabelCase> Labels()
    {
        var cases = new[]
        {
            ("日用品","shampoo","HOUSEHOLD_GOOD"), ("艺术品","cassette10d","ART"),
            ("武器","combat_knife","MELEE_WEAPON,WEAPON"), ("医疗品","bandage_item","MEDICAL"),
            ("食物","bottle_hot_sauce","FOOD"), ("能量电池","energy_credit","ENERGY_CELL"),
            ("材料","box_nail","MATERIAL"), ("工具","current_converter","TOOL"),
            ("种子","nutrifruit_seed_packet","SEED"), ("机器","blender","MACHINE"),
            ("安保用品","casing_box_10","SECURITY_SUPPLY")
        };
        bool[] both = { false, true };
        foreach (var (caption, id, tags) in cases)
        foreach (var fabric in new[] { "棉花织物", "韧棉织物" })
        foreach (var role in new[] { "grid", "output" })
        foreach (var names in both)
        foreach (var exp in both)
        foreach (var selected in new[] { 1, 2 })
        foreach (var batch in new[] { "0", "00", "02", "03" })
            yield return new(caption, id, tags, caption, fabric, role, names, exp, selected, batch, "empty");
        foreach (var role in new[] { "grid", "output" })
        foreach (var names in both)
        foreach (var exp in both)
        foreach (var selected in new[] { 1, 2 })
        foreach (var batch in new[] { "2", "22", "23" })
        foreach (var fabric in new[] { "棉花织物", "韧棉织物" })
            yield return new(fabric, "kotton_fabric", "MATERIAL,FILTER", "日用品", fabric, role, names, exp, selected, batch, "empty");

        foreach (var (caption, id, tags) in cases.Take(3))
        foreach (var resident in new[] { "sameLeft", "sameRight", "relativeLeft" })
        foreach (var names in both)
        foreach (var batch in new[] { "0", "00", "03" })
            yield return new(caption, id, tags, caption, "棉花织物", "grid", names, false, 2, batch, resident);

        // One unmatched 2x1 on the selected two-cell page overlaps one T.
        // The other T is on a different page and must retain its exact cell.
        foreach (var stock in new[] { "tight", "spare" })
        foreach (var exp in both)
        foreach (var batch in new[] { "023", "320" })
            yield return new("工具", "current_converter", "TOOL", "工具", "棉花织物", "grid", true, exp, 1, batch, stock);

        foreach (var role in new[] { "denied", "clean_output", "fake_output", "module", "other-machine", "mismatch", "blocked", "partial" })
        foreach (var exp in both)
        foreach (var batch in new[] { "0", "00" })
            yield return new("安保用品", "casing_box_10", "SECURITY_SUPPLY", "安保用品", "食物", role, true, exp, 2, batch, "empty");
    }

    private static void VocabularyChecks(string table)
    {
        var official = typeof(NamedTabCatalog.Name).GetProperty("DisplayCategory",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        foreach (var line in System.IO.File.ReadAllLines(table))
        {
            var row = line.Split('\t');
            var parsed = NamedTabCatalog.Default.Parse(row[3]);
            Console.WriteLine(string.Join("\t", "WORD", row[0], row[1], row[2], row[3],
                string.Join(",", parsed.Tags), string.Join(",", parsed.Items), parsed.Useful, official?.GetValue(parsed) ?? ""));
        }
    }
}
