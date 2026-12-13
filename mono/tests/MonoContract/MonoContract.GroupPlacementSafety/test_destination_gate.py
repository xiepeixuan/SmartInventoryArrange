"""Run from the test folder. Two synthetic positives and three distinct rejection reasons."""
from pathlib import Path
import tempfile

from check_destinations import compare
from check_coverage import require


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
    print("DESTINATION_CONTROLS PASS")
