#!/usr/bin/env bash
# Offline sweep: run the production PMX converter (ModelCompatibilityProbe
# --verify) over every PMX file under a directory and record per-model results.
#
# Usage: bash tools/sweep_pmx_models.sh <model-root> <output-tsv>
set -u

ROOT='G:/美丽水世界模型替换'
GAME='D:/Program Files/Steam/steamapps/common/Subnautica'
MONO='/d/Program Files/Unity 2019.4.36f1c1/Editor/Data/MonoBleedingEdge/bin/mono.exe'
CSC='/d/Program Files/Unity 2019.4.36f1c1/Editor/Data/MonoBleedingEdge/lib/mono/4.5/csc.exe'
MANAGED="$GAME/Subnautica_Data/Managed"
MODELS="$1"
OUT="$2"
TMP=$(mktemp -d "${TMPDIR:-/tmp}/mms-sweep-XXXXXXXX")
trap 'rm -rf "$TMP"' EXIT

"$MONO" "$CSC" -nologo -codepage:65001 -out:"$TMP/ModelCompatibilityProbe.exe" \
  -reference:"$MANAGED/UnityEngine.dll" -reference:"$MANAGED/UnityEngine.CoreModule.dll" \
  "$ROOT/src/PlayerModelReplacer/PmxModel.cs" "$ROOT/tools/ModelCompatibilityProbe.cs" || exit 2
cp "$MANAGED/UnityEngine.dll" "$MANAGED/UnityEngine.CoreModule.dll" \
   "$MANAGED/UnityEngine.SharedInternalsModule.dll" "$TMP/" 2>/dev/null

printf 'status\tmodel\tresult\n' > "$OUT"
mapfile -d '' FILES < <(find "$MODELS" -iname '*.pmx' -print0)
total=${#FILES[@]}
i=0
for f in "${FILES[@]}"; do
  i=$((i + 1))
  printf '%s' "$f" > "$TMP/path.txt"
  log="$TMP/log.txt"
  "$MONO" "$TMP/ModelCompatibilityProbe.exe" "@$TMP/path.txt" --verify > "$log" 2>&1
  code=$?
  line=$(grep -E '^(MODEL |SECONDARY |CHECK FAILED|Unhandled|PROBE)' "$log" | tail -1 | tr '\t' ' ')
  [ -z "$line" ] && line=$(tail -1 "$log")
  if [ $code -eq 0 ]; then
    printf 'OK\t%s\t%s\n' "$f" "$line" >> "$OUT"
  else
    printf 'FAIL(%d)\t%s\t%s\n' "$code" "$f" "$line" >> "$OUT"
  fi
  printf '[%d/%d] %s\n' "$i" "$total" "$(basename "$f")" >&2
done
awk -F'\t' 'NR>1{c[$1]++} END{for(k in c) print k, c[k]}' "$OUT" >&2
