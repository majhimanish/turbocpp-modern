#!/bin/sh
# Removes Modern Turbo C++ for the current user. Your own programs are kept.
data=${XDG_DATA_HOME:-$HOME/.local/share}
rm -f "$data/applications/modern-turbo-cpp.desktop" "$data/icons/hicolor/256x256/apps/modern-turbo-cpp.png"
if [ "$(readlink "$HOME/.local/bin/mtc")" = "$data/modern-turbo-cpp-app/mtc" ]; then rm -f "$HOME/.local/bin/mtc"; fi
# Imported Turbo C++ copy and settings, then the app itself
rm -rf "$data/ModernTurboCpp" "$data/modern-turbo-cpp-app"
echo "Modern Turbo C++ was removed."
