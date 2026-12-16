"""Summarize individual ValPerfMonitor captures without pooling profiler modes."""
import argparse
import csv
from html.parser import HTMLParser
import json
from pathlib import Path


PROVIDERS = {
    "com.kratyr.taming", "com.kratyr.companions", "Zephyrfit.Taming", "meldurson.LetMeTameYou"
}


class ReportData(HTMLParser):
    def __init__(self):
        super().__init__()
        self.active = False
        self.parts = []

    def handle_starttag(self, tag, attrs):
        self.active = tag == "script" and dict(attrs).get("id") == "data"

    def handle_data(self, data):
        if self.active:
            self.parts.append(data)

    def handle_endtag(self, tag):
        if tag == "script":
            self.active = False


def rows(path):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream))


def sample_range(samples, key):
    values = [float(row[key]) for row in samples if row.get(key)]
    return [min(values), max(values)] if values else None


def summarize(path):
    data = ReportData()
    data.feed((path / "report.html").read_text(encoding="utf-8-sig"))
    capture = json.loads("".join(data.parts))
    samples = rows(path / "frames.csv")
    result = {key: capture[key] for key in (
        "session", "mode", "label", "started", "measuredSeconds", "frames", "excluded",
        "fps", "fps1low", "p50", "p95", "p99", "max", "rawAvg", "gcPerMin"
    )}
    result["folder"] = path.name
    result["sampledRanges"] = {key: sample_range(samples, key) for key in (
        "characters", "players", "is_server", "zdos", "instances", "heap_mb", "cpu_main_ms", "gpu_ms"
    )}
    result["events"] = sorted({r["events"] for r in samples if r.get("events")})
    result["network"] = {key: capture.get(key) for key in ("netPeers", "netOutKbs", "netInKbs")}
    result["allocMethod"] = capture.get("allocMethod") if capture["mode"] == "Allocations" else None
    owner_file = path / "summary_owners.csv"
    if owner_file.exists():
        metric = "avg_kb_per_frame" if capture["mode"] == "Allocations" else "avg_ms_per_frame"
        result["owners"] = [
            {"guid": row["guid"], "version": row["version"], metric: float(row[metric]),
             "calls_per_frame": float(row["calls_per_frame"])}
            for row in rows(owner_file) if row["guid"] in PROVIDERS
        ]
    spikes = rows(path / "spikes.csv") if (path / "spikes.csv").exists() else []
    if spikes:
        spike = max(spikes, key=lambda row: float(row["frame_ms"]))
        result["largestLoggedSpike"] = {k: spike.get(k) for k in (
            "session_s", "frame_ms", "likely_cause", "gc_in_frame", "trace_file"
        )}
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("captures", nargs="+", type=Path, help="Mode folders, or session folders containing mode folders")
    args = parser.parse_args()
    paths = []
    for folder in args.captures:
        if (folder / "report.html").is_file():
            paths.append(folder)
        else:
            children = sorted(p.parent for p in folder.glob("*/report.html"))
            if not children:
                parser.error(f"No capture reports found in {folder}")
            paths.extend(children)
    print(json.dumps([summarize(p) for p in dict.fromkeys(paths)], indent=2))


if __name__ == "__main__":
    main()
