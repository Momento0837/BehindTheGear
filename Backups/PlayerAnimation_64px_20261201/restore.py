import argparse, hashlib, json, re
from pathlib import Path
parser = argparse.ArgumentParser(description="Restore only the 64px player sprite references; defaults to a dry run.")
parser.add_argument("--apply", action="store_true")
args = parser.parse_args()
backup = Path(__file__).resolve().parent
root = backup.parent.parent
manifest = json.loads((backup / "manifest.json").read_text(encoding="utf-8"))
inverse = {r["after"].encode(): r["before"].encode() for r in manifest["references"]}
pattern = re.compile(rb"\{fileID: -?\d+, guid: [0-9a-f]{32}, type: 3\}")
plans = []
for entry in manifest["files"]:
    path = (root / entry["path"]).resolve()
    assert path.is_relative_to(root.resolve()), "Target outside project"
    current = path.read_bytes()
    restored = pattern.sub(lambda m: inverse.get(m[0], m[0]), current)
    exact = hashlib.sha256(restored).hexdigest() == entry["before_sha256"]
    print(entry["path"], "exact original" if exact else "later edits preserved; review required")
    plans.append((path, current, restored))
if args.apply:
    from datetime import datetime
    checkpoint = backup / ("before_restore_" + datetime.now().strftime("%Y%m%d_%H%M%S_%f"))
    for path, current, restored in plans:
        target = checkpoint / path.relative_to(root)
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(current)
    for path, current, restored in plans:
        assert path.read_bytes() == current, "File changed while restoring"
        path.write_bytes(restored)
    print("Sprite references restored. Timing, events and unrelated edits were retained.")
else:
    print("Dry run only. Add --apply to restore.")
