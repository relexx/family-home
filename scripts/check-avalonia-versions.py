"""All Avalonia packages must have the version of "Avalonia", and every project's lock file must be complete for them.

Dependabot restores without the Android workload. It once updated the Avalonia group without Avalonia.Android, and the
app crashed at start (#139); it can also drop the net10.0-android target from the Android lock file. This check fails
closed: any file it cannot read or does not understand is an error, never a skipped file.

Checked, with package IDs compared case-insensitively as NuGet does:
- Directory.Packages.props: every PackageVersion whose ID starts with "Avalonia" (AvaloniaUI.* included) has the
  version of Avalonia, unless it is in OWN_VERSIONING. Each ID is declared once, with a literal version.
- Every *.csproj below the root: it has a packages.lock.json next to it (lock files are on for all projects in
  Directory.Build.props); the lock file has a target for each of its target frameworks; each Avalonia PackageReference of
  the project is a direct dependency in every target framework of the lock file; no Avalonia PackageReference sets its
  own version (central package management only). A platform target (net10.0-android) needs a platform version of at
  least the project's SupportedOSPlatformVersion and, for Android, runtime-specific targets: a restore without the
  Android workload writes "net10.0-android1.0" without them (Dependabot, #157, #162).
- Every packages.lock.json: every resolved Avalonia package, transitive ones included, has the version of Avalonia,
  unless it is in OWN_VERSIONING.

  python3 -I scripts/check-avalonia-versions.py [--root DIR]   prints every problem, exits 1 if there is one
"""

import json
import os
import sys
import xml.etree.ElementTree as ET

# Versioned independently of Avalonia (Avalonia 12.2.2 requires Avalonia.BuildServices 12.0.0, Avalonia.Win32 12.2.2
# requires Avalonia.Angle.Windows.Natives 2.1.x). Exact IDs only: any other Avalonia* package must align or be added
# here on purpose.
OWN_VERSIONING = {"avaloniaui.diagnosticssupport", "avalonia.buildservices", "avalonia.angle.windows.natives"}
SKIP_DIRS = {".git", "bin", "obj", "node_modules"}

problems = []


def problem(where, text):
    problems.append(f"{where}: {text}")


def is_avalonia(package_id):
    return package_id.lower().startswith("avalonia")


def local(tag):
    return tag.rsplit("}", 1)[-1]


def parse_xml(path):
    try:
        with open(path, "rb") as f:
            data = f.read()
    except OSError as e:
        problem(path, f"cannot read ({e})")
        return None
    # No DTDs: project files never need one, and refusing them rules out entity expansion and external entities
    if b"<!doctype" in data.lower() or b"<!entity" in data.lower():
        problem(path, "contains a DOCTYPE or ENTITY declaration, which is not allowed")
        return None
    try:
        return ET.fromstring(data)
    except ET.ParseError as e:
        problem(path, f"cannot read as XML ({e})")
        return None


def read_lock(path):
    try:
        with open(path, encoding="utf-8") as f:
            lock = json.load(f)
    except (OSError, ValueError) as e:
        problem(path, f"cannot read as JSON ({e})")
        return None
    if not isinstance(lock, dict) or lock.get("version") != 2:
        problem(path, "is not a lock file of version 2")
        return None
    deps = lock.get("dependencies")
    if not isinstance(deps, dict) or not deps or not all(isinstance(v, dict) for v in deps.values()):
        problem(path, "has no targets")
        return None
    return deps


def declared_versions(props):
    root = parse_xml(props)
    if root is None:
        return {}
    versions = {}
    for el in root.iter():
        if local(el.tag) != "PackageVersion":
            continue
        package_id = el.get("Include") or el.get("Update") or ""
        if not is_avalonia(package_id):
            continue
        version = el.get("Version")
        if version is None:
            child = next((c for c in el if local(c.tag) == "Version"), None)
            version = child.text.strip() if child is not None and child.text else None
        key = package_id.lower()
        if el.get("Include") is None or not version or "$" in version:
            problem(props, f"{package_id}: needs Include and a literal Version")
        elif key in versions:
            problem(props, f"{package_id} is declared more than once")
        else:
            versions[key] = (package_id, version)
    return versions


def project_files(root):
    found = []
    for dirpath, dirnames, filenames in os.walk(root):
        dirnames[:] = sorted(d for d in dirnames if d not in SKIP_DIRS)
        found += [os.path.join(dirpath, f) for f in sorted(filenames) if f.endswith(".csproj")]
    return found


def check_project(csproj, expected):
    root = parse_xml(csproj)
    if root is None:
        return
    frameworks = []
    refs = []
    supported = None
    for el in root.iter():
        name = local(el.tag)
        if name == "SupportedOSPlatformVersion" and el.text:
            supported = el.text.strip()
        if name in ("TargetFramework", "TargetFrameworks") and el.text:
            frameworks += [t.strip() for t in el.text.split(";") if t.strip()]
        elif name == "PackageReference" and is_avalonia(el.get("Include") or el.get("Update") or ""):
            package_id = el.get("Include") or el.get("Update")
            overrides = [a for a in ("Version", "VersionOverride") if el.get(a)]
            overrides += [local(c.tag) for c in el if local(c.tag) in ("Version", "VersionOverride")]
            if el.get("Include") is None or overrides:
                problem(csproj, f"{package_id}: only Include without a version (central package management)")
            refs.append(package_id)
    if not frameworks or any("$" in f for f in frameworks):
        problem(csproj, f"needs a literal TargetFramework, found {frameworks or 'none'}")
        return
    lock_path = os.path.join(os.path.dirname(csproj), "packages.lock.json")
    if not os.path.isfile(lock_path):
        problem(csproj, "has no packages.lock.json next to it")
        return
    deps = read_lock(lock_path)
    if deps is None:
        return
    main_targets = [t for t in deps if "/" not in t]
    for fw in frameworks:
        # net10.0-android is written as net10.0-android36.0 in the lock file
        targets = [t for t in main_targets if t == fw or (t.startswith(fw) and t[len(fw):][:1].isdigit())]
        if not targets:
            problem(lock_path, f"has no target for {fw} (found {', '.join(sorted(deps)) or 'none'})")
        if "-" in fw:
            for target in targets:
                check_platform_target(csproj, lock_path, deps, fw, target, supported)
        for target in targets:
            present = {k.lower(): v for k, v in deps[target].items() if isinstance(v, dict)}
            for package_id in refs:
                entry = present.get(package_id.lower())
                if entry is None or entry.get("type") != "Direct":
                    problem(lock_path, f"{target}: {package_id} is referenced by the project but not a direct dependency")
    check_lock_versions(lock_path, deps, expected)


def version_tuple(text):
    try:
        return tuple(int(part) for part in text.split("."))
    except ValueError:
        return None


def check_platform_target(csproj, lock_path, deps, fw, target, supported):
    minimum = version_tuple(supported) if supported and "$" not in supported else None
    if minimum is None:
        problem(csproj, f"{fw} needs a literal SupportedOSPlatformVersion, found {supported or 'none'}")
        return
    actual = version_tuple(target[len(fw):])
    if actual is None or actual < minimum:
        problem(lock_path, f"{target}: platform version is below SupportedOSPlatformVersion {supported}; "
                           "restored without the platform workload?")
    if fw.endswith("-android") and not any(t.startswith(target + "/") for t in deps):
        problem(lock_path, f"{target}: no runtime-specific targets ({target}/android-*); "
                           "restored without the Android workload?")


def check_lock_versions(lock_path, deps, expected):
    for target, packages in sorted(deps.items()):
        for package_id, entry in sorted(packages.items()):
            if not is_avalonia(package_id) or package_id.lower() in OWN_VERSIONING:
                continue
            resolved = entry.get("resolved") if isinstance(entry, dict) else None
            if resolved != expected:
                problem(lock_path, f"{target}: {package_id} is {resolved}, expected {expected}")


def main(argv):
    root = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
    if argv[:1] == ["--root"] and len(argv) == 2:
        root = argv[1]
    elif argv:
        print(__doc__.strip().splitlines()[-1].strip(), file=sys.stderr)
        return 2
    props = os.path.join(root, "Directory.Packages.props")
    versions = declared_versions(props)
    expected = versions.get("avalonia", (None, None))[1]
    if expected is None:
        problem(props, "has no version for Avalonia")
    else:
        for package_id, version in sorted(versions.values()):
            if package_id.lower() not in OWN_VERSIONING and version != expected:
                problem(props, f"{package_id} is {version}, expected {expected} (the version of Avalonia)")
    projects = project_files(root)
    if not projects:
        problem(root, "contains no *.csproj")
    if expected is not None:
        for csproj in projects:
            check_project(csproj, expected)
    if problems:
        print("\n".join(os.path.relpath(p.split(": ", 1)[0], root) + ": " + p.split(": ", 1)[1] for p in problems))
        print(f"{len(problems)} problem(s). Update all Avalonia packages together (Directory.Packages.props), then run "
              "dotnet restore --force-evaluate, the Android project with the Android workload.")
        return 1
    print(f"All Avalonia packages are on {expected} ({len(projects)} projects and their lock files checked).")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
