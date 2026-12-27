"""Runs real programs through the original compiler, hidden, and checks what comes back.
Usage: python tests/run.py <path to mtc.exe> [pitfalls|examples]   (Turbo C++ must be imported already)
The two halves are independent, so they can run at the same time.
To test a Linux build from Windows: python tests/run.py --wsl Debian <Linux path to mtc> <Linux MTC_HOME>"""
import concurrent.futures as cf, json, pathlib, subprocess, sys, tempfile, time
args = sys.argv[1:]; cmd0, unc, tmp = [args[0]], '', None
if args[0] == '--wsl':
    cmd0 = ['wsl.exe', '-d', args[1], '--exec', 'env', 'MTC_HOME=' + args[3], args[2]]; unc = r'\\wsl.localhost' + '\\' + args[1]; tmp = unc + r'\tmp'; args = args[2:3] + args[4:]
part = args[1] if len(args) > 1 else ''
def native(p): p = str(p); return p[len(unc):].replace('\\', '/') if unc and p.startswith(unc) else p
def call(*a):
    p = subprocess.run([*cmd0, *map(native, a), '--json'], capture_output=True, encoding='utf-8', timeout=100)
    return json.loads(p.stdout)
def has(r, kind, line, text): return any(d['severity'] == kind and d['line'] == line and text in d['message'] for d in r['diagnostics'])
CASES = {}
def case(name, files, args=(), cmd='run'):
    def deco(f): CASES[name] = (files, args, cmd, f); return f
    return deco
P = '#include <stdio.h>\n'
@case('16-bit int overflow', {'a.c': P + 'int main() { int a = 32767; a = a + 1; printf("%d %d", a, sizeof(int)); return 7; }'})
def _(r): return r['screen'] == '-32768 2' and r['exitCode'] == 7
@case('= instead of == runs, with warning', {'a.c': P + 'int main() {\n int a = 1;\n if (a = 5) printf("yes%d", a);\n return 0; }'})
def _(r): return r['screen'] == 'yes5' and has(r, 'warning', 4, 'Possibly incorrect assignment')
@case('missing semicolon', {'a.c': P + 'int main() {\n int n\n printf("x");\n return 0; }'})
def _(r): return not r['ok'] and has(r, 'error', 4, 'syntax error')
@case('null pointer assignment', {'a.c': P + 'int main() { char *p = 0; *p = 65; printf("end"); return 0; }'})
def _(r): return r['trouble'] == 'Null pointer assignment'
@case('divide by zero', {'a.c': P + 'int main() { int z = 0; printf("%d", 5 / z); return 0; }'})
def _(r): return r['trouble'] == 'Divide error'
@case('stack overflow check', {'a.c': 'int f(int n) { int a[50]; a[0] = n; return f(n + 1) + a[0]; }\nint main() { return f(1); }'}, ['-N'])
def _(r): return r['trouble'] == 'Stack overflow!'
@case('floating point', {'a.cpp': '#include <iostream.h>\n#include <math.h>\nvoid main() { cout << sqrt(2.0); }'})
def _(r): return r['screen'].startswith('1.4142')
@case('undefined function (linker)', {'a.c': 'void help2(void);\nint main() {\n help2();\n return 0; }'})
def _(r): return not r['ok'] and has(r, 'error', 3, "Undefined symbol _help2")
@case('undefined function in C++', {'a.cpp': 'void help2(int);\nint main() {\n help2(1);\n return 0; }'})
def _(r): return not r['ok'] and has(r, 'error', 3, 'Undefined symbol help2(int)')
@case('two files', {'a.cpp': '#include "part.h"\n#include <iostream.h>\nint main() { cout << twice(21); return 0; }', 'part.h': 'int twice(int);\n', 'part two.cpp': 'int twice(int x) { return x * 2; }\n', 'a.files': 'part two.cpp\n'})
def _(r): return r['screen'] == '42'
@case('second file runs the whole program', {'PART.CPP': 'int twice(int x) { return x * 2; }\n', 'MAIN.CPP': '#include <iostream.h>\nint twice(int);\nint main() { cout << twice(21); return 0; }', 'MAIN.files': 'part.cpp\n'})
def _(r): return r['screen'] == '42'
@case('error in the second file', {'a.c': 'int main() { return 0; }', 'b.c': 'int f() {\n return q;\n}\n', 'a.files': 'b.c\n'})
def _(r): return any(d['file'].endswith('b.c') and d['line'] == 2 for d in r['diagnostics'])
@case('error in a header', {'a.c': '#include "bad.h"\nint main() { return 0; }', 'bad.h': '\nint x y;\n'})
def _(r): return any(d['file'].lower().endswith('bad.h') and d['line'] == 2 for d in r['diagnostics'])
@case('header name in different case', {'a.c': '#include "Part.H"\n#include <STDIO.h>\nint main() { printf("%d", N); return 0; }', 'part.h': '#define N 9\n'})
def _(r): return r['screen'] == '9'
@case('long header name explained', {'a.c': '#include "my_long_header.h"\nint main() { return 0; }', 'my_long_header.h': ''})
def _(r): return has(r, 'error', 1, 'at most 8 letters')
@case('long file name with spaces', {'My first program, v2.cpp': '#include <iostream.h>\nvoid main() { cout << "hi"; }'})
def _(r): return r['screen'] == 'hi'
@case('graphics, school path', {'a.c': '#include <graphics.h>\n#include <stdio.h>\nint main() { int d = DETECT, m, p, e; initgraph(&d, &m, "C:\\\\TURBOC3\\\\BGI"); circle(320, 240, 100); p = getpixel(420, 240); e = graphresult(); closegraph(); printf("%d %d", p, e); return 0; }'})
def _(r): return r['screen'] == '15 0'
@case('graphics, ..\\\\bgi path', {'a.c': '#include <graphics.h>\n#include <stdio.h>\nint main() { int d = DETECT, m, e; initgraph(&d, &m, "..\\\\bgi"); e = graphresult(); closegraph(); printf("%d", e); return 0; }'})
def _(r): return r['screen'] == '0'
@case('graphics, wrong path fails', {'a.c': '#include <graphics.h>\n#include <stdio.h>\nint main() { int d = DETECT, m; initgraph(&d, &m, "C:\\\\NOPE"); printf("%d", graphresult()); return 0; }'})
def _(r): return r['screen'] == '-3'
@case('files land beside the program', {'a.c': P + 'int main() { FILE *f = fopen("OUT.TXT", "w"); fputs("saved", f); fclose(f); return 0; }'})
def _(r): return (r['dir'] / 'OUT.TXT').read_text() == 'saved'
@case('arguments', {'a.c': P + 'int main(int c, char **v) { printf("%d %s", c, v[2]); return 0; }'}, ['one', 'two'])
def _(r): return r['screen'] == '3 two'
@case('keyboard input', {'a.c': P + '#include <conio.h>\nint main() { int n; scanf("%d", &n); printf("got %d", n); getch(); return 0; }'}, ['--keys', '4 2 enter , x'])
def _(r): return 'got 42' in r['screen']
@case('conio colours and clrscr', {'a.c': '#include <conio.h>\nint main() { clrscr(); textcolor(4); gotoxy(5, 2); cprintf("red"); return 0; }'})
def _(r): return r['screen'] == '\n    red'
@case('large memory model', {'a.c': P + 'int main() { printf("%d", sizeof(char *)); return 0; }'}, ['-m', 'l'])
def _(r): return r['screen'] == '4'
@case('modern notes', {'a.cpp': '#include <iostream.h>\n// void main() in a comment\nint main() { return 0; }'}, ['--modern-notes'])
def _(r): return has(r, 'note', 1, 'without .h') and len(r['diagnostics']) == 1
def run(name):
    files, args, cmd, check = CASES[name]
    with tempfile.TemporaryDirectory(dir=tmp) as d:
        d = pathlib.Path(d)
        for f, t in files.items(): (d / f).write_text(t, 'cp437')
        r = {}
        try:
            a = list(args); a += [] if '--keys' in a else ['--hidden']
            r = call(cmd, d / next(iter(files)), *a); r['dir'] = d; ok = bool(check(r))
        except Exception as e: ok, r = False, repr(e) + str(r)
        return name, ok, r
BROKEN = {'INTRO26.CPP': "Undefined symbol 'funcvar'", 'PLOTEMP1.C': 'Statement missing ;'}  # Borland's lessons on finding errors
def examples(files):  # one DOS session compiles several files, which is much faster than one each
    r = call('check', *files); out = []
    for p in files:
        errors = [d['message'] for d in r['diagnostics'] if d['severity'] == 'error' and pathlib.Path(d['file']).name.upper() == p.name.upper()]; want = BROKEN.get(p.name)
        out.append(('example ' + p.name, any(want in e for e in errors) if want else not errors, errors))
    return out if r['ok'] or r['diagnostics'] else [(n, False, 'nothing was reported') for n, _, _ in out]
home = pathlib.Path(unc + json.loads(subprocess.run([*cmd0, 'status'], capture_output=True, encoding='utf-8').stdout)['home']); start = time.time(); bad = 0
ex = sorted((home / 'turbo3/TC/EXAMPLES').glob('INTRO*.CPP')) + sorted((home / 'turbo3/TC/EXAMPLES').glob('*.C'))
total = 0
with cf.ThreadPoolExecutor(5) as pool:
    jobs = [pool.submit(lambda n=n: [run(n)]) for n in CASES if part != 'examples'] + [pool.submit(examples, ex[i::3]) for i in range(3) if part != 'pitfalls']
    for j in cf.as_completed(jobs):
        for n, ok, r in j.result():
            total += 1; bad += not ok
            if not ok or not n.startswith('example'): print('ok  ' if ok else 'FAIL', n, '' if ok else r)
print(f'{total - bad}/{total} passed in {time.time() - start:.0f}s'); sys.exit(bad > 0)
