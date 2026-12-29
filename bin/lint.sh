#!/usr/bin/env bash
# bin/lint.sh — exit 0 = sạch: đúng định dạng và biên dịch không có cảnh báo (cảnh báo tính là lỗi).
set -uo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/dotnet-env.sh" || exit 75

require_sdk
restore
rc=0
dotnet format "$SOLUTION" --no-restore --verify-no-changes || rc=1
build || rc=1
exit $rc
