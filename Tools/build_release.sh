#!/bin/zsh
# A release build of Jesus Nations Screens for other Macs: universal (Intel and
# Apple silicon), signed with your Developer ID (hardened runtime with
# Tools/release.entitlements, timestamp), notarized, stapled, zipped into
# Release/. Set IDENTITY to your "Developer ID Application: ..." certificate
# name and PROFILE to a notarytool keychain profile
# (xcrun notarytool store-credentials <profile>).
set -eu
cd "${0:A:h}/.."
: ${IDENTITY:?Set IDENTITY to your Developer ID Application certificate name}
: ${PROFILE:?Set PROFILE to your notarytool keychain profile}
W=$(mktemp -d -t cuescreensrelease)
MCPB_IDENTITY="$IDENTITY" Tools/make_mcpb.sh
Tools/make_app.sh release
APP="Release/Jesus Nations Screens.app"
codesign --force --deep --options runtime --timestamp \
  --entitlements Tools/release.entitlements --sign "$IDENTITY" "$APP"
codesign --verify --deep --strict "$APP"
ditto -c -k --sequesterRsrc --keepParent "$APP" $W/notary.zip
xcrun notarytool submit $W/notary.zip --keychain-profile $PROFILE --no-s3-acceleration --wait
xcrun stapler staple "$APP"
spctl --assess --type execute --verbose=2 "$APP"
OUT="Release/Jesus Nations Screens $(date +%Y-%m-%d).zip"
rm -f "$OUT"
ditto -c -k --sequesterRsrc --keepParent "$APP" "$OUT"
print "Signed, notarized and stapled: $OUT"
