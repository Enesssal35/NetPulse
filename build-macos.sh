#!/usr/bin/env bash
set -euo pipefail

# NetPulse - macOS Build Scripti (.app bundle olusturur)
# Kullanim:
#   ./build-macos.sh arm64   # Apple Silicon (M1/M2/M3/M4)
#   ./build-macos.sh x64     # Intel Mac

ARCH="${1:-arm64}"
RID="osx-${ARCH}"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PUB_DIR="${SCRIPT_DIR}/dist/${RID}/publish"
APP_DIR="${SCRIPT_DIR}/dist/${RID}/NetPulse.app"

echo "NetPulse macOS (${RID}) derleniyor..."
dotnet publish "${SCRIPT_DIR}/NetPulse.csproj" \
  -c Release \
  -r "${RID}" \
  --self-contained true \
  -p:PublishSingleFile=false \
  -o "${PUB_DIR}"

echo "NetPulse.app paketi hazirlaniyor..."
rm -rf "${APP_DIR}"
mkdir -p "${APP_DIR}/Contents/MacOS" "${APP_DIR}/Contents/Resources"
cp -R "${PUB_DIR}/." "${APP_DIR}/Contents/MacOS/"
chmod +x "${APP_DIR}/Contents/MacOS/NetPulse"

cat > "${APP_DIR}/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key>
  <string>NetPulse</string>
  <key>CFBundleDisplayName</key>
  <string>NetPulse</string>
  <key>CFBundleIdentifier</key>
  <string>com.netpulse.speedtest</string>
  <key>CFBundleVersion</key>
  <string>1.0.0</string>
  <key>CFBundleShortVersionString</key>
  <string>1.0.0</string>
  <key>CFBundleExecutable</key>
  <string>NetPulse</string>
  <key>CFBundlePackageType</key>
  <string>APPL</string>
  <key>NSHighResolutionCapable</key>
  <true/>
</dict>
</plist>
EOF

echo "Tamamlandi! macOS uygulamasi:"
echo "${APP_DIR}"
