#!/bin/sh
# Publishes the question bank and any new pictures to the live site on Fly, then restarts
# the machine so it reads the updated bank (PRD 11, requirement 13). Run from the repo folder:
#
#     sh deploy/publish-bank.sh
#     sh deploy/publish-bank.sh --dry-run
#     sh deploy/publish-bank.sh --no-restart
#
# Only OneADay/App_Data/teasers.json and the pictures it references in
# OneADay/App_Data/teaser-images/ ever leave this machine. Live-owned files (stats.json,
# rotation.json, metrics.json, subscribers.json, keys/) are never touched.
#
# Uploads go to temporary files first, teasers.json is checksum-verified before the atomic
# swap, and a local lock prevents two sessions from publishing at the same time.
set -eu

DRY_RUN=0
NO_RESTART=0

for arg in "$@"; do
    case "$arg" in
        --dry-run)    DRY_RUN=1 ;;
        --no-restart) NO_RESTART=1 ;;
        *)
            echo "Unknown option: $arg" >&2
            echo "Usage: sh deploy/publish-bank.sh [--dry-run] [--no-restart]" >&2
            exit 1
            ;;
    esac
done

if [ ! -f fly.toml ]; then
    echo "Run this from the repo folder, where fly.toml is." >&2
    exit 1
fi

BANK="OneADay/App_Data/teasers.json"
IMG_DIR="OneADay/App_Data/teaser-images"

if [ ! -f "$BANK" ]; then
    echo "Missing $BANK. Nothing to publish." >&2
    exit 1
fi

# One publisher at a time: mkdir is atomic on POSIX filesystems, so a second session
# stops loudly instead of colliding on the live volume.
LOCK_DIR="${PUBLISH_BANK_LOCK:-OneADay/App_Data/.publish-bank.lock}"
TMP_DIR=$(mktemp -d)
LOCK_OWNED=0

cleanup() {
    rm -rf "$TMP_DIR"
    if [ "$LOCK_OWNED" -eq 1 ]; then
        rmdir "$LOCK_DIR" 2>/dev/null || true
    fi
}
trap cleanup EXIT

if ! mkdir "$LOCK_DIR" 2>/dev/null; then
    echo "Another publish is already running (lock exists at $LOCK_DIR)." >&2
    echo "Wait for it to finish, or remove $LOCK_DIR if a previous run was interrupted." >&2
    exit 1
fi
LOCK_OWNED=1

NEEDED_IMAGES="$TMP_DIR/needed-images.txt"
META="$TMP_DIR/meta.txt"

# Validate JSON, required fields, unique IDs, and every referenced picture before touching Fly.
python3 - "$BANK" "$IMG_DIR" "$NEEDED_IMAGES" "$META" <<'PY'
import hashlib, json, os, re, sys

bank_path, img_dir, images_out, meta_out = sys.argv[1:5]

try:
    with open(bank_path, "rb") as f:
        raw = f.read()
    data = json.loads(raw.decode("utf-8"))
except Exception as e:
    sys.stderr.write(f"Invalid JSON in {bank_path}: {e}\n")
    sys.exit(1)

if not isinstance(data, list) or len(data) == 0:
    sys.stderr.write(f"{bank_path} must be a non-empty JSON array of teasers.\n")
    sys.exit(1)

safe_name = re.compile(r"^[A-Za-z0-9._-]+$")
seen_ids = set()
images = set()
errors = []

for idx, item in enumerate(data):
    label = f"entry #{idx + 1}"
    if not isinstance(item, dict):
        errors.append(f"{label}: expected an object.")
        continue

    tid = item.get("Id")
    if not isinstance(tid, str) or not tid.strip():
        errors.append(f"{label}: missing Id.")
    elif tid in seen_ids:
        errors.append(f"{label}: duplicate Id {tid}.")
    else:
        seen_ids.add(tid)

    q = item.get("Question")
    if not isinstance(q, str) or not q.strip():
        errors.append(f"{label} ({tid or 'no id'}): empty Question.")

    a = item.get("Answer")
    if not isinstance(a, str) or not a.strip():
        errors.append(f"{label} ({tid or 'no id'}): empty Answer.")

    img = item.get("ImageFileName")
    if img is not None and str(img).strip() != "":
        name = str(img).strip()
        if not safe_name.match(name) or ".." in name:
            errors.append(f"{label}: unsafe ImageFileName '{name}'.")
            continue
        full = os.path.join(img_dir, name)
        if not os.path.isfile(full) or os.path.getsize(full) == 0:
            errors.append(f"{label} ({item.get('Date', 'no date')}): missing picture {full}.")
        else:
            images.add(name)

if errors:
    sys.stderr.write("Bank validation failed:\n")
    for err in errors:
        sys.stderr.write(f"  - {err}\n")
    sys.exit(1)

sha = hashlib.sha256(raw).hexdigest()
with open(images_out, "w", encoding="utf-8") as f:
    for name in sorted(images):
        f.write(name + "\n")

with open(meta_out, "w", encoding="utf-8") as f:
    f.write(f"{len(data)} {len(images)} {sha}\n")
PY

read -r TEASER_COUNT IMAGE_COUNT LOCAL_SHA < "$META"

if [ "$DRY_RUN" -eq 1 ]; then
    echo "Dry run OK: $TEASER_COUNT teasers, $IMAGE_COUNT referenced pictures, sha256 $LOCAL_SHA."
    exit 0
fi

TAG="$$.$(date +%s)"
REMOTE_IMAGES="$TMP_DIR/remote-images.txt"

# List pictures already on the volume so we only upload new ones and avoid sftp "file exists" errors.
fly ssh console -C "sh -c 'mkdir -p /app/App_Data/teaser-images && ls -1 /app/App_Data/teaser-images'" \
    | tr -d '\r' > "$REMOTE_IMAGES"

UPLOADED_IMAGES=0
while IFS= read -r img; do
    [ -n "$img" ] || continue
    if grep -Fxq "$img" "$REMOTE_IMAGES"; then
        continue
    fi
    remote_tmp="/app/App_Data/teaser-images/$img.uploading.$TAG"
    remote_dst="/app/App_Data/teaser-images/$img"
    fly ssh sftp put "$IMG_DIR/$img" "$remote_tmp"
    fly ssh console -C "sh -c 'mv $remote_tmp $remote_dst'"
    UPLOADED_IMAGES=$((UPLOADED_IMAGES + 1))
done < "$NEEDED_IMAGES"

REMOTE_BANK_TMP="/app/App_Data/teasers.json.uploading.$TAG"
fly ssh sftp put "$BANK" "$REMOTE_BANK_TMP"

REMOTE_SHA=$(fly ssh console -C "sh -c 'sha256sum $REMOTE_BANK_TMP'" | awk '{print $1}' | tr -d '\r')
if [ "$REMOTE_SHA" != "$LOCAL_SHA" ]; then
    echo "Checksum mismatch after upload (local $LOCAL_SHA, remote ${REMOTE_SHA:-empty}). Aborting swap." >&2
    fly ssh console -C "sh -c 'rm -f $REMOTE_BANK_TMP'" || true
    exit 1
fi

fly ssh console -C "sh -c 'cp -p /app/App_Data/teasers.json /app/App_Data/teasers.json.prev 2>/dev/null || true; mv $REMOTE_BANK_TMP /app/App_Data/teasers.json'"

if [ "$NO_RESTART" -eq 0 ]; then
    fly apps restart
    echo "Published $TEASER_COUNT teasers ($UPLOADED_IMAGES new pictures) and restarted the live site."
else
    echo "Published $TEASER_COUNT teasers ($UPLOADED_IMAGES new pictures). Restart skipped (--no-restart)."
fi
