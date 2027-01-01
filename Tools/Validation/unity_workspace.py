"""Persistent, repository-specific Unity copy. All paths written here are outside the source tree."""
import hashlib
import json
import os
from pathlib import Path
import stat
import subprocess
import tempfile
from contextlib import contextmanager
from datetime import datetime, timezone
from uuid import uuid4


def read(path):
    return path.read_text(encoding="utf-8-sig")


def write(path, data):
    """Never publish a half-written manifest or summary."""
    tmp = path.with_name("." + path.name + "." + uuid4().hex)
    tmp.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")
    os.replace(tmp, path)


def require(condition, message):
    if not condition:
        raise RuntimeError(message)


def workspace(root, parent):
    parent = (parent or Path.home() / "UnityValidation").expanduser().resolve()
    key = hashlib.sha256(os.fsencode(os.path.normcase(str(root)))).hexdigest()[:12]
    home = parent / ("Unity-" + key)
    require(not home.resolve().is_relative_to(root), "Output must be outside the repository")
    home.mkdir(parents=True, exist_ok=True)
    for name in ("Projects", "Results"):
        path = home / name
        require(path.resolve() == path, "Unexpected linked directory: " + str(path))
        path.mkdir(exist_ok=True)
    return home


@contextmanager
def exclusive(home):
    # OS locks disappear on process exit. Keep the file itself to avoid unlink races.
    with (home / "runner.lock").open("a+b") as stream:
        if stream.tell() == 0:
            stream.write(b"0")
            stream.flush()
        stream.seek(0)
        try:
            if os.name == "nt":
                import msvcrt
                msvcrt.locking(stream.fileno(), msvcrt.LK_NBLCK, 1)
            else:
                import fcntl
                fcntl.flock(stream, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError as exc:
            raise RuntimeError("Workspace busy: " + str(home)) from exc
        yield


def new_run(home, suite):
    prefix = datetime.now(timezone.utc).strftime("%Y%m%d-%H%M%S-") + suite + "-"
    return Path(tempfile.mkdtemp(prefix=prefix, dir=home / "Results"))


def fingerprint(path):
    s = path.lstat()
    require(stat.S_ISREG(s.st_mode), "Not a regular file: " + str(path))
    return [s.st_size, s.st_mtime_ns, s.st_ctime_ns, s.st_ino]


def digest(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def checked(base, name):
    rel = Path(name)
    require(not rel.anchor and ".." not in rel.parts and len(rel.parts) >= 2 and
            rel.parts[0] in {"Assets", "Packages", "ProjectSettings", "Tools"},
            "Invalid managed file: " + name)
    path = base / rel
    require(path.resolve() == path and not path.is_symlink(), "Linked path: " + str(path))
    return path


def inputs(root):
    data = subprocess.check_output(
        ["git", "ls-files", "--cached", "--others", "--exclude-standard", "-z", "--",
         "Assets", "Packages", "ProjectSettings", "Tools/Validation"], cwd=root)
    names = set()
    for name in data.decode("utf-8").split("\0"):
        if name and checked(root, name).exists():
            names.add(name)
    require({"Packages/manifest.json", "ProjectSettings/ProjectVersion.txt"} <= names,
            "Incomplete Git input list")
    return names


def sync(root, home, out, version, clean=False, rehash=False, required=()):
    state = home / "current.json"
    previous = {} if clean or not state.exists() else json.loads(read(state))
    reuse = previous.get("version") == version and previous.get("schema") == 1
    if reuse:
        token = previous["project"]
        require(len(token) == 12 and all(c in "0123456789abcdef" for c in token), "Bad project id")
        project = home / "Projects" / token
        require(project.resolve() == project and
                read(project / "TargetMaskMigrationTestCopy.marker") == str(root),
                "Unrecognized copy. Use --clean")
        require(not (project / "Temp/UnityLockfile").exists(),
                "Unity copy open or stale UnityLockfile. Close it or use --clean.")
        require(not (project / ".sync-in-progress").exists(), "Interrupted sync. Use --clean.")
    else:
        # A fresh generation never deletes an old cache or its evidence.
        project = home / "Projects" / uuid4().hex[:12]
        project.mkdir()
        (project / "TargetMaskMigrationTestCopy.marker").write_text(str(root), encoding="utf-8")
    names = inputs(root)
    missing = set(required) - names
    require(not missing, "Missing suite inputs: " + ", ".join(sorted(missing)))
    prior = previous["files"] if reuse else {}
    files, copied, removed, repaired = {}, [], [], []
    flag = project / ".sync-in-progress"
    flag.touch(exist_ok=False)
    # Only remove files listed in our own previous manifest. Never walk Library or Temp.
    for name in sorted(prior.keys() - names, reverse=True):
        dest = checked(project, name)
        if dest.exists():
            require(dest.is_file(), "Expected a managed file: " + name)
            dest.unlink()
            removed.append(name)
            parent = dest.parent
            while parent.parent != project:
                try:
                    parent.rmdir()
                except OSError:
                    break
                parent = parent.parent
    for name in sorted(names):
        src, dst = checked(root, name), checked(project, name)
        old = prior.get(name, {})
        source_stat = fingerprint(src)
        sha = old["sha"] if not rehash and old.get("src") == source_stat else digest(src)
        target_stat = fingerprint(dst) if dst.exists() else None
        target_sha = None
        if target_stat is not None:
            target_sha = old["sha"] if not rehash and old.get("dst") == target_stat else digest(dst)
        if sha != target_sha:
            dst.parent.mkdir(parents=True, exist_ok=True)
            tmp = dst.with_name("." + uuid4().hex)
            with src.open("rb") as source, tmp.open("xb") as target:
                h = hashlib.sha256()
                for chunk in iter(lambda: source.read(1024 * 1024), b""):
                    target.write(chunk)
                    h.update(chunk)
            require(h.hexdigest() == sha and fingerprint(src) == source_stat,
                    "Source changed during sync: " + name)
            os.replace(tmp, dst)
            target_stat = fingerprint(dst)
            copied.append(name)
            if old.get("sha") == sha:
                repaired.append(name)
        files[name] = dict(src=source_stat, dst=target_stat, sha=sha)
    report = dict(project=str(project), reused=reuse, rehash=rehash, total=len(files),
                  copied=copied, removed=removed, repaired=repaired, unchanged=len(files)-len(copied))
    write(out / "source.json", {name: info["sha"] for name, info in files.items()})
    write(out / "sync.json", report)
    if not reuse or files != prior:
        write(state, dict(schema=1, version=version, project=project.name, files=files))
    flag.unlink()
    return project, report
