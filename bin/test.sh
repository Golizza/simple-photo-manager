#!/usr/bin/env bash
# bin/test.sh — chạy MỌI test, ghi JUnit XML vào build/test-results/junit.xml.
# Mã thoát (daemon dựa vào đây):
#   0  mọi test pass     1  có test đỏ, hoặc không có test nào
#   3  không biên dịch được     75  thiếu SDK hoặc khôi phục thư viện lỗi
set -uo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/dotnet-env.sh" || exit 75

JUNIT="build/test-results/junit.xml"
mkdir -p "$(dirname "$JUNIT")" || exit 75
rm -f "$JUNIT" # không để kết quả của lần trước bị đọc nhầm

require_sdk
restore
build || {
  echo "test.sh: không biên dịch được" >&2
  exit 3
}

# Chạy thẳng file test vừa build: `dotnet test` trả 1 cho cả lỗi biên dịch lẫn test đỏ, và không tự ghi JUnit.
dotnet artifacts/bin/SimplePhotoManager.Tests/debug/SimplePhotoManager.Tests.dll -noColor -jUnit "$JUNIT"
check_junit "$JUNIT" $?
