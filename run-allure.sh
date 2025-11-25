#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")" && pwd)"
HISTORY_DIR="$ROOT/allure-history"
BIN_RESULTS="$ROOT/bin/Debug/net9.0/allure-results"

# Preserve previous history (if any) before cleanup
if [ -d "$ROOT/allure-report/history" ]; then
  rm -rf "$HISTORY_DIR"
  mkdir -p "$HISTORY_DIR"
  cp -R "$ROOT/allure-report/history/." "$HISTORY_DIR/"
fi

# Clean previous outputs
rm -rf "$ROOT/TestResults" "$ROOT/allure-results" "$ROOT/allure-report"
rm -rf "$BIN_RESULTS"

# Run tests
dotnet test --settings "$ROOT/playwright.runsettings"

# Restore history into new results so only the latest run is reported, with prior trend preserved.
if [ -d "$HISTORY_DIR" ]; then
  mkdir -p "$ROOT/allure-results/history"
  cp -R "$HISTORY_DIR/." "$ROOT/allure-results/history/"
fi

# Generate and serve Allure report
allure generate "$ROOT/allure-results" -o "$ROOT/allure-report" --clean
allure serve "$ROOT/allure-results"

# Update saved history for next run
if [ -d "$ROOT/allure-report/history" ]; then
  rm -rf "$HISTORY_DIR"
  mkdir -p "$HISTORY_DIR"
  cp -R "$ROOT/allure-report/history/." "$HISTORY_DIR/"
fi
