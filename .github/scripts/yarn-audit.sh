#!/usr/bin/env bash
# Fails on a high or critical advisory in the runtime packages of the client. Run from the client folder.
set -uo pipefail

report=$(mktemp)
yarn audit --groups dependencies --json > "$report"
code=$?

# Without a summary the audit did not run, for example because the registry could not be reached
if ! grep -q '"type":"auditSummary"' "$report"; then
    cat "$report"
    echo "yarn audit did not finish (exit code $code)."
    exit 1
fi

grep -E '"severity":"(high|critical)"' "$report" |
    grep -oE '"(module_name|title|severity|url)":"[^"]*"' | paste -sd' ' | sed 's/ "module_name"/\n"module_name"/g'
grep '"type":"auditSummary"' "$report"

# The exit code is a bit mask: 1 info, 2 low, 4 moderate, 8 high, 16 critical
if (( code & 24 )); then
    echo "High or critical advisories found."
    exit 1
fi
