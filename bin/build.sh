#!/usr/bin/env bash
# bin/build.sh — build bản chạy Windows ngay trong WSL, máy chạy không cần cài .NET.
# Để lại bản publish ở artifacts/publish/win-x64. In ZIP=<đường dẫn>; có makensis thì build thêm bộ cài
# (installer/SimplePhotoManager.nsi) và in SETUP=<đường dẫn>, không có thì cảnh báo, chỉ ra zip.
# Phiên bản (docs/architecture.md §11): VERSION + số commit. Bản dev X.Y.Z-dev.<số commit>+<sha7>, HEAD có tag vX.Y.Z
# thì X.Y.Z+<sha7>; còn thay đổi chưa commit thì thêm .dirty. Tên zip là phiên bản đó, đổi + thành -.
# Mã thoát: 0 xong, 1 VERSION hoặc tag sai, 3 không biên dịch được (cả makensis lỗi), 75 thiếu SDK, repo nông
# hoặc khôi phục thư viện lỗi.
set -uo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/dotnet-env.sh" || exit 75

require_sdk

VERSION="$(tr -d '[:space:]' <VERSION 2>/dev/null)"
if [[ ! "$VERSION" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
  echo "$(basename "$0"): VERSION sai: '$VERSION' (cần dạng X.Y.Z)" >&2
  exit 1
fi
SHALLOW="$(git rev-parse --is-shallow-repository)" || exit 75
if [[ "$SHALLOW" == "true" ]]; then
  echo "$(basename "$0"): repo nông, số commit sai" >&2
  exit 75
fi
COUNT="$(git rev-list --count HEAD)" || exit 75
SHA="$(git rev-parse --short=7 HEAD)" || exit 75

TAGS="$(git tag --points-at HEAD --list 'v*')" || exit 75
if [[ -z "$TAGS" ]]; then
  INFO="$VERSION-dev.$COUNT+$SHA"
elif grep -qxF "v$VERSION" <<<"$TAGS"; then
  INFO="$VERSION+$SHA"
else
  echo "$(basename "$0"): tag $(tr '\n' ' ' <<<"$TAGS")không khớp VERSION $VERSION" >&2
  exit 1
fi
[[ -z "$(git status --porcelain)" ]] || INFO+=".dirty"

NAME="SimplePhotoManager-${INFO//+/-}-win-x64"
OUT="artifacts/publish/win-x64"
SETUP="artifacts/${NAME/%-win-x64/-Setup}.exe"
FILES="artifacts/installer-files.nsh"
# artifacts/ được giữ giữa các lần chạy (AGENT_CLEAN_KEEP): xoá bản publish, zip, bộ cài cũ để không lọt file của lần
# trước. installer-build.iss là file của bộ cài Inno cũ.
rm -rf "$OUT" && rm -f artifacts/SimplePhotoManager-*win-x64*.zip artifacts/SimplePhotoManager-*-Setup.exe "$FILES" \
  artifacts/installer-build.iss || exit 75

# Lược (PublishTrimmed, trong SimplePhotoManager.App.csproj), không ReadyToRun: bản cài ~75 MB thay vì ~95 MB, mở app
# vẫn nhanh (PHOTO-6.1, decisions.md).
publish_win src/SimplePhotoManager.App "$OUT" -p:Configuration=Release -p:DebugType=none -p:DebugSymbols=false \
  -p:Version="$VERSION" -p:FileVersion="$VERSION.$COUNT" -p:InformationalVersion="$INFO" \
  -p:IncludeSourceRevisionInInformationalVersion=false
# Bỏ file chỉ dành cho công cụ gỡ lỗi (PHOTO-5.15), không cần để chạy app: PDB của thư viện native (SkiaSharp,
# HarfBuzzSharp, ~100 MB); bộ đọc PDB (DiaSymReader); DAC và debugger của runtime (mscordaccore, mscordbi); công cụ
# ghi dump khi crash (createdump). Danh sách cố định, không xoá theo mẫu rộng hơn. Bộ cài cũng dọn đúng các tên này.
find "$OUT" -type f -name '*.pdb' -delete || exit 75
rm -f "$OUT"/Microsoft.DiaSymReader.Native.*.dll "$OUT"/mscordaccore*.dll "$OUT/mscordbi.dll" "$OUT/createdump.exe" || exit 75
echo "SIZE_MB=$(du -sm "$OUT" | cut -f1)"
python3 - "$OUT" "artifacts/$NAME.zip" "$NAME" <<'PY' || exit 75
import pathlib, sys, zipfile
source, target, top = pathlib.Path(sys.argv[1]), sys.argv[2], sys.argv[3]
with zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED) as archive:
    for path in sorted(p for p in source.rglob("*") if p.is_file()):
        archive.write(path, f"{top}/{path.relative_to(source)}")
PY
echo "ZIP=$ROOT/artifacts/$NAME.zip"

if ! command -v makensis >/dev/null; then
  echo "$(basename "$0"): CẢNH BÁO: không có makensis (sudo apt install nsis), chỉ ra zip, không có bộ cài" >&2
  exit 0
fi
# Danh sách file cho bộ cài: thư mục nông trước (để tạo), từng file, rồi thư mục sâu trước (để bản gỡ xoá khi trống).
python3 - "$OUT" "$FILES" <<'PY' || exit 75
import pathlib, sys
source, target = pathlib.Path(sys.argv[1]).resolve(), sys.argv[2]
def nsis(text):
    return '"' + text.replace("$", "$$").replace('"', '$\\"') + '"'
def win(path):
    return nsis(str(path).replace("/", "\\"))
dirs = [p.relative_to(source) for p in source.rglob("*") if p.is_dir()]
files = sorted(p for p in source.rglob("*") if p.is_file())
lines = ["; Written by bin/build.sh for installer/SimplePhotoManager.nsi: every folder and file of the publish folder."]
lines += [f"!insertmacro AppDir {win(d)}" for d in sorted(dirs, key=lambda d: (len(d.parts), str(d)))]
lines += [f"!insertmacro AppFile {win(p.relative_to(source))} {nsis(str(p))}" for p in files]
lines += [f"!insertmacro AppDirEntry {win(d)}" for d in sorted(dirs, key=lambda d: (-len(d.parts), str(d)))]
pathlib.Path(target).write_text("\r\n".join(lines) + "\r\n", encoding="ascii")
PY
makensis -V2 -DBuildName="$NAME" -DAppVersion="$VERSION.$COUNT" -DInfoVersion="$INFO" -DFileList="$ROOT/$FILES" \
  -DOutDir="$ROOT/artifacts" "$ROOT/installer/SimplePhotoManager.nsi" || exit 3
[[ -f "$SETUP" ]] || exit 3
echo "SETUP=$ROOT/$SETUP"
