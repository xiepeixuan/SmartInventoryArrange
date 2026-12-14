"""Run from the test folder. Two synthetic positives and three distinct rejection reasons."""
from pathlib import Path
import tempfile

from check_destinations import compare
from check_coverage import approved_222, require


def probe(records, reason=""):
    with tempfile.TemporaryDirectory() as name:
        try:
            compare(Path(name), records, {"probe": len(records)})
        except ValueError as exc:
            if not reason or reason not in str(exc):
                raise
            print("EXPECTED REJECT", reason)
            return
        require(not reason, "missed negative: " + reason)


if __name__ == "__main__":
    correct = ("probe", "one", "0", "1", ["1", "1", "1", "1"], "S+")
    improved = ("probe", "two", "0", "2", ["1", "1", "2", "2"], "T2")
    wrong = ("probe", "one", "0", "1", ["1", "1", "1", "2"], "S+")
    probe([correct, improved])
    # A gain cannot buy permission to lose another case.
    probe([wrong, improved], "destination losses: 1")
    probe([("probe", "mixed", "0", "-", ["2", "0", "0", "0"], "no-direct")],
          "no-target receipt losses: 1")
    probe([correct, correct], "('probe', 'one', '0')")
    probe([correct, improved])
    def receipt(smg):
        items = "flux_agent permit_gun_2 smg ring mag_10mm heavy_handmade_pistol heavy_pistol_ammo current_converter"
        return dict(key="hidden:222:2", seed="R19", focus=True, gesture="B", wanted=8, wantedUnits=8,
                    items=7+smg, units=7+smg,
                    applied=[dict(id=x, units=int(i!=2 or smg), tab=int(i!=2 or smg))
                             for i, x in enumerate(items.split())])
    for arm in ("name1-exp0", "name1-exp1"):
        require(approved_222(arm, receipt(0), receipt(1)), arm)
        for delta in (dict(key="hidden:222:1"), dict(units=9), dict(items=7), dict(seed="other")):
            require(not approved_222(arm, receipt(0), dict(receipt(1), **delta)), str(delta))
        wrong_item = receipt(1)
        wrong_item["applied"][2]["id"] = "ring"
        require(not approved_222(arm, receipt(0), wrong_item), arm)
        require(not approved_222(arm.replace("name1", "name0"), receipt(0), receipt(1)), arm)
    print("DESTINATION_CONTROLS PASS")
