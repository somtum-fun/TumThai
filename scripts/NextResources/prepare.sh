# Source after selecting the Next SDK. A private restore directory takes precedence over the
# shared read-only fallback for this release. Keep all localisation satellites intact.
source_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
package=ppy.osu.game.resources
version=$(sed -n 's/.*Include="ppy.osu.Game.Resources" Version="\([^"]*\)".*/\1/p' "$source_dir/../../osu.Game/osu.Game.csproj")
test -n "$version" || return 1
shared=${NUGET_PACKAGES:?}
private=${1:?}
test ! -e "$private/$package" || return 1
rel="$package/$version"
dll=lib/net8.0/osu.Game.Resources.dll
mkdir -p "$private/$rel"
rsync -a --exclude="/$dll" --exclude='shrunk/' "$shared/$rel/" "$private/$rel/"
dotnet run --project "$source_dir" -- "$shared/$rel/$dll" "$private/$rel/$dll" || return 1
export NUGET_PACKAGES="$private"
export RestoreFallbackFolders="$shared"
