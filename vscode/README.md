# Modern Turbo C++ for VS Code

Write C and C++ in VS Code and run it with the original Turbo C++ 3.0 compiler, with the same
errors, warnings and pitfalls as in the original. Its sister extension, Modern QBasic, does the same
for Microsoft BASIC 7.1.

## You need your own copy of Turbo C++ 3.0

This extension does not include any Borland file. Turbo C++ is copyrighted, so you must have your
own legally obtained copy. Not affiliated with or endorsed by Borland or Embarcadero.

## Set up

1. Install the Modern Turbo C++ app and [DOSBox-X](https://dosbox-x.com/).
2. If you have not imported Turbo C++ in the app, run **Turbo C++: Import Turbo C++ 3.0**.
3. Open the folder with your Turbo C++ programs and run **Turbo C++: Set Up This Folder for Turbo C++**.
   In that folder, files are then checked when you save them, hovering shows Turbo C++ help, files use
   the DOS character set, and Microsoft's C/C++ extension stops marking old code as wrong.
   Your other C++ projects are not affected.

## Keys

| Key | What it does |
|---|---|
| Ctrl+F9 | Run the program, then show its last text screen |
| Alt+F9 | Compile this file and list its errors |
| Ctrl+F1 | Turbo C++ help for the word at the cursor |

## Step-by-step debugging

Run **Turbo C++: Step in Original IDE** from the Command Palette (Ctrl+Shift+P). It saves your file and
opens it in the original Turbo C++. There, F7 steps into functions, F8 steps over them, and the *Debug*
menu watches variables. Press Alt+X to return.

The original IDE works on your real file, and only opens DOS names (at most 8 letters, a dot and 3 letters).

## More commands

In the Command Palette, under **Turbo C++**:

- **Show Last Output:** the program's last text screen
- **Explain Error at Cursor:** the original help page for a message
- **Make EXE File:** creates a DOS program
- **Stop Program:** ends a running program
- **Import Turbo C++ 3.0:** sets up your own copy

## Settings

| Setting | What it does |
|---|---|
| `mtc.arguments` | Arguments given to your program |
| `mtc.memoryModel` | Memory model, from tiny to huge |
| `mtc.allWarnings` | Show every warning Turbo C++ has |
| `mtc.testStackOverflow` | Stop with a message when the stack overflows |
| `mtc.modernNotes` | Also mark code that modern C++ would not accept |
| `mtc.pauseWhenProgramEnds` | Keep the program's window open until a key is pressed |
| `mtc.fullSpeed` | Run at full speed instead of early 1990s speed |
| `mtc.checkOnSave` | Compile each time a file is saved |
| `mtc.hoverHelp` | Show Turbo C++ help when hovering over a word |
| `mtc.path` | Where the `mtc` tool is, if it is not found by itself |

## Good to know

- The program's window closes as soon as the program ends, as in the original.
- Checking on save and hover help are off until you set up a folder, so modern C++ projects are left alone.
- A program of several files needs a text file next to the main one, `NAME.files`, that lists the other
  `.CPP` or `.C` files, one per line. *Project > Add File* in the app makes it for you.

## Licence

The extension is under the MIT licence. Turbo C++ itself stays under its owner's terms.
