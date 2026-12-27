#!/bin/sh
# Installs Modern Turbo C++ for the current user. No root needed.
set -e
here=$(cd "$(dirname "$0")" && pwd)
data=${XDG_DATA_HOME:-$HOME/.local/share}
app=$data/modern-turbo-cpp-app
mkdir -p "$app" "$data/applications" "$data/icons/hicolor/256x256/apps" "$HOME/.local/bin"
cp -R "$here/app/." "$app/"
cp "$here/uninstall.sh" "$app/"
chmod +x "$app/ModernTurboCpp" "$app/mtc" "$app/uninstall.sh"
cp "$here/modern-turbo-cpp.png" "$data/icons/hicolor/256x256/apps/"
ln -sf "$app/mtc" "$HOME/.local/bin/mtc"
cat > "$data/applications/modern-turbo-cpp.desktop" <<D
[Desktop Entry]
Type=Application
Name=Modern Turbo C++
Comment=Turbo C++ style editor
Exec="$app/ModernTurboCpp" %f
Icon=modern-turbo-cpp
StartupWMClass=ModernTurboCpp
Categories=Development;IDE;
MimeType=text/x-c++src;text/x-csrc;text/x-chdr;
D
if command -v update-desktop-database >/dev/null; then update-desktop-database "$data/applications"; fi
missing=
command -v dosbox-x >/dev/null || missing="dosbox-x"
libs=$(PATH="$PATH:/sbin:/usr/sbin" ldconfig -p 2>/dev/null || true)
if [ -n "$libs" ]; then
  for pair in libfontconfig.so.1:libfontconfig1 libICE.so.6:libice6 libSM.so.6:libsm6 libX11.so.6:libx11-6; do
    case "$libs" in *"${pair%%:*}"*) ;; *) missing="$missing ${pair#*:}" ;; esac
  done
fi
echo "Modern Turbo C++ is installed."
if [ -n "$missing" ]; then
  echo "It also needs these packages before it can run:"
  echo "    sudo apt update && sudo apt install $missing"
  echo "(On Fedora, Arch and others the package names differ slightly.)"
else
  echo "Open it from your applications menu."
fi
