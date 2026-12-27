# Modern Turbo C++

A Turbo C++ style editor for modern computers. It looks like the original blue IDE, but it is a
native app. Behind the scenes it runs the original Turbo C++ 3.0 compiler inside DOSBox-X, so you
meet the same errors, warnings and pitfalls as in the original. Its sister app, [Modern QBasic](https://github.com/majhimanish/qbx-modern), does the
same for Microsoft BASIC 7.1.

**[Website](https://majhimanish.github.io/retro-editors/)** · **[Downloads](https://github.com/majhimanish/turbocpp-modern/releases)**

## You need your own copy of Turbo C++ 3.0

**This project does not include any Borland file.** Turbo C++ is copyrighted. You must have your own
legally obtained copy, and you are responsible for following its licence. Please do not add its
files to this project or share them with it.

On first start the app asks for your copy and imports it for your user account only. It accepts:

- a `.7z` or `.zip` file holding the install disks or disk images
- a folder with all the disks or disk images
- a folder where Turbo C++ 3.0 is already installed (`BIN`, `INCLUDE`, `LIB`, `BGI`)

Good places to look for your own copy are original disks you, your school or your workplace already
own, or a second-hand boxed copy sold with its licence.

### Just testing the app?

Please use a licensed copy for testing too. Without one you can still help by checking that the app
installs and uninstalls, the window opens and maximizes, and editing, menus, search, opening and
saving files all work. Compiling, running, stepping and help need Turbo C++ 3.0.

## Also needed

- [DOSBox-X](https://dosbox-x.com/) (GPL-2.0), installed separately
- .NET 10 SDK, only to build from source

## Install

- **Windows:** run `ModernTurboCpp-Setup-<version>.exe`. It is not signed, so Windows SmartScreen may
  warn you; choose *More info > Run anyway* only if you got the file from someone you trust.
- **Linux:** unpack `modern-turbo-cpp-<version>-linux-x64.tar.gz` and run `./install.sh`. It lists any
  missing packages. `./uninstall.sh` removes the app, its settings and your imported Turbo C++ copy.
- **Mac:** unpack the `osx-arm64` (Apple chip) or `osx-x64` (Intel) file and move
  *Modern Turbo C++.app* to Applications. The app is not signed with an Apple developer account, so
  macOS blocks it at first: open *System Settings > Privacy & Security* and choose *Open Anyway*.
  The Mac version has been built but not yet tried on a real Mac.
- **VS Code:** install the app above, then *Extensions > ... > Install from VSIX* and choose
  `modern-turbo-cpp-<version>.vsix`. Its own [README](vscode/README.md) lists the keys. The Windows setup can add it for you.

## Keys

| Key | What it does |
|---|---|
| Alt+F9 / F9 | Compile this file / make the whole program |
| Ctrl+F9 | Run |
| Alt+F5 | See the program's last text screen |
| Alt+F7 / Alt+F8 | Previous / next error |
| F1 | Help. On a message: explain it |
| Ctrl+F1 | Help on the word at the cursor |
| Shift+F1 | Help index |
| F7 or F8 | Save, then open the file in the original IDE to step through it |
| F2, F3, F6, Alt+F3, Alt+X | Save, open, next window, close window, quit |

The usual Ctrl+C, Ctrl+V, Ctrl+X, Ctrl+Z, Ctrl+S and Ctrl+F also work.

## Step-by-step debugging

Press **F7** or **F8** to save your program and open it in the original Turbo C++ IDE. In VS Code, run
**Turbo C++: Step in Original IDE** from the Command Palette. There, F7 steps into functions, F8 steps
over them, and the *Debug* menu watches variables. Press Alt+X to return.

The original IDE works on your real file. If you change and save it there, the app shows the new
version when you return. It only opens files with DOS names (at most 8 letters, a dot and 3 letters),
and it leaves its `.OBJ` and `.EXE` files beside your program. It does not know about files added with
*Project > Add File*, so a program of several files needs its own project there.

## Good to know

- **The output window closes as soon as the program ends**, as in the original. Add `getch()`, press
  Alt+F5, or turn on *Options > Pause When Program Ends*.
- **Programs of several files:** open the main file and use *Project > Add File*. The list is kept in a
  small text file next to it, `NAME.files`. Original `.PRJ` files are not read.
- **Graphics:** `initgraph` finds its drivers with `C:\\TC\\BGI`, `C:\\TURBOC3\\BGI` or `..\\bgi`.
- **Header names** must be DOS names too, because the compiler opens them itself.
- Programs see your program's folder as drive `D:`. The compiler's own files are read-only to them.
- *Options > Modern C++ Notes* adds notes on what a modern compiler would not accept.

## Command line

    mtc import <file or folder>
    mtc check <file>...
    mtc run   <file> [arguments]
    mtc build <file> [-o out.exe]
    mtc debug <file>                 open it in the original IDE
    mtc help  <word or message>

Options: `-w` all warnings, `-N` test stack overflow, `-m s|m|c|l|h` memory model, `--modern-notes`,
`--pause` keep the window open at the end, `--full-speed`, `--json`.

## Building

- App and tool: `setup/build.ps1`
- Windows setup: `setup/build-installer.ps1` (also needs [Inno Setup 6](https://jrsoftware.org/isinfo.php) and Python)
- Linux and Mac packages: `setup/build.ps1 -Rid <rid> -SelfContained`, then `python setup/package.py <rid>`
- VS Code extension: `python setup/build-vscode.py`
- Icon and logo: `python design/make-icon.py`
- Tests: `python tests/run.py <path to mtc.exe>` (after importing Turbo C++)
  Set `MTC_KEYS` (for example `f7 f7`) to type keys into the original IDE when testing `mtc debug`.

## Credits

- [Avalonia](https://avaloniaui.net/) and [SharpCompress](https://github.com/adamhathcock/sharpcompress), both under the MIT licence
- [DOSBox-X](https://dosbox-x.com/), under the GPL-2.0 licence, installed separately and not included

This project is not affiliated with or endorsed by Borland or Embarcadero. Turbo C++ and Borland are
trademarks of their owners.

## Licence

The project's own code is under the [MIT licence](LICENSE). The parts bundled in the packages keep their
own licences, listed in `THIRD-PARTY-NOTICES.txt` inside each package. None of this gives you any rights
to Turbo C++ itself, which stays under its owner's terms.
