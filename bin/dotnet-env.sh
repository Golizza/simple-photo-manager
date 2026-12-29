# shellcheck shell=bash
# bin/dotnet-env.sh — phần chung của các script gọi .NET; chỉ để `source`, không chạy riêng.
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT" || exit 75
export PATH="$HOME/.local/bin:$PATH"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
# Không để tiến trình build chạy nền lại sau khi script thoát (restore và format không có cờ riêng).
export MSBUILDDISABLENODEREUSE=1 UseSharedCompilation=false
SOLUTION="SimplePhotoManager.slnx"

require_sdk() { # đúng version trong global.json, không thì mã 75
  if ! command -v dotnet >/dev/null 2>&1 || ! dotnet --version >/dev/null 2>&1; then
    echo "$(basename "$0"): thiếu .NET SDK $(sed -n 's/.*"version": *"\([^"]*\)".*/\1/p' global.json) (global.json)" >&2
    exit 75
  fi
}

restore() { # đúng packages.lock.json, không thì mã 75
  dotnet restore "$SOLUTION" --locked-mode --verbosity quiet || {
    echo "$(basename "$0"): khôi phục thư viện lỗi" >&2
    exit 75
  }
}

build() { dotnet build "$SOLUTION" --no-restore --disable-build-servers --verbosity quiet; }

publish_win() { # publish_win <project> <folder ra> <-p:…>: bản win-x64 tự chứa .NET
  local project="$1" out="$2"
  shift 2
  rm -rf "$out"
  dotnet restore "$project" -p:RuntimeIdentifier=win-x64 -p:SelfContained=true --locked-mode --verbosity quiet "$@" || {
    echo "$(basename "$0"): khôi phục thư viện lỗi" >&2
    exit 75
  }
  dotnet publish "$project" -r win-x64 --self-contained --no-restore --disable-build-servers --verbosity quiet -o "$out" "$@" || {
    echo "$(basename "$0"): không biên dịch được" >&2
    exit 3
  }
}

check_junit() { # check_junit <junit.xml> <mã của trình chạy test>: 0 nếu có test và mọi test đều xanh, không thì 1
  if ! grep -q '<testcase ' "$1" 2>/dev/null; then
    echo "$(basename "$0"): không có test nào chạy" >&2
    return 1
  fi
  [[ $2 -eq 0 ]]
}
