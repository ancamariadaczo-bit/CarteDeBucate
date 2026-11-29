"""Warns when line coverage of any backend project, or overall, is below a bar.

Usage: check-coverage.py <results-dir> <min-percent>

Reads every coverage.cobertura.xml under <results-dir>. A line counts as
covered when any test project covers it, so code tested from two projects is
counted once. Razor views (.cshtml) are left out: they are markup, covered
later by end-to-end tests, not by unit tests. Writes a summary to GITHUB_STEP_SUMMARY when it is set, and a
warning annotation on GitHub when coverage is below the bar. Low coverage does
not fail the run; only a missing report does.
"""

import glob
import os
import sys
import xml.etree.ElementTree as ElementTree


def resolve(sources, file_name):
    for source in sources:
        candidate = os.path.normpath(os.path.join(source, file_name))

        if os.path.exists(candidate):
            return candidate

    return os.path.normpath(os.path.join(sources[0], file_name))


def collect_lines(results_dir):
    lines = {}
    reports = glob.glob(
        os.path.join(results_dir, "**", "coverage.cobertura.xml"), recursive=True
    )

    for report in reports:
        root = ElementTree.parse(report).getroot()
        # File names are relative to a source folder that differs per report,
        # so resolve them to full paths before merging.
        sources = [s.text or "" for s in root.iter("source")] or [""]

        for package in root.iter("package"):
            for cls in package.iter("class"):
                file_name = resolve(sources, cls.get("filename"))

                if file_name.endswith(".cshtml"):
                    continue

                for line in cls.iter("line"):
                    key = (file_name, line.get("number"))
                    hits = int(line.get("hits", "0"))
                    lines.setdefault(key, (package.get("name"), 0))
                    lines[key] = (package.get("name"), max(lines[key][1], hits))

    return reports, lines


def main():
    if len(sys.argv) != 3:
        print(__doc__)
        return 2

    results_dir = sys.argv[1]
    bar = float(sys.argv[2])
    reports, lines = collect_lines(results_dir)

    if not reports:
        print(f"No coverage reports found under {results_dir}.")
        return 1

    per_project = {}

    for package, hits in lines.values():
        covered, total = per_project.get(package, (0, 0))
        per_project[package] = (covered + (hits > 0), total + 1)

    covered = sum(c for c, _ in per_project.values())
    total = sum(t for _, t in per_project.values())
    percent = 100.0 * covered / total if total else 100.0
    below = sorted(
        package
        for package, (c, t) in per_project.items()
        if 100.0 * c / t < bar
    )
    passed = percent >= bar and not below

    rows = ["| Project | Line coverage | Lines |", "| --- | ---: | ---: |"]

    for package in sorted(per_project):
        c, t = per_project[package]
        rows.append(f"| {package} | {100.0 * c / t:.1f}% | {c} / {t} |")

    rows.append(f"| **All** | **{percent:.1f}%** | {covered} / {total} |")
    if passed:
        verdict = f"Every project meets the bar of {bar:g}%."
    elif below:
        verdict = f"Below the bar of {bar:g}%: {', '.join(below)}."
    else:
        verdict = f"Line coverage {percent:.1f}% is below the bar of {bar:g}%."

    summary = (
        "## Backend line coverage\n\n"
        + "\n".join(rows)
        + f"\n\n{verdict}\n"
    )

    print(summary)

    step_summary = os.environ.get("GITHUB_STEP_SUMMARY")

    if step_summary:
        with open(step_summary, "a", encoding="utf-8") as handle:
            handle.write(summary)

    if not passed:
        message = verdict

        if os.environ.get("GITHUB_ACTIONS"):
            print(f"::warning title=Coverage below bar::{message}")
        else:
            print(f"WARNING: {message}")

    return 0


if __name__ == "__main__":
    sys.exit(main())
