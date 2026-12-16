"""Private, offline migration checks. Never writes to a source or installs a restore."""
import argparse
import collections
import hashlib
import json
import os
from pathlib import Path
import shutil
import stat
import subprocess
import sys


def require(ok, detail):
    if not ok:
        raise ValueError(detail)


def regular(path):
    attrs = path.lstat()
    require(not (stat.S_ISLNK(attrs.st_mode) or
                 getattr(attrs, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT),
            f"Linked files and folders are unsupported: {path.name}")
    require(stat.S_ISDIR(attrs.st_mode) or stat.S_ISREG(attrs.st_mode), "Unsupported file type")


def inventory(root):
    regular(root)
    for path in sorted(root.iterdir()):
        regular(path)
        if path.is_dir():
            yield from inventory(path)
        else:
            yield path


def sha(path):
    with path.open("rb") as handle:
        return hashlib.file_digest(handle, "sha256").hexdigest()


def stopped():
    if os.name == "nt":
        for exe in ("valheim.exe", "valheim_server.exe"):
            listing = subprocess.check_output(["tasklist.exe", "/FI", "IMAGENAME eq " + exe, "/FO", "CSV", "/NH"])
            require(exe.encode() not in listing.lower(), "Stop Valheim and local dedicated servers before copying saves.")


def fresh(destination, roots):
    for root in roots:
        require(not destination.resolve().is_relative_to(root.resolve()), "Choose an output outside every source")
    destination.mkdir(exist_ok=False)
    regular(destination)


def copy(source, target):
    target.parent.mkdir(parents=True, exist_ok=True)
    with source.open("rb") as src, target.open("xb") as dst:
        shutil.copyfileobj(src, dst, 1024 * 1024)
        dst.flush()
        os.fsync(dst.fileno())


def sources(world, characters, be, extras):
    require(world.suffix.lower() == ".db", "Select a world .db file")
    roots = [(world, "worlds_local/" + world.name),
             (world.with_suffix(".fwl"), "worlds_local/" + world.with_suffix(".fwl").name)]
    for character in characters:
        require(character.suffix.lower() == ".fch", "Expected a character .fch")
        roots.append((character, "characters_local/" + character.name))
    regular(be)
    for folder in ("config", "plugins", "core", "patchers"):
        path = be / folder
        if folder == "patchers" and not path.exists():
            continue
        require(path.is_dir(), "Missing BepInEx " + folder)
        roots.append((path, "BepInEx/" + folder))
    for extra in extras:
        roots.append((extra, "sidecars/" + extra.name))
    paths = {}
    seen = set()
    for root, name in roots:
        regular(root)
        if name.startswith(("worlds_local/", "characters_local/")):
            require(root.is_file() and root.stat().st_size > 0, "Missing or empty save: " + root.name)
        for file in inventory(root) if root.is_dir() else [root]:
            key = name if file == root else name + "/" + file.relative_to(root).as_posix()
            require(key.casefold() not in seen, "Duplicate backup destination: " + key)
            seen.add(key.casefold())
            paths[key] = file
    return paths


def fingerprints(paths):
    return {name: sha(file) for name, file in paths.items()}


def create(world, characters, be, extras, out):
    stopped()
    paths = sources(world, characters, be, extras)
    before = fingerprints(paths)
    fresh(out, [world.parent, be, *extras, *(p.parent for p in characters)])
    for name, source in paths.items():
        copy(source, out / "payload" / name)
    stopped()
    require(before == fingerprints(sources(world, characters, be, extras)),
            "Source changed during backup. Discard the incomplete copy and repeat while stopped.")
    require(before == tree(out / "payload"), "Backup verification failed")
    # A verified manifest is written last. A partial directory is never a valid backup.
    data = json.dumps({"version": 1, "files": before}, sort_keys=True, indent=2).encode()
    with (out / "manifest.json").open("xb") as handle:
        handle.write(data)
    with (out / "manifest.sha256").open("x", encoding="ascii") as handle:
        handle.write(hashlib.sha256(data).hexdigest())
    return verify(out)


def tree(root):
    return fingerprints({p.relative_to(root).as_posix(): p for p in inventory(root)})


def verify(bundle):
    regular(bundle)
    manifest, digest = bundle / "manifest.json", bundle / "manifest.sha256"
    regular(manifest)
    regular(digest)
    data = manifest.read_bytes()
    require(hashlib.sha256(data).hexdigest() == digest.read_text(encoding="ascii"), "Damaged manifest")
    doc = json.loads(data)
    require(isinstance(doc, dict) and doc.get("version") == 1, "Unrecognized backup version")
    actual = tree(bundle / "payload")
    require(actual == doc.get("files"), "Missing, changed or extra backup files")
    worlds = [n for n in actual if n.startswith("worlds_local/") and n.lower().endswith(".db")]
    require(len(worlds) == 1 and worlds[0][:-3]+".fwl" in actual, "Missing matched world pair")
    return actual


def restore(bundle, out):
    files = verify(bundle)
    fresh(out, [bundle])
    # Only copy paths discovered in the verified payload, never paths supplied by JSON.
    marker = out / "RESTORE_INCOMPLETE"
    marker.write_text("Do not use this directory until verification finishes.",encoding="ascii")
    for name in files:
        copy(bundle / "payload" / name, out / name)
    result = tree(out)
    result.pop(marker.name)
    require(result == files, "Restore verification failed. Do not use this directory.")
    marker.unlink()
    return files


def read_report(path):
    raw = path.read_bytes()
    data, marker, seal = raw.rpartition(b"sha256\t")
    require(marker and data.endswith(b"\n") and seal.strip().lower() == hashlib.sha256(data).hexdigest().encode(),
            "Missing or invalid report checksum. Run kt_migration_preview again.")
    rows = [tuple(line.split("\t")) for line in data.decode("utf8").replace("\r\n", "\n").split("\n") if line]
    require(rows and len(rows[0]) == 5 and rows[0][:2] == ("KT migration preview", "2") and
            rows[0][2] in ("world", "character") and rows[-1][0] == "coverage", "Unsupported or incomplete preview")
    require([r[2:] for r in rows if r[:2] == ("summary", "review flags")] ==
            [(str(sum(r[0]=="review" for r in rows)),)], "Inconsistent review totals")
    objects = {}
    evidence = collections.Counter()
    holds = collections.Counter()
    for row in rows[1:]:
        if row[0] == "object":
            require(len(row)>=5 and len(row)%2 and row[1] not in objects, "Invalid or duplicate world object")
            details = dict(zip(row[3::2], row[4::2]))
            require(len(details)*2 == len(row)-3 and "prefab" not in details, "Duplicate object field")
            objects[row[1]] = {"prefab":row[2], **details}
        elif row[0]=="review":
            holds[row[1]] += 1
            evidence[row] += 1
        elif row[0] not in ("coverage", "build"):
            evidence[row] += 1
    return rows[0], objects, evidence, holds


def classify(objects, evidence, holds, accept_eggs):
    """Separate expendable stacks from unrelated evidence at the same location."""
    remaining = holds.copy()
    eggs = collections.Counter()
    waived = collections.Counter()
    for row, copies in evidence.items():
        kind = row[0]
        if kind in ("inventory stack", "dropped stack") and len(row)==8:
            _, uid, prefab, quantity = row[:4]
            flag = "legacy or missing item" if kind=="inventory stack" else "legacy prefab"
            if kind=="dropped stack":
                obj = objects.get(uid, {})
                if obj.get("prefab")!=prefab or obj.get("tamed")!="False":
                    continue
        elif kind=="local character stack" and len(row)==7:
            _, prefab, quantity = row[:3]
            flag, uid = "character legacy or missing item", prefab
        else:
            continue
        if prefab!="NeckEgg_LMTY" or not quantity.isdecimal() or int(quantity)<1:
            continue
        eggs[kind] += copies*int(quantity)
        key = ("review",flag,uid)
        if accept_eggs:
            waived[key] = min(evidence[key], waived[key]+copies)
    for key, count in waived.items():
        remaining[key[1]] -= count
    return dict(+remaining), dict(eggs), sum(waived.values())


def compare(before, after, accept_eggs=False):
    left, a, first, old = read_report(before)
    right, b, second, new = read_report(after)
    require(left == right, "Scope, world or local character differs. Compare matching reports.")
    changes = []
    for uid in sorted(a.keys() | b.keys()):
        if uid not in b or uid not in a:
            changes.append(("removed" if uid not in b else "added", uid, (a.get(uid) or b[uid])["prefab"]))
            continue
        for key in sorted(a[uid].keys() | b[uid].keys()):
            if a[uid].get(key) != b[uid].get(key):
                changes.append(("changed",uid,key,a[uid].get(key),b[uid].get(key)))
    for kind, records in (("removed",first-second),("added",second-first)):
        for row, count in sorted(records.items()):
            changes.append((kind,count,*row))
    before_flags, before_eggs, waived = classify(a,first,old,accept_eggs)
    # Existing eggs after the switch still require attention. Never mask a lost
    # container, changed digest, unread stack or other row in the comparison.
    _, after_eggs, _ = classify(b,second,new,False)
    return {"scope": left[2], "before_flags": before_flags, "after_flags": dict(new),
            "neck_eggs_before": before_eggs, "neck_eggs_after": after_eggs,
            "accepted_baseline_egg_flags": waived, "changes": changes}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    modes = parser.add_subparsers(dest="mode", required=True)
    backup = modes.add_parser("backup")
    backup.add_argument("--world", type=Path, required=True)
    who = backup.add_mutually_exclusive_group(required=True)
    who.add_argument("--character", type=Path, action="append")
    who.add_argument("--world-only", action="store_true", help="Remote characters must be backed up independently")
    backup.add_argument("--bepinex", type=Path, required=True)
    backup.add_argument("--extra", type=Path, action="append", default=[])
    backup.add_argument("--out", type=Path, required=True)
    for mode in ("restore","verify"):
        sub = modes.add_parser(mode)
        sub.add_argument("bundle", type=Path)
        if mode=="restore":
            sub.add_argument("--out", type=Path, required=True)
    inspect = modes.add_parser("inspect")
    inspect.add_argument("report",type=Path)
    diff = modes.add_parser("compare")
    diff.add_argument("before", type=Path)
    diff.add_argument("after", type=Path)
    diff.add_argument("--out", type=Path, required=True)
    for command in (inspect,diff):
        command.add_argument("--accept-neck-egg-loss",action="store_true",
            help="Allow known NeckEgg_LMTY stacks in the baseline only. Never modifies saves or hides differences.")
    args = parser.parse_args()
    if args.mode=="inspect":
        header, objects, evidence, holds = read_report(args.report)
        holds, eggs, waived = classify(objects,evidence,holds,args.accept_neck_egg_loss)
        print(f"NeckEgg_LMTY quantities: {eggs}. Accepted baseline flags: {waived}.")
        print(f"{header[2]} report, {len(objects)} tracked objects, {sum(holds.values())} review flags")
        for category, count in sorted(holds.items()):
            print(f"  {category}  {count}")
        print("Private report verified. Review sidecars and every character separately.")
        return 2 if holds else 0
    if args.mode=="compare":
        report = compare(args.before, args.after, args.accept_neck_egg_loss)
        with args.out.open("x", encoding="utf8") as output:
            json.dump(report, output, indent=2)
        print(f"{len(report['changes'])} differences. Outstanding flags: {report['after_flags']}")
        print("Compare every character, external sidecars and escrow separately. No automatic clearance.")
        return 2 if report["changes"] or report["after_flags"] or report["before_flags"] else 0
    if args.mode=="backup":
        files = create(args.world,args.character or [],args.bepinex,args.extra,args.out)
    elif args.mode=="restore":
        files = restore(args.bundle,args.out)
    else:
        files = verify(args.bundle)
    print(f"Verified {len(files)} files including {sum(k.startswith('characters_local/') for k in files)} character saves. Keep this copy private.")
    return 0


if __name__=="__main__":
    try:
        sys.exit(main())
    except (ValueError, OSError, subprocess.SubprocessError) as error:
        sys.exit("Stopped: " + str(error))
