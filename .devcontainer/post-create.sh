#!/usr/bin/env bash
set -euo pipefail

dotnet --list-sdks
dotnet workload list

# No restore here: the first build or scripts/security-gate.sh restores in locked mode

echo
echo "Done. Useful commands:"
echo "  dotnet run --project src/FamilyHome.Server            # server on http://localhost:5080"
echo "  dotnet build src/FamilyHome.Client.Android -c Debug   # build the APK"
echo "  dotnet run --project src/FamilyHome.Client.Desktop    # desktop app (in the noVNC desktop, port 6080)"
