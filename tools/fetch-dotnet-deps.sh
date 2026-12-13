#!/usr/bin/env bash
# Fetches pinned Echelon .NET release assets that are not on a public NuGet
# feed into the local feed .deps/nuget, verifying each SHA-256. The versions
# and digests below are the dependency contract; change them deliberately.
set -euo pipefail
cd "$(dirname "$0")/.."
feed=.deps/nuget
mkdir -p "$feed"
fetch() {
  local url=$1 name=$2 digest=$3
  if [ ! -f "$feed/$name" ] || ! echo "$digest  $feed/$name" | sha256sum -c --quiet - 2>/dev/null; then
    curl -fsSL --retry 4 -o "$feed/$name.part" "$url"
    echo "$digest  $feed/$name.part" | sha256sum -c --quiet -
    mv "$feed/$name.part" "$feed/$name"
  fi
}
fetch https://github.com/kemiller2002/limen/releases/download/v0.9.1/EchelonFoundry.Limen.Contract.0.9.1.nupkg \
  EchelonFoundry.Limen.Contract.0.9.1.nupkg 4d30d6e563b57163ff53a85a56537b924bbe757ae9b4e5ee36487d70613a73d2
fetch https://github.com/kemiller2002/limen/releases/download/v0.9.1/EchelonFoundry.Limen.Guest.0.9.1.nupkg \
  EchelonFoundry.Limen.Guest.0.9.1.nupkg 58c3b32abc4ff8b0944c5c447ae74f0f971ec2885374dd5f8482acc4fa26993f
fetch https://github.com/kemiller2002/fides/releases/download/v0.3.0/EchelonFoundry.Fides.0.3.0.nupkg \
  EchelonFoundry.Fides.0.3.0.nupkg 7fd9ccc9e322b1037872328921898a4a6951c2ef160954eccdd0d3638f51e945
fetch https://github.com/kemiller2002/fides/releases/download/v0.3.0/EchelonFoundry.Fides.Hosting.0.3.0.nupkg \
  EchelonFoundry.Fides.Hosting.0.3.0.nupkg 395fca1f9ecdd36db3931f3ceed39cb66ef3bae838e4cf8cad23dc9b63238a7f
echo "Echelon .NET dependencies verified in $feed"
