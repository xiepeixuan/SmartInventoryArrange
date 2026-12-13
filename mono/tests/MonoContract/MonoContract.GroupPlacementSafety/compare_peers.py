from pathlib import Path
import sys
import csv


def check(base):
    comparisons = {}
    for arm, size in (("peer-first", 124), ("sia-first", 124), ("late", 8), ("two-providers", 8)):
        lines = (base / "providers" / arm / "run.tsv").read_text(encoding="utf-8-sig").splitlines()
        assert lines[-1].startswith("EMBEDDED_MONO exit=0")
        order = [line.split("\t") for line in lines if line.startswith("ORDER\t")]
        assert any(p[1] == "PageRouteNativeSlot.Prefix" and p[2] == "100" for p in order)
        seen = set()
        cases = [line.split("\t") for line in lines if line.startswith("ROW\t")]
        results = [line.split("\t") for line in lines if line.startswith("OBS\t")]
        assert len(results) == len(cases) == size
        for case, row in zip(cases, results):
            key = (arm, *row[2:9])
            assert key not in seen, key
            seen.add(key)
            group = row[2] == "group"
            mode = row[5]
            units = (3 if group else 2) if mode in ("slot", "pass") else int(mode == "mixed")
            assert int(row[13]) == units and int(case[22]) == units, (key, case[22], row[13])
            if group:
                routed, room, hidden = row[7] == "True", row[6] == "True", row[8] == "True"
                skipped = mode in ("null", "slot", "mixed")
                # Registration is not evidence. A real skip retires this group before
                # submission. Late prediction has its own safety path, never a second drop.
                held = 2 if routed and not skipped else 0
                expected = [2 if routed else 0, 2 if room and not routed else 0,
                            held, int(held > 0 and not hidden)]
                assert list(map(int, case[13:17])) == expected and int(row[11]) == held, (key, case[13:17])
                assert int(row[12]) == {"mixed": 1, "slot": 2, "null": 0, "pass": 2, "late": 0}[mode], key
                if skipped:
                    assert "medical=" in row[17] and (not (room or routed) or row[14] == "0"), (key, row[17])
                if mode == "late":
                    assert "later:medical=null" in row[17] and "请核对放入结果" in row[16], key
            elif mode in ("null", "slot"):
                assert row[11] == "0" and case[16] == "0", key
            assert "放不下" not in row[16], key
            comparisons[key] = [row[11], row[12], row[13], case[24]]
    for key, values in comparisons.items():
        if key[0] == "peer-first":
            assert comparisons[("sia-first", *key[1:])] == values, key
    with (base / "external-264.tsv").open("w", encoding="utf-8-sig", newline="") as out:
        table = csv.writer(out, delimiter="\t")
        table.writerow("order group destination fixture peer room route hidden intercepted accepted units layout".split())
        table.writerows([*k, *v] for k, v in comparisons.items())
    print("EXTERNAL PASS 264/264", sum(k[1] == "group" for k in comparisons), "groups")


if __name__ == "__main__":
    check(Path(sys.argv[1]))
