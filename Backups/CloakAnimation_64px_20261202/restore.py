import argparse, hashlib, json, re
from pathlib import Path
from datetime import datetime
parser = argparse.ArgumentParser(description="Restore cloak sprite references and grid slicing. Dry run by default.")
parser.add_argument("--apply", action="store_true")
args = parser.parse_args()
backup = Path(__file__).resolve().parent
root = backup.parent.parent
manifest = json.loads((backup / "manifest.json").read_text(encoding="utf-8"))
inverse = {r["after"].encode():r["before"].encode() for r in manifest["references"]}
pattern = re.compile(rb"\{fileID: -?\d+, guid: [0-9a-f]{32}, type: 3\}")
plans = []
for entry in manifest["files"]:
    path = (root / entry["path"]).resolve()
    assert path.is_relative_to(root.resolve())
    current = path.read_bytes()
    if entry["kind"] == "metadata":
        current_hash = hashlib.sha256(current).hexdigest()
        assert current_hash in [entry["before_sha256"],entry["after_sha256"]], "Metadata has later edits; review required: " + entry["path"]
        restored = (backup / "original" / entry["path"]).read_bytes()
        assert hashlib.sha256(restored).hexdigest() == entry["before_sha256"]
    else:
        restored = pattern.sub(lambda m: inverse.get(m[0],m[0]),current)
    exact = hashlib.sha256(restored).hexdigest() == entry["before_sha256"]
    print(entry["path"], "exact original" if exact else "later edits preserved; review required")
    plans.append((path,current,restored))
if args.apply:
    checkpoint = backup / ("before_restore_" + datetime.now().strftime("%Y%m%d_%H%M%S_%f"))
    for path,current,restored in plans:
        target = checkpoint / path.relative_to(root)
        target.parent.mkdir(parents=True,exist_ok=True)
        target.write_bytes(current)
    for path,current,restored in plans:
        assert path.read_bytes() == current, "Concurrent edit"
        path.write_bytes(restored)
    print("Cloak swap restored. Existing body swap and unrelated settings retained.")
else:
    print("Dry run only. Add --apply to restore.")
