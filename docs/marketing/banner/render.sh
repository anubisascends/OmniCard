#!/bin/sh
# Regenerates the banner SVG, the print PDF (33in x 81in) and a preview PNG with headless Chrome.
# Usage: sh render.sh   (from this folder; needs Python with `qrcode` and Google Chrome)
set -e
cd "$(dirname "$0")"
CHROME="${CHROME:-/c/Program Files/Google/Chrome/Application/chrome.exe}"
TMP="$(mktemp -d)"
python make_banner.py OmniCard-banner-33x81.svg
python - "$TMP" <<'PY'
import sys
tmp = sys.argv[1]
svg = open("OmniCard-banner-33x81.svg", encoding="utf-8").read()
open(f"{tmp}/preview.html", "w", encoding="utf-8").write(
    "<!doctype html><meta charset=utf-8><style>html,body{margin:0;background:#000}"
    "svg{width:1100px;height:2700px;display:block}</style>" + svg)
open(f"{tmp}/print.html", "w", encoding="utf-8").write(
    "<!doctype html><meta charset=utf-8><style>@page{size:33in 81in;margin:0}html,body{margin:0}"
    "svg{width:33in;height:81in;display:block}</style>" + svg)
PY
TMPW="$(cygpath -m "$TMP" 2>/dev/null || echo "$TMP")"
"$CHROME" --headless=new --disable-gpu --hide-scrollbars --virtual-time-budget=15000 --window-size=1100,2700 \
  --screenshot="$PWD/OmniCard-banner-preview.png" "file:///$TMPW/preview.html" 2>/dev/null
"$CHROME" --headless=new --disable-gpu --no-pdf-header-footer --virtual-time-budget=15000 \
  --print-to-pdf="$PWD/OmniCard-banner-33x81.pdf" "file:///$TMPW/print.html" 2>/dev/null
rm -rf "$TMP"
ls -la OmniCard-banner-*
