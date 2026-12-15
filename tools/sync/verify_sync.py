import subprocess as sp
import tempfile
import pathlib
import runpy

P = pathlib.Path


def git(p, *args):
    return sp.check_output(["git", "-C", p, *args], stderr=sp.PIPE, text=True).strip()


def commit(p, t):
    (p / "tracked").write_text(t)
    git(p, "add", "tracked")
    git(
        p, "-c", "user.name=Test", "-c", "user.email=test@localhost", "commit", "-qm", t
    )
    return git(p, "rev-parse", "HEAD")


tmp = tempfile.TemporaryDirectory()
root = P(tmp.name).resolve()
r = root / "remote"
m = root / "main"
q = root / "tasks"
base = root / "state"
base.mkdir()
git(root, "init", "--bare", "-b", "main", r)
git(root, "clone", r, m)
first = commit(m, "first")
git(m, "push", "origin", "main")
ns = runpy.run_path(str(P(__file__).with_name("tufty-sync")))["sync"].__globals__
ns.update(MAIN=m, TASKS=q, REMOTE=str(r), BASE=base, FILE_POLICY="always")
ns["save"]("repos.json", {"main": str(m)})
start = ns["start"]
sync = ns["sync"]
fetch = ns["fetch"]
for role in ["codex", "claude"]:
    start(role, "test")
a = q / "codex/test"
b = q / "claude/test"
ah = commit(a, "a")
bh = commit(b, "b")
assert sync(a, first, "codex").startswith("published")
assert sync(b, first, "claude").startswith("published")
assert (
    git(r, "rev-parse", "codex/test") == ah and git(r, "rev-parse", "claude/test") == bh
)
assert git(r, "rev-parse", "main") == first
git(a, "push", "origin", "HEAD:main")
(m / "mine").write_text("safe")
assert sync(m, fetch(m), "").startswith("paused") and (m / "mine").read_text() == "safe"
(m / "mine").rename(root / "mine")
assert sync(m, fetch(m), "").startswith("updated") and git(m, "rev-parse", "HEAD") == ah
git(b, "switch", "main")
local = commit(b, "private")
assert (
    sync(b, ah, "claude").startswith("paused") and git(b, "rev-parse", "HEAD") == local
)
git(b, "remote", "set-url", "origin", "wrong")
try:
    sync(b, ah, "claude")
except ns["Stop"]:
    pass
else:
    raise AssertionError("wrong remote allowed")
git(a, "switch", "-c", "claude/test", "origin/main")
commit(a, "conflict")
assert sync(a, ah, "codex").startswith("paused")
try:
    sync(a, ah, "claude")
except ns["Stop"]:
    pass
else:
    raise AssertionError("non-fast-forward allowed")
assert git(r, "rev-parse", "claude/test") == bh
assert git(r, "rev-parse", "main") == ah
tmp.cleanup()
print("sync checks passed")
