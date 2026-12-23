#!/bin/sh
# Publishes the author's 24 Blitz review decisions (Approve/Reject rulings and trusted players)
# from this Mac to the live site on Fly, then restarts the machine so approved scores are promoted
# and rejected scores are removed from the public Blitz board (OAD-33; PRD 10 one-writer-per-file).
# Run from the repo folder:
#
#     sh deploy/publish-decisions.sh
#     sh deploy/publish-decisions.sh --dry-run      (validates locally, offline, no lock)
#     sh deploy/publish-decisions.sh --no-restart
#
# Only OneADay/App_Data/twentyfour-blitz-decisions.json ever leaves this machine. Live-owned files
# (twentyfour-blitz-board.json, twentyfour-blitz-games.json, metrics.json, subscribers.json, keys/)
# are never touched or overwritten.
set -eu

DRY_RUN=0
NO_RESTART=0

for arg in "$@"; do
    case "$arg" in
        --dry-run)    DRY_RUN=1 ;;
        --no-restart) NO_RESTART=1 ;;
        *)
            echo "Unknown option: $arg" >&2
            echo "Usage: sh deploy/publish-decisions.sh [--dry-run] [--no-restart]" >&2
            exit 1
            ;;
    esac
done

if [ ! -f fly.toml ]; then
    echo "Run this from the repo folder, where fly.toml is." >&2
    exit 1
fi

LOCAL="OneADay/App_Data/twentyfour-blitz-decisions.json"
REMOTE="/app/App_Data/twentyfour-blitz-decisions.json"
STAMP=$(date +%s)
REMOTE_TMP="/app/App_Data/twentyfour-blitz-decisions.json.tmp.${STAMP}.$$"

if [ ! -f "$LOCAL" ]; then
    echo "Missing $LOCAL. Make a ruling in /admin first." >&2
    exit 1
fi

LOCK_DIR=""
LOCK_OWNED=0

cleanup() {
    if [ "$LOCK_OWNED" -eq 1 ]; then
        LOCK_OWNED=0
        rmdir "$LOCK_DIR" 2>/dev/null || true
    fi
}
trap cleanup EXIT
trap 'cleanup; exit 130' INT
trap 'cleanup; exit 143' TERM
trap 'cleanup; exit 129' HUP

# Validate JSON strictly (System.Text.Json-compatible hyphenated GUIDs, no NaN/Infinity,
# no duplicate keys, strict top-level key names) before taking the lock or touching Fly.
LOCAL_SHA=$(python3 - "$LOCAL" <<'PY'
import hashlib, json, re, sys

path = sys.argv[1]
raw = open(path, "rb").read()

GUID_RE = re.compile(r"^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\Z")

def reject_constant(value):
    raise SystemExit(f"Invalid JSON constant: {value}")

def reject_duplicate_keys(pairs):
    obj = {}
    seen = set()
    for k, v in pairs:
        kl = k.lower()
        if kl in seen:
            raise SystemExit(f"Duplicate JSON key: {k!r}")
        seen.add(kl)
        obj[k] = v
    return obj

try:
    data = json.loads(
        raw.decode("utf-8"),
        parse_constant=reject_constant,
        object_pairs_hook=reject_duplicate_keys,
    )
except (UnicodeDecodeError, json.JSONDecodeError) as exc:
    raise SystemExit(f"Invalid JSON in {path}: {exc}")
if not isinstance(data, dict):
    raise SystemExit("Decisions file must be a JSON object.")

allowed_keys = {"Decisions", "ClearedPlayers"}
unknown = set(data.keys()) - allowed_keys
if unknown:
    raise SystemExit(f"Unexpected top-level key(s): {', '.join(sorted(unknown))}")

decisions = data.get("Decisions", {})
if not isinstance(decisions, dict):
    raise SystemExit("Decisions must be a JSON object.")
for k, v in decisions.items():
    if not isinstance(k, str) or not GUID_RE.match(k):
        raise SystemExit(f"Invalid GUID key in Decisions: {k!r}")
    if v not in ("Approved", "Rejected"):
        raise SystemExit(f"Invalid decision for {k}: {v!r}")

cleared = data.get("ClearedPlayers", [])
if not isinstance(cleared, list):
    raise SystemExit("ClearedPlayers must be a JSON array.")
for p in cleared:
    if not isinstance(p, str) or not GUID_RE.match(p):
        raise SystemExit(f"Invalid GUID in ClearedPlayers: {p!r}")

print(hashlib.sha256(raw).hexdigest())
PY
)

if [ "$DRY_RUN" -eq 1 ]; then
    echo "Dry run OK: $LOCAL is valid (sha256 $LOCAL_SHA)."
    exit 0
fi

# Shared publish lock across worktrees of this repo (matching publish-bank.sh).
if [ -n "${PUBLISH_DECISIONS_LOCK:-}" ]; then
    LOCK_DIR="$PUBLISH_DECISIONS_LOCK"
else
    COMMON_DIR=$(git rev-parse --git-common-dir 2>/dev/null || true)
    if [ -n "$COMMON_DIR" ]; then
        LOCK_DIR="$COMMON_DIR/publish-decisions.lock"
    else
        LOCK_DIR="OneADay/App_Data/.publish-decisions.lock"
    fi
fi

if ! mkdir "$LOCK_DIR" 2>/dev/null; then
    echo "Another publish-decisions run appears to be in progress ($LOCK_DIR exists)." >&2
    exit 1
fi
LOCK_OWNED=1

# Extracts a strict 64-hex sha256 matching the exact target path, stripping CRLF (\r)
# emitted by fly ssh console and ignoring any flyctl banners.
parse_remote_sha() {
    target="$1"
    awk -v p="$target" '{ sub(/\r$/, "") } length($1) == 64 && $1 ~ /^[0-9a-fA-F]+$/ && $2 == p { print tolower($1); exit }'
}

remote_probe() {
    target="$1"
    out=$(fly ssh console -C "sh -c 'if [ -f \"$target\" ]; then sha256sum \"$target\"; else echo MISSING_TARGET; fi'" </dev/null 2>/dev/null || true)
    sha=$(printf '%s\n' "$out" | parse_remote_sha "$target")
    if [ -n "$sha" ]; then
        printf '%s\n' "$sha"
    elif printf '%s\n' "$out" | tr -d '\r' | grep -Fxq "MISSING_TARGET"; then
        printf 'MISSING_TARGET\n'
    else
        printf '\n'
    fi
}

echo "Uploading $LOCAL to $REMOTE_TMP..."
if ! fly ssh sftp put "$LOCAL" "$REMOTE_TMP" </dev/null; then
    fly ssh console -C "rm -f $REMOTE_TMP" </dev/null 2>/dev/null || true
    echo "Upload failed." >&2
    exit 1
fi

TMP_PROBE=$(remote_probe "$REMOTE_TMP")
if [ "$TMP_PROBE" != "$LOCAL_SHA" ]; then
    fly ssh console -C "rm -f $REMOTE_TMP" </dev/null 2>/dev/null || true
    echo "Checksum mismatch after upload (expected $LOCAL_SHA, got ${TMP_PROBE:-empty})." >&2
    exit 1
fi

fly ssh console -C "mv $REMOTE_TMP $REMOTE" </dev/null || true
LIVE_PROBE=$(remote_probe "$REMOTE")
if [ "$LIVE_PROBE" = "$LOCAL_SHA" ]; then
    # Clean up any orphaned temp file if mv returned silently on an already-matching target.
    fly ssh console -C "rm -f $REMOTE_TMP" </dev/null 2>/dev/null || true
    echo "Published $LOCAL to $REMOTE."
elif [ -z "$LIVE_PROBE" ]; then
    echo "Swap result could not be confirmed (could not read remote file); $REMOTE may already be updated." >&2
    exit 1
else
    fly ssh console -C "rm -f $REMOTE_TMP" </dev/null 2>/dev/null || true
    echo "Swap failed: live $REMOTE was not replaced (state: $LIVE_PROBE)." >&2
    exit 1
fi

if [ "$NO_RESTART" -eq 1 ]; then
    echo "Skipped restart (--no-restart)."
    exit 0
fi

echo "Restarting Fly machine so Blitz decisions are applied..."
fly apps restart </dev/null
echo "Done."
