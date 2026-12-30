#!/usr/bin/env bash
# Builds once, then runs the test groups side by side. Fails if any group fails.
cd "$(dirname "$0")" || exit 1
P=tests/SoKeToan.Tests
dotnet build $P --nologo -v q -clp:ErrorsOnly || exit 1
out=$(mktemp -d); pids=()
i=0
# Test classes already run in parallel inside a process; more processes only compete for the disk.
for g in 'FullyQualifiedName!~UiTests' 'FullyQualifiedName~UiTests.Every|FullyQualifiedName~UiTests.PagesOpen|FullyQualifiedName~UiTests.WindowsOpen' \
         'FullyQualifiedName~UiTests&FullyQualifiedName!~UiTests.Every&FullyQualifiedName!~UiTests.PagesOpen&FullyQualifiedName!~UiTests.WindowsOpen'; do
  dotnet test $P --no-build --nologo -v q --filter "$g" >"$out/$i" 2>&1 & pids+=($!); i=$((i+1))
done
rc=0; for p in "${pids[@]}"; do wait "$p" || rc=1; done
grep -hE "Passed!|Failed!|\[FAIL\]|Error Message|^   [A-Z].*Exception|^Assert|No test matches" -A3 "$out"/* | grep -vE "^--|^$"
rm -r "$out"; exit $rc
