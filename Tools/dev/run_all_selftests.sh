#!/bin/zsh
# Runs every self-test suite of the debug build, each on its own throwaway library, and prints what failed.
# Used by the Full test workflow; runs the same on a Mac at a desk. Every screen's output stays off.
# Usage: Tools/dev/run_all_selftests.sh [report folder]   LIMIT=<seconds> per suite (default 300), ONLY=<suite>.
# Suites that need a camera, a second display or real files of the church's are skipped by the suites themselves.
set -u
cd "${0:A:h}/../.."
swift build || exit 1
BIN=$(swift build --show-bin-path)/CueScreens
WORK=${1:-$(mktemp -d -t screens-alltests)}
mkdir -p "$WORK"
LIMIT=${LIMIT:-300}
fail=0

# ONLY=<name prefix> runs just the suites whose names start with it (ONLY=UI, ONLY=BUNDLE).
ONLY=${ONLY:-}

# Runs the app with the given environment until it quits or LIMIT passes. $1 is the suite's name.
run() {
  local name=$1; shift
  [[ -n $ONLY && $name != $ONLY* ]] && return 1
  local lib="$WORK/$name-library"; mkdir -p "$lib"
  env CUESCREENS_LIBRARY="$lib" "$@" "$BIN" >"$WORK/$name.log" 2>&1 &
  local pid=$!
  for i in {1..$LIMIT}; do kill -0 $pid 2>/dev/null || break; sleep 1; done
  if kill -0 $pid 2>/dev/null; then kill $pid; sleep 1; kill -9 $pid 2>/dev/null; echo "$name: still running after $LIMIT s, stopped"; fail=1; return 1; fi
  wait $pid; local code=$?
  # A quit by NSApp.terminate is 0; a crash shows as a signal.
  if (( code > 128 )); then echo "$name: crashed (signal $((code - 128))), log: $WORK/$name.log"; tail -30 "$WORK/$name.log"; fail=1; return 1; fi
  return 0
}

# Prints "name: N of M passed" for a report and fails on any false check or tool error.
summarize() {
  python3 - "$1" "$2" <<'PY' || fail=1
import json, sys
name, path = sys.argv[1], sys.argv[2]
try:
    r = json.load(open(path))
except Exception as e:
    print(f"{name}: no readable report ({e})"); sys.exit(1)
checks, failed = 0, []
# Readings where false is the right answer: arrows typed into a box with words in it edit the words, and
# nothing is live once the screens are cleared; a deleted presentation doesn't come back.
WANT_FALSE = {"arrowtest/typed_box_right/handled", "transitiontest/delete_probe/slide_set", "deleteshown/came_back"}
def walk(v, where):
    global checks
    if isinstance(v, bool):
        checks += 1
        if v == (where in WANT_FALSE): failed.append(where)
    elif isinstance(v, dict):
        if "tool" in v and "error" in v:
            checks += 1
            if v["error"]: failed.append(f"{v['tool']}: {str(v.get('result'))[:200]}")
            return
        for k, x in v.items():
            if k == "failed": continue
            walk(x, f"{where}/{k}" if where else k)
    elif isinstance(v, list):
        for i, x in enumerate(v): walk(x, where)
walk(r, "")
print(f"{name}: {checks - len(failed)} of {checks} passed" + ("" if not failed else "\n  failed:\n    " + "\n    ".join(failed)))
sys.exit(1 if failed or checks == 0 else 0)
PY
}

# Files the import suites read: twelve numbered pictures, a zip of pictures and a three page PDF, all drawn here.
FIX="$WORK/fixtures"; mkdir -p "$FIX/loose"
python3 - "$FIX" <<'PY'
import sys, zlib, struct, zipfile, os
fix = sys.argv[1]
def png(path, rgb):
    w, h = 64, 36
    raw = b"".join(b"\x00" + bytes(rgb) * w for _ in range(h))
    def chunk(t, d): return struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d) & 0xffffffff)
    open(path, "wb").write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0))
                           + chunk(b"IDAT", zlib.compress(raw)) + chunk(b"IEND", b""))
for i in range(1, 13): png(f"{fix}/loose/{i}.png", (i * 20 % 256, 80, 160))
with zipfile.ZipFile(f"{fix}/canva.zip", "w") as z:
    for i in range(1, 4):
        p = f"{fix}/z{i}.png"; png(p, (200, i * 60, 40)); z.write(p, f"{i}.png"); os.remove(p)
# A plain three page PDF, one word per page.
objs = ["<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R 5 0 R 7 0 R] /Count 3 >>"]
for n, word in enumerate(["One", "Two", "Three"]):
    page, content = 3 + n * 2, 4 + n * 2
    objs.append(f"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 640 360] /Contents {content} 0 R /Resources << /Font << /F1 9 0 R >> >> >>")
    s = f"BT /F1 48 Tf 240 160 Td ({word}) Tj ET"
    objs.append(f"<< /Length {len(s)} >>\nstream\n{s}\nendstream")
objs.append("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>")
out, offs = b"%PDF-1.4\n", []
for i, o in enumerate(objs, 1):
    offs.append(len(out)); out += f"{i} 0 obj\n{o}\nendobj\n".encode()
x = len(out)
out += f"xref\n0 {len(objs) + 1}\n0000000000 65535 f \n".encode() + b"".join(f"{o:010d} 00000 n \n".encode() for o in offs)
out += f"trailer\n<< /Size {len(objs) + 1} /Root 1 0 R >>\nstartxref\n{x}\n%%EOF\n".encode()
open(f"{fix}/deck.pdf", "wb").write(out)
PY

echo "== Main regression suite"
run BUGFIX CUESCREENS_BUGFIXTEST="$WORK/bugfix.json" && summarize BUGFIX "$WORK/bugfix.json"

echo "== Mac keys and commands"
run MACKEYS CUESCREENS_MACKEYSTEST="$WORK/mackeys.json" && summarize MACKEYS "$WORK/mackeys.json"

echo "== Builds"
mkdir -p "$WORK/builds"
run BUILDS CUESCREENS_BUILDSTEST="$WORK/builds" && summarize BUILDS "$WORK/builds/report.json"

echo "== Importing pictures, zips and PDFs; playlist export"
cp -R "$FIX" "$WORK/library-files"
run LIBRARY CUESCREENS_LIBRARYTEST="$WORK/library-files" && summarize LIBRARY "$WORK/library-files/report.json"

echo "== Playlist files between libraries"
mkdir -p "$WORK/bundle"
run BUNDLE-source CUESCREENS_BUNDLETEST="$WORK/bundle" CUESCREENS_BUNDLESTEP=source && summarize BUNDLE-source "$WORK/bundle/source.json"
run BUNDLE-dest CUESCREENS_BUNDLETEST="$WORK/bundle" CUESCREENS_BUNDLESTEP=dest && summarize BUNDLE-dest "$WORK/bundle/dest.json"

echo "== Slide copy and paste"
run CLIP CUESCREENS_CLIPTEST="$WORK/clip.json" && summarize CLIP "$WORK/clip.json"

echo "== Every assistant tool, and the checks that ride on it"
mkdir -p "$WORK/display" "$WORK/text" "$WORK/design" "$WORK/transition"
cp Tools/dev/all_tools.json "$WORK/tools.json"
run TOOLS CUESCREENS_TOOLTEST="$WORK/tools.json" CUESCREENS_DISPLAYTEST="$WORK/display" CUESCREENS_TEXTTEST="$WORK/text" \
    CUESCREENS_DESIGNTEST="$WORK/design" CUESCREENS_TRANSITIONTEST="$WORK/transition" CUESCREENS_KEYTEST=1 \
    CUESCREENS_ARROWTEST=1 CUESCREENS_DROPTEST=1 CUESCREENS_COUNTDOWNTEST=1 CUESCREENS_SETUPSTRESS=1 \
  && summarize TOOLS "$WORK/tools.json.out"

echo "== Every menu command, and every button, switch and field in each window and sheet"
if [[ -z $ONLY || UI == $ONLY* ]]; then
LIMIT=$(( LIMIT > 1600 ? LIMIT : 1600 )) run UI CUESCREENS_UITEST="$WORK/ui.json"
if [[ -f "$WORK/ui.json" ]]; then
  summarize UI "$WORK/ui.json"
  python3 -c "import json,sys; r=json.load(open(sys.argv[1])); print(f\"UI: pressed {r['pressed']} in {r['windows']} windows; {r['menuCommands']} menu commands\"); [print('  fault:', f) for f in r['faults']]" "$WORK/ui.json"
  python3 -c "import json,sys; r=json.load(open(sys.argv[1])); ls=[l for l in r['log'] if not l.startswith('leaving')]; print('\n'.join('  ' + l for l in ls[:60]))" "$WORK/ui.json"
else
  echo "UI: no report; it stopped at: $(cat "$WORK/ui.json.progress" 2>/dev/null)"; fail=1
  echo "  its last steps:"; tail -25 "$WORK/ui.json.steps" 2>/dev/null | sed 's/^/  /' 
fi
fi

if [[ -z $ONLY || VIEWS == $ONLY* ]]; then
echo "== Every settings page and sheet opens without freezing"
lib="$WORK/VIEWS-library"; mkdir -p "$lib"
env CUESCREENS_LIBRARY="$lib" CUESCREENS_VIEWTEST=1 CUESCREENS_FREEZELOG="$WORK/views.log" "$BIN" >"$WORK/VIEWS.log" 2>&1 &
pid=$!
for i in {1..$LIMIT}; do
  grep -qx done "$WORK/views.log" 2>/dev/null && break
  kill -0 $pid 2>/dev/null || break
  sleep 1
done
if ! kill -0 $pid 2>/dev/null; then echo "VIEWS: the app quit or crashed while opening $(tail -1 "$WORK/views.log" 2>/dev/null)"; tail -30 "$WORK/VIEWS.log"; fail=1
else
  kill $pid
  python3 - "$WORK/views.log" <<'PY' || fail=1
import sys, re
lines = open(sys.argv[1]).read().split("\n")
lags = [(m.group(1), float(m.group(2))) for l in lines if (m := re.match(r"(\S+) worst lag ([\d.]+)", l))]
bad = [f"{n} ({s:.2f} s)" for n, s in lags if s >= 1.0]
done = "done" in lines
print(f"VIEWS: {len(lags) - len(bad)} of {len(lags)} opened without a freeze" + ("" if done else "; did not finish") + (f"; slow: {', '.join(bad)}" if bad else ""))
sys.exit(0 if done and not bad and lags else 1)
PY
fi
fi

echo "Reports and logs: $WORK"
exit $fail
