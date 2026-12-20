#!/bin/sh
# Publishes the question bank and any new or updated pictures to the live site on Fly, then
# restarts the machine so it reads the updated bank (PRD 11, requirement 13). Run from the
# repo folder:
#
#     sh deploy/publish-bank.sh
#     sh deploy/publish-bank.sh --dry-run          (checks this bank only, offline, no lock)
#     sh deploy/publish-bank.sh --no-restart
#     sh deploy/publish-bank.sh --first-publish    (only for a disk with no bank yet)
#
# Only OneADay/App_Data/teasers.json and the pictures it references in
# OneADay/App_Data/teaser-images/ ever leave this machine. Live-owned files (stats.json,
# rotation.json, metrics.json, subscribers.json, keys/) are never touched.
#
# Before anything is uploaded, the live bank is read and every question on it must still be in
# this one: published questions are only edited, never removed, so a missing one means this is
# the wrong bank, such as a worktree's made-up one, or an out-of-date copy. Just before the swap,
# the live bank must still be the one that was read. Uploads go to temporary files first, and
# both pictures and teasers.json are checksum-verified before and after moving into place. A lock
# shared by every worktree of this repository stops two sessions from publishing at the same time.
set -eu

DRY_RUN=0
NO_RESTART=0
FIRST_PUBLISH=0

for arg in "$@"; do
    case "$arg" in
        --dry-run)       DRY_RUN=1 ;;
        --no-restart)    NO_RESTART=1 ;;
        --first-publish) FIRST_PUBLISH=1 ;;
        *)
            echo "Unknown option: $arg" >&2
            echo "Usage: sh deploy/publish-bank.sh [--dry-run] [--no-restart] [--first-publish]" >&2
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

TMP_DIR=$(mktemp -d)
LOCK_DIR=""
LOCK_OWNED=0

cleanup() {
    rm -rf "$TMP_DIR"
    if [ "$LOCK_OWNED" -eq 1 ]; then
        LOCK_OWNED=0
        rmdir "$LOCK_DIR" 2>/dev/null || true
    fi
}
trap cleanup EXIT
trap 'cleanup; exit 130' INT
trap 'cleanup; exit 143' TERM
trap 'cleanup; exit 129' HUP

NEEDED_IMAGES="$TMP_DIR/needed-images.txt"
META="$TMP_DIR/meta.txt"

# Validate JSON, strict TeaserStore/System.Text.Json schema types, unique IDs, and every
# referenced picture before taking the publish lock or touching Fly.
python3 - "$BANK" "$IMG_DIR" "$NEEDED_IMAGES" "$META" <<'PY'
import datetime, hashlib, json, os, re, sys

bank_path, img_dir, images_out, meta_out = sys.argv[1:5]

def reject_constant(value):
    raise ValueError(f"Invalid JSON constant: {value}")

def reject_duplicate_keys(pairs):
    obj = {}
    seen = set()
    for k, v in pairs:
        kl = k.lower()
        if kl in seen:
            raise ValueError(f"duplicate key '{k}'")
        seen.add(kl)
        obj[k] = v
    return obj

try:
    with open(bank_path, "rb") as f:
        raw = f.read()
    data = json.loads(
        raw.decode("utf-8"),
        parse_constant=reject_constant,
        object_pairs_hook=reject_duplicate_keys,
    )
except Exception as e:
    sys.stderr.write(f"Invalid JSON in {bank_path}: {e}\n")
    sys.exit(1)

if not isinstance(data, list) or len(data) == 0:
    sys.stderr.write(f"{bank_path} must be a non-empty JSON array of teasers.\n")
    sys.exit(1)

guid_re = re.compile(r"^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\Z")
date_re = re.compile(r"^[0-9]{4}-[0-9]{2}-[0-9]{2}\Z")
safe_name = re.compile(r"^[A-Za-z0-9][A-Za-z0-9._-]*\Z")
valid_difficulties = {"easy", "medium", "hard", "diabolical"}
optional_string_fields = ("ImageAlt", "Hint", "Solution", "NotAccepted", "SuggestedBy")
seen_ids = set()
images = {}
errors = []

def get_ci(obj, key):
    low = key.lower()
    for k, v in obj.items():
        if k.lower() == low:
            return True, v
    return False, None

for idx, item in enumerate(data):
    label = f"entry #{idx + 1}"
    if not isinstance(item, dict):
        errors.append(f"{label}: expected an object.")
        continue

    _, tid = get_ci(item, "Id")
    norm_id = None
    if not isinstance(tid, str) or tid == "":
        errors.append(f"{label}: missing Id.")
    elif not guid_re.match(tid):
        errors.append(f"{label}: invalid Guid Id '{tid}' (expected canonical hyphenated UUID).")
    else:
        norm_id = tid.lower()
        if norm_id in seen_ids:
            errors.append(f"{label}: duplicate Id {norm_id}.")
        else:
            seen_ids.add(norm_id)

    id_tag = norm_id or (tid if isinstance(tid, str) and tid else "no id")

    has_date, date_val = get_ci(item, "Date")
    if not has_date or not isinstance(date_val, str) or not date_re.match(date_val):
        errors.append(f"{label} ({id_tag}): invalid Date '{date_val}' (expected YYYY-MM-DD).")
    else:
        try:
            datetime.date.fromisoformat(date_val)
        except ValueError:
            errors.append(f"{label} ({id_tag}): invalid Date '{date_val}' (expected YYYY-MM-DD).")

    has_diff, diff_val = get_ci(item, "Difficulty")
    if has_diff:
        ok_str = isinstance(diff_val, str) and diff_val.lower() in valid_difficulties
        ok_int = isinstance(diff_val, int) and not isinstance(diff_val, bool) and diff_val in (0, 1, 2, 3)
        if not (ok_str or ok_int):
            errors.append(f"{label} ({id_tag}): invalid Difficulty '{diff_val}'.")

    for bool_field in ("Pinned", "NoClosenessMeter"):
        has_b, b_val = get_ci(item, bool_field)
        if has_b and not isinstance(b_val, bool):
            errors.append(f"{label} ({id_tag}): {bool_field} must be true or false.")

    has_tags, tags_val = get_ci(item, "Tags")
    if has_tags:
        if not isinstance(tags_val, list) or not all(isinstance(t, str) for t in tags_val):
            errors.append(f"{label} ({id_tag}): Tags must be a list of strings.")

    for str_field in optional_string_fields:
        has_s, s_val = get_ci(item, str_field)
        if has_s and s_val is not None and not isinstance(s_val, str):
            errors.append(f"{label} ({id_tag}): {str_field} must be a string or null.")

    _, q = get_ci(item, "Question")
    if not isinstance(q, str) or not q.strip():
        errors.append(f"{label} ({id_tag}): empty Question.")

    _, a = get_ci(item, "Answer")
    if not isinstance(a, str) or not a.strip():
        errors.append(f"{label} ({id_tag}): empty Answer.")

    _, img = get_ci(item, "ImageFileName")
    if img is not None and img != "":
        if not isinstance(img, str):
            errors.append(f"{label} ({id_tag}): ImageFileName must be a string.")
            continue
        if not safe_name.match(img) or ".." in img:
            errors.append(f"{label} ({id_tag}): unsafe ImageFileName '{img}'.")
            continue
        full = os.path.join(img_dir, img)
        if not os.path.isfile(full) or os.path.getsize(full) == 0:
            errors.append(f"{label} ({id_tag}): missing picture {full}.")
        elif img not in images:
            with open(full, "rb") as img_f:
                images[img] = hashlib.sha256(img_f.read()).hexdigest()

if errors:
    sys.stderr.write("Bank validation failed:\n")
    for err in errors:
        sys.stderr.write(f"  - {err}\n")
    sys.exit(1)

sha = hashlib.sha256(raw).hexdigest()
with open(images_out, "w", encoding="utf-8") as f:
    for name in sorted(images):
        f.write(f"{images[name]} {name}\n")

with open(meta_out, "w", encoding="utf-8") as f:
    f.write(f"{len(data)} {len(images)} {sha}\n")
PY

read -r TEASER_COUNT IMAGE_COUNT LOCAL_SHA < "$META"

TEASER_WORD="teasers"
if [ "$TEASER_COUNT" -eq 1 ]; then
    TEASER_WORD="teaser"
fi

if [ "$DRY_RUN" -eq 1 ]; then
    REF_WORD="pictures"
    if [ "$IMAGE_COUNT" -eq 1 ]; then
        REF_WORD="picture"
    fi
    echo "Dry run OK: $TEASER_COUNT $TEASER_WORD, $IMAGE_COUNT referenced $REF_WORD, sha256 $LOCAL_SHA."
    echo "(The check against the live bank runs when publishing.)"
    exit 0
fi

# One publisher at a time: mkdir is atomic on POSIX filesystems, so a second session
# stops loudly instead of colliding on the live volume. The lock lives in the repository's
# shared git folder, which every worktree has in common: each worktree has an App_Data of its
# own, so a lock there would only ever stop sessions in the same folder. Outside git, it falls
# back to this folder's App_Data.
if [ -n "${PUBLISH_BANK_LOCK:-}" ]; then
    LOCK_DIR="$PUBLISH_BANK_LOCK"
elif GIT_COMMON=$(git rev-parse --git-common-dir 2>/dev/null) && GIT_COMMON=$(CDPATH= cd -- "$GIT_COMMON" >/dev/null && pwd); then
    LOCK_DIR="$GIT_COMMON/publish-bank.lock"
else
    LOCK_DIR="OneADay/App_Data/.publish-bank.lock"
fi

if ! mkdir "$LOCK_DIR" 2>/dev/null; then
    echo "Another publish is already running (lock exists at $LOCK_DIR)." >&2
    echo "Wait for it to finish, or remove $LOCK_DIR if a previous run was interrupted." >&2
    exit 1
fi
LOCK_OWNED=1

# Extract a 64-hex sha256 for an exact remote path from a file holding fly ssh console output,
# ignoring any extra banner or notice lines fly may print. Uses length($1) == 64 for classic awk.
parse_remote_sha() {
    awk -v target="$2" '
        { sub(/\r$/, "") }
        NF >= 2 && length($1) == 64 && $1 ~ /^[0-9a-fA-F]+$/ {
            path = $0
            sub(/^[ \t]*[0-9a-fA-F]+[ \t]+/, "", path)
            if (path == target) {
                print tolower($1)
                exit
            }
        }
    ' "$1"
}

remote_sha256() {
    target="$1"
    out_file="$TMP_DIR/sha-out.txt"
    fly ssh console -C "sh -c 'sha256sum $target'" </dev/null > "$out_file" || return 1
    parse_remote_sha "$out_file" "$target"
}

# The live bank, read before anything is uploaded: every question on it must be in this bank.
LIVE_BANK="$TMP_DIR/live-teasers.json"
LIVE_SHA=""
if fly ssh sftp get /app/App_Data/teasers.json "$LIVE_BANK" </dev/null >/dev/null 2>"$TMP_DIR/get-errors.txt" \
        && [ -s "$LIVE_BANK" ]; then
    if [ "$FIRST_PUBLISH" -eq 1 ]; then
        echo "Cannot use --first-publish: /app/App_Data/teasers.json already exists on the live disk. Re-run without --first-publish." >&2
        exit 1
    fi
    python3 - "$BANK" "$LIVE_BANK" "$TMP_DIR/live-check.txt" "$TMP_DIR/live-sha.txt" <<'PY'
import hashlib, json, sys

local_path, live_path, summary_path, sha_path = sys.argv[1:5]

def reject_constant(value):
    raise ValueError(f"Invalid JSON constant: {value}")

with open(live_path, "rb") as f:
    raw_live = f.read()
try:
    live = json.loads(raw_live.decode("utf-8"), parse_constant=reject_constant)
except Exception as e:
    sys.stderr.write(f"The live bank isn't valid JSON ({e}), so nothing was published.\n")
    sys.exit(1)
if not isinstance(live, list):
    sys.stderr.write("The live bank isn't a JSON array, so nothing was published.\n")
    sys.exit(1)

with open(local_path, encoding="utf-8") as f:
    local = json.load(f)

def get_ci(item, key):
    low = key.lower()
    for k, v in item.items():
        if k.lower() == low:
            return v
    return None

def norm_id(item):
    v = get_ci(item, "Id")
    return str(v).strip().lower() if v is not None else ""

live_by_id = {norm_id(t): t for t in live if isinstance(t, dict) and norm_id(t)}
local_by_id = {norm_id(t): t for t in local if isinstance(t, dict) and norm_id(t)}
missing = [t for tid, t in live_by_id.items() if tid not in local_by_id]
if missing:
    sys.stderr.write(
        f"This bank is missing {len(missing)} of the {len(live_by_id)} questions on the live site, "
        "so nothing was published.\n")
    for t in sorted(missing, key=lambda t: str(get_ci(t, "Date") or ""))[:5]:
        sys.stderr.write(f"  - {get_ci(t, 'Date') or 'no date'}  {get_ci(t, 'Id')}\n")
    if len(missing) > 5:
        sys.stderr.write(f"  - and {len(missing) - 5} more\n")
    sys.stderr.write(
        "Published questions are only ever edited, never removed, so this is the wrong bank: "
        "a worktree's made-up one, or an out-of-date copy. Publish from the folder with the real "
        "bank, or bring this one up to date first.\n")
    sys.exit(1)

new = sum(1 for tid in local_by_id if tid not in live_by_id)
changed = sum(1 for tid, t in local_by_id.items() if tid in live_by_id and t != live_by_id[tid])
q_word = "question" if len(live_by_id) == 1 else "questions"
with open(summary_path, "w", encoding="utf-8") as f:
    f.write(f"Live check OK: the live site has {len(live_by_id)} {q_word}, and this bank has all "
            f"of them, with {new} new and {changed} changed.\n")
with open(sha_path, "w", encoding="utf-8") as f:
    f.write(hashlib.sha256(raw_live).hexdigest() + "\n")
PY
    read -r LIVE_SHA < "$TMP_DIR/live-sha.txt"
    cat "$TMP_DIR/live-check.txt"
elif [ "$FIRST_PUBLISH" -eq 1 ]; then
    # Confirm the live file truly does not exist (requiring explicit ABSENT output so a
    # silent io.EOF exit-0 from fly ssh console cannot fake an empty disk).
    ABSENT_OUT="$TMP_DIR/absent-out.txt"
    if ! fly ssh console -C "sh -c 'test ! -e /app/App_Data/teasers.json && echo ABSENT'" </dev/null > "$ABSENT_OUT" 2>"$TMP_DIR/first-check-errors.txt" \
            || ! tr -d '\r' < "$ABSENT_OUT" | grep -Fxq "ABSENT"; then
        echo "Cannot use --first-publish: /app/App_Data/teasers.json already exists on the live disk, or the live machine could not be reached." >&2
        cat "$TMP_DIR/first-check-errors.txt" >&2
        exit 1
    fi
    echo "No live bank to check against (--first-publish)."
else
    echo "Couldn't read the live bank, so this one can't be checked against it. Nothing was published." >&2
    cat "$TMP_DIR/get-errors.txt" >&2
    echo "Only for a disk with no bank yet, run it again with --first-publish." >&2
    exit 1
fi

TAG="$$.$(date +%s)"
REMOTE_IMAGES_RAW="$TMP_DIR/remote-images-raw.txt"

# Check remote pictures by SHA-256 so missing OR in-place edited images upload and unchanged ones skip.
# Written directly to a file (not piped) so a failed fly ssh console stops immediately under set -e.
fly ssh console -C "sh -c 'mkdir -p /app/App_Data/teaser-images && for f in /app/App_Data/teaser-images/*; do if [ -f \"\$f\" ]; then sha256sum \"\$f\"; fi; done'" \
    </dev/null > "$REMOTE_IMAGES_RAW"

# Read needed images on FD 3 and give every fly command </dev/null so real `fly ssh` cannot
# swallow remaining lines from the picture list.
UPLOADED_IMAGES=0
exec 3< "$NEEDED_IMAGES"
while IFS=' ' read -r img_sha img <&3; do
    [ -n "$img" ] || continue
    remote_dst="/app/App_Data/teaser-images/$img"
    existing_sha=$(parse_remote_sha "$REMOTE_IMAGES_RAW" "$remote_dst")
    if [ "$existing_sha" = "$img_sha" ]; then
        continue
    fi
    remote_tmp="/app/App_Data/teaser-images/$img.uploading.$TAG"
    if ! fly ssh sftp put "$IMG_DIR/$img" "$remote_tmp" </dev/null; then
        fly ssh console -C "sh -c 'rm -f $remote_tmp'" </dev/null || true
        exec 3<&-
        exit 1
    fi
    uploaded_sha=$(remote_sha256 "$remote_tmp" || true)
    if [ "$uploaded_sha" != "$img_sha" ]; then
        echo "Checksum mismatch after uploading picture $img (local $img_sha, remote ${uploaded_sha:-empty}). Aborting." >&2
        fly ssh console -C "sh -c 'rm -f $remote_tmp'" </dev/null || true
        exec 3<&-
        exit 1
    fi
    fly ssh console -C "sh -c 'mv $remote_tmp $remote_dst'" </dev/null || true
    moved_sha=$(remote_sha256 "$remote_dst" || true)
    if [ "$moved_sha" != "$img_sha" ]; then
        echo "Picture $img couldn't be confirmed after move; aborting before updating the bank." >&2
        fly ssh console -C "sh -c 'rm -f $remote_tmp'" </dev/null || true
        exec 3<&-
        exit 1
    fi
    UPLOADED_IMAGES=$((UPLOADED_IMAGES + 1))
done
exec 3<&-

# Skip bank upload, backup, and swap when this exact bank is already live (e.g., picture-only
# update or re-run after an unconfirmed swap), so teasers.json.prev stays the real previous bank.
if [ -n "$LIVE_SHA" ] && [ "$LOCAL_SHA" = "$LIVE_SHA" ]; then
    echo "Live bank already matches local teasers.json; skipping bank swap and preserving teasers.json.prev."
else
    REMOTE_BANK_TMP="/app/App_Data/teasers.json.uploading.$TAG"
    if ! fly ssh sftp put "$BANK" "$REMOTE_BANK_TMP" </dev/null; then
        fly ssh console -C "sh -c 'rm -f $REMOTE_BANK_TMP'" </dev/null || true
        exit 1
    fi

    REMOTE_SHA=$(remote_sha256 "$REMOTE_BANK_TMP" || true)
    if [ "$REMOTE_SHA" != "$LOCAL_SHA" ]; then
        echo "Checksum mismatch after upload (local $LOCAL_SHA, remote ${REMOTE_SHA:-empty}). Aborting swap." >&2
        fly ssh console -C "sh -c 'rm -f $REMOTE_BANK_TMP'" </dev/null || true
        exit 1
    fi

    SWAP_NEEDED=1
    # The live bank must still be the one checked above: if another publish landed meanwhile, this
    # bank was checked against an old one (unless it landed this exact bank already).
    if [ -n "$LIVE_SHA" ]; then
        NOW_SHA=$(remote_sha256 "/app/App_Data/teasers.json" || true)
        if [ -z "$NOW_SHA" ]; then
            echo "Couldn't read the live bank before swapping, so nothing was swapped." >&2
            fly ssh console -C "sh -c 'rm -f $REMOTE_BANK_TMP'" </dev/null || true
            exit 1
        elif [ "$NOW_SHA" = "$LOCAL_SHA" ]; then
            echo "Live bank already matches local teasers.json; skipping backup and swap."
            fly ssh console -C "sh -c 'rm -f $REMOTE_BANK_TMP'" </dev/null || true
            SWAP_NEEDED=0
        elif [ "$NOW_SHA" != "$LIVE_SHA" ]; then
            echo "The live bank changed while this was publishing, so nothing was swapped." >&2
            echo "Run it again to check against the new live bank." >&2
            fly ssh console -C "sh -c 'rm -f $REMOTE_BANK_TMP'" </dev/null || true
            exit 1
        fi
        if [ "$SWAP_NEEDED" -eq 1 ]; then
            fly ssh console -C "sh -c '([ ! -f /app/App_Data/teasers.json ] || cp -p /app/App_Data/teasers.json /app/App_Data/teasers.json.prev) && mv $REMOTE_BANK_TMP /app/App_Data/teasers.json'" </dev/null || true
        fi
    else
        fly ssh console -C "sh -c '[ ! -e /app/App_Data/teasers.json ] && mv $REMOTE_BANK_TMP /app/App_Data/teasers.json'" </dev/null || true
    fi

    if [ "$SWAP_NEEDED" -eq 1 ]; then
        # Confirm the swap directly from the live file rather than trusting fly ssh's exit code:
        # a dropped connection can exit 1 after mv already succeeded, or exit 0 (io.EOF) without running mv.
        POST_OUT="$TMP_DIR/post-swap-out.txt"
        AFTER_SHA=""
        POST_MISSING=0
        if fly ssh console -C "sh -c 'if [ -e /app/App_Data/teasers.json ]; then sha256sum /app/App_Data/teasers.json; else echo MISSING_TARGET; fi'" </dev/null > "$POST_OUT"; then
            AFTER_SHA=$(parse_remote_sha "$POST_OUT" "/app/App_Data/teasers.json")
            if [ -z "$AFTER_SHA" ] && tr -d '\r' < "$POST_OUT" | grep -Fxq "MISSING_TARGET"; then
                POST_MISSING=1
            fi
        fi

        if [ "$AFTER_SHA" = "$LOCAL_SHA" ]; then
            :
        elif [ "$POST_MISSING" -eq 0 ] && [ -z "$AFTER_SHA" ]; then
            echo "Swap result couldn't be confirmed (couldn't read /app/App_Data/teasers.json); the new bank may already be live." >&2
            exit 1
        else
            echo "Backup or swap failed; live bank was not replaced." >&2
            fly ssh console -C "sh -c 'rm -f $REMOTE_BANK_TMP'" </dev/null || true
            exit 1
        fi
    fi
fi

PIC_WORD="pictures"
if [ "$UPLOADED_IMAGES" -eq 1 ]; then
    PIC_WORD="picture"
fi

if [ "$NO_RESTART" -eq 0 ]; then
    fly apps restart </dev/null
    echo "Published $TEASER_COUNT $TEASER_WORD ($UPLOADED_IMAGES new $PIC_WORD) and restarted the live site."
else
    echo "Published $TEASER_COUNT $TEASER_WORD ($UPLOADED_IMAGES new $PIC_WORD). Restart skipped (--no-restart)."
fi
