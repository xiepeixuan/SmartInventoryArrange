"""Instrument copies of the offline hosts only. Never edit a production adapter or a golden."""
from pathlib import Path

def instrument(host, kind):
    host = Path(host)
    (host.parent / "CoverageObserver.cs").write_bytes(
        Path(__file__).with_name("CoverageObserver.cs.fixture").read_bytes())
    body = host.read_text(encoding="utf-8-sig")
    def insert(anchor, line):
        nonlocal body
        if body.count(anchor) != 1:
            raise ValueError(f"{host}: expected exactly one {anchor}")
        body = body.replace(anchor, line + "\n" + anchor)
    if kind == "groups":
        insert('val.Patch(AccessTools.Method(typeof(SlotMarker)', 'CoverageObserver.Bind(val);')
        insert('int num = Dest();', 'CoverageObserver.Reset();')
        insert('Console.WriteLine(string.Join("\\t","ROW"', 'CoverageObserver.Report(run+1);')
    elif kind == "frozen":
        insert("using var output = new StreamWriter", "CoverageObserver.Bind(harmony);")
        insert("int pending=SmartInsertController.PendingCount;", "CoverageObserver.Reset();")
        insert("long alloc=AllocationGate.Stop();return new", 'CoverageObserver.Report(row["key"]!);')
    elif kind == "complex":
        insert("for(int k=0;k<125;k++)", "CoverageObserver.Bind(harmony);")
        insert("var routed=RunMatrix(true);", "CoverageObserver.Reset();")
        insert("matrix.Add(JsonConvert.SerializeObject(new{caseId=k+1", "CoverageObserver.Report(k+1);")
    else:
        raise ValueError(kind)
    host.write_text(body,encoding="utf-8")


if __name__ == "__main__":
    import argparse
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("kind", choices=["groups", "frozen", "complex"])
    parser.add_argument("scratch_host", type=Path)
    args = parser.parse_args()
    source = args.scratch_host.resolve()
    if Path(__file__).resolve().parents[4] in source.parents:
        parser.error("use a scratch copy outside the checkout")
    instrument(source, args.kind)
