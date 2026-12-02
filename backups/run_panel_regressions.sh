#!/usr/bin/env bash
set +e
status=0
for t in tools/Test-CabinetEntry.ps1 tools/Test-EconomyLinePage.ps1 tools/Test-PolicyEnforcement.ps1 tools/Test-NationPlay.ps1; do
  echo "=== $t ==="
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$t"
  rc=$?
  echo "EXIT:$rc"
  if [ $rc -ne 0 ]; then status=1; fi
done
exit $status
