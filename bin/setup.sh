#!/usr/bin/env bash
# bin/setup.sh — khôi phục thư viện; chạy lại nhiều lần được (ci.sh gọi mỗi lần). Không dùng sudo.
# Mã thoát: 0 xong, 75 thiếu .NET SDK hoặc khôi phục lỗi.
set -uo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/dotnet-env.sh" || exit 75

require_sdk
restore
