#!/bin/sh
# Checks the Mac app, its Claude extension and the Windows app all carry the same version, and, given a tag such as
# v0.2.0, that it matches the tag. Usage: Tools/check_versions.sh [tag]
set -eu
cd "$(dirname "$0")/.."
mac=$(sed -n '/CFBundleShortVersionString/{n;s/.*<string>\(.*\)<\/string>.*/\1/p;}' Resources/Info.plist)
mcpb=$(sed -n 's/^  "version": "\(.*\)",$/\1/p' Connector/manifest.json)
win=$(sed -n 's/.*<Version>\(.*\)<\/Version>.*/\1/p' windows/Directory.Build.props)
echo "Mac app $mac, Claude extension $mcpb, Windows app $win"
[ -n "$mac" ] && [ "$mac" = "$mcpb" ] && [ "$mac" = "$win" ] || { echo "The versions differ: set all three to the same number." >&2; exit 1; }
if [ $# -gt 0 ]; then
  tag=${1#refs/tags/}
  [ "$tag" = "v$mac" ] || { echo "Tag $tag does not match version $mac (expected v$mac)." >&2; exit 1; }
fi
