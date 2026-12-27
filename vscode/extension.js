'use strict';
const vscode = require('vscode');
const cp = require('child_process');
const fs = require('fs');
const os = require('os');
const path = require('path');

let problems, helpView, screenView, running = null, last = null;
const isC = d => d.languageId === 'c' || d.languageId === 'cpp';
const isSource = f => /\.(c|cpp|cc|cxx)$/i.test(f);
const setting = (name, uri) => vscode.workspace.getConfiguration('mtc', uri).get(name);

function findTool() {
  const set = setting('path');
  if (set) return set;
  const spots = {
    win32: [process.env.LOCALAPPDATA && path.join(process.env.LOCALAPPDATA, 'Programs', 'Modern Turbo C++', 'mtc.exe'), process.env.ProgramFiles && path.join(process.env.ProgramFiles, 'Modern Turbo C++', 'mtc.exe')],
    darwin: ['/Applications/Modern Turbo C++.app/Contents/MacOS/mtc', path.join(os.homedir(), 'Applications/Modern Turbo C++.app/Contents/MacOS/mtc')],
    linux: [path.join(process.env.XDG_DATA_HOME || path.join(os.homedir(), '.local/share'), 'modern-turbo-cpp-app/mtc')]
  }[process.platform] || [];
  const dirs = (process.env.PATH || '').split(path.delimiter).filter(path.isAbsolute);
  spots.push(...dirs.map(d => path.join(d, process.platform === 'win32' ? 'mtc.exe' : 'mtc')));
  return spots.find(f => f && fs.existsSync(f));
}

/** Starts mtc. Resolves with its exit code and text once it ends. */
function start(args) {
  const tool = findTool();
  if (!tool || !fs.existsSync(tool)) {
    vscode.window.showErrorMessage('Modern Turbo C++ was not found. Install the Modern Turbo C++ app, or set "mtc.path" in Settings.');
    return null;
  }
  const child = cp.spawn(tool, args, { windowsHide: true });
  let out = '', err = '';
  child.stdout.setEncoding('utf8').on('data', d => out += d);
  child.stderr.setEncoding('utf8').on('data', d => err += d);
  const done = new Promise(resolve => {
    child.on('error', e => resolve({ code: -1, out, err: e.message }));
    child.on('close', code => resolve({ code, out, err }));
  });
  return { child, done };
}

function kill(child) {
  if (!child || child.exitCode !== null) return;
  if (process.platform === 'win32') cp.execFile('taskkill', ['/pid', String(child.pid), '/T', '/F'], { windowsHide: true }, () => {});
  else child.kill('SIGTERM');
}

function parse(r) {
  try { return JSON.parse(r.out.trim().split(/\r?\n/).pop()); }
  catch { return { ok: r.code === 0, diagnostics: [], message: (r.err || r.out || 'mtc stopped unexpectedly.').trim() }; }
}

/** The compiler options chosen in Settings. */
function options(uri) {
  const a = ['-m', (setting('memoryModel', uri) || 'small')[0]];
  if (setting('allWarnings', uri)) a.push('-w');
  if (setting('testStackOverflow', uri)) a.push('-N');
  if (setting('modernNotes', uri)) a.push('--modern-notes');
  return a;
}

const LEVEL = { error: vscode.DiagnosticSeverity.Error, warning: vscode.DiagnosticSeverity.Warning, note: vscode.DiagnosticSeverity.Information };
async function show(result, doc, reveal) {
  problems.clear();
  const byFile = new Map(), all = result.diagnostics || [];
  for (const d of all) {
    const open = vscode.workspace.textDocuments.find(t => t.uri.scheme === 'file' && path.resolve(d.file).toLowerCase() === t.fileName.toLowerCase());
    const uri = open ? open.uri : vscode.Uri.file(d.file), line = Math.max(0, d.line - 1);
    const text = open && line < open.lineCount ? open.lineAt(line) : null;
    const range = text ? new vscode.Range(line, text.firstNonWhitespaceCharacterIndex, line, Math.max(text.text.length, 1)) : new vscode.Range(line, 0, line, 200);
    const x = new vscode.Diagnostic(range, d.message, LEVEL[d.severity] ?? LEVEL.error);
    x.source = 'Turbo C++';
    const key = uri.toString();
    if (!byFile.has(key)) byFile.set(key, { uri, list: [] });
    byFile.get(key).list.push(x);
  }
  for (const { uri, list } of byFile.values()) problems.set(uri, list);
  if (result.ok || !reveal) return;
  const first = all.find(d => d.severity === 'error');
  if (first && first.line > 0 && fs.existsSync(first.file)) {
    const ed = await vscode.window.showTextDocument(vscode.Uri.file(first.file), { preserveFocus: false });
    const at = ed.document.lineAt(Math.min(first.line, ed.document.lineCount) - 1);
    ed.selection = new vscode.Selection(at.lineNumber, at.firstNonWhitespaceCharacterIndex, at.lineNumber, at.firstNonWhitespaceCharacterIndex);
    ed.revealRange(at.range, vscode.TextEditorRevealType.InCenterIfOutsideViewport);
  }
  const text = first ? first.message + (first.line > 0 ? ` (${path.basename(first.file)}, line ${first.line})` : '') : result.message || 'The program could not be compiled.';
  if (/has not been imported/.test(text)) vscode.window.showErrorMessage(text, 'Import').then(b => { if (b) importTurbo(); });
  else if (first && first.line > 0) vscode.window.showErrorMessage(text, 'Explain').then(b => { if (b) helpText(first.message).then(t => t ? showHelp(t) : noPage()); });
  else vscode.window.showErrorMessage(text);
}

/** The active C or C++ file, saved to disk together with its unsaved neighbours. */
async function target(wantSource = true) {
  if (!vscode.workspace.isTrusted) { vscode.window.showWarningMessage('Trust this folder before using Turbo C++ here.'); return null; }
  let doc = vscode.window.activeTextEditor && vscode.window.activeTextEditor.document;
  if (!doc || !isC(doc)) { vscode.window.showInformationMessage('Open a .CPP or .C file first.'); return null; }
  if (doc.isUntitled) { const uri = await vscode.workspace.save(doc.uri); if (!uri) return null; doc = await vscode.workspace.openTextDocument(uri); }
  if (doc.uri.scheme !== 'file') { vscode.window.showInformationMessage('Save this file on your computer first.'); return null; }
  if (wantSource && !isSource(doc.fileName)) { vscode.window.showInformationMessage(`${path.basename(doc.fileName)} is not a .CPP or .C file. Switch to the program's main file first.`); return null; }
  for (const d of vscode.workspace.textDocuments)
    if (d.isDirty && d.uri.scheme === 'file' && isC(d) && (d === doc || path.dirname(d.fileName) === path.dirname(doc.fileName)) && !await d.save()) return null;
  return doc;
}

function words(s) { return (s.match(/"[^"]*"|\S+/g) || []).map(w => w.replace(/^"(.*)"$/, '$1')); }

async function run() {
  if (running) { vscode.window.showInformationMessage('A program is already running. Stop it first.'); return; }
  running = {};
  try {
    const doc = await target(); if (!doc) return;
    const args = ['run', doc.fileName, '--json', ...options(doc.uri)];
    if (setting('fullSpeed', doc.uri)) args.push('--full-speed');
    if (setting('pauseWhenProgramEnds', doc.uri)) args.push('--pause');
    const job = start([...args, ...words(setting('arguments', doc.uri) || '')]); if (!job) return;
    running = job;
    vscode.commands.executeCommand('setContext', 'mtc.running', true);
    const r = await vscode.window.withProgress({ location: vscode.ProgressLocation.Window, title: `Turbo C++: running ${path.basename(doc.fileName)}` }, () => job.done);
    if (job.stopped) return;
    const result = parse(r); await show(result, doc, true);
    if (result.ok) { last = { name: path.basename(doc.fileName), ...result }; showOutput(); }
  } finally { running = null; vscode.commands.executeCommand('setContext', 'mtc.running', false); }
}

function showOutput() {
  if (!last) { vscode.window.showInformationMessage('No program has finished yet. Run one with Ctrl+F9.'); return; }
  screenView.clear();
  screenView.appendLine(last.screen === null || last.screen === undefined ? '(The program ended in graphics mode, so there is no text screen to show.)' : last.screen);
  screenView.appendLine('');
  if (last.trouble) screenView.appendLine(`** ${last.trouble} **`);
  screenView.appendLine(`[${last.name} ended${typeof last.exitCode === 'number' ? ` with exit code ${last.exitCode}` : ''}]`);
  screenView.show(true);
}

let checking = 0;
async function compile(doc, reveal) {
  const turn = ++checking, job = start(['check', doc.fileName, '--json', ...options(doc.uri)]); if (!job) return;
  const version = doc.version, result = parse(await job.done);
  if (turn !== checking || (doc.version !== version && !reveal)) return; // a newer check has started
  await show(result, doc, reveal);
  if (reveal && result.ok) { const n = result.diagnostics.filter(d => d.severity === 'warning').length; vscode.window.showInformationMessage(n ? `Compiled with ${n} warning${n > 1 ? 's' : ''}. See the Problems panel.` : 'Compiled with no errors or warnings.'); }
}

async function build() {
  const doc = await target(); if (!doc) return;
  const exe = path.join(path.dirname(doc.fileName), path.basename(doc.fileName, path.extname(doc.fileName)) + '.EXE');
  if (fs.existsSync(exe) && await vscode.window.showWarningMessage(`${path.basename(exe)} already exists. Replace it?`, { modal: true }, 'Replace') !== 'Replace') return;
  const job = start(['build', doc.fileName, '-o', exe, '--json', ...options(doc.uri)]); if (!job) return;
  const result = parse(await job.done);
  await show(result, doc, true);
  if (result.ok) vscode.window.showInformationMessage(`Created ${path.basename(exe)}. It is a DOS program, so it runs in DOSBox-X.`);
}

async function debug() {
  const doc = await target(false); if (!doc) return;
  const job = start(['debug', doc.fileName, '--json']); if (!job) return;
  const result = parse(await vscode.window.withProgress({ location: vscode.ProgressLocation.Notification, title: 'The original Turbo C++ is open. F7 = step into, F8 = step over, Alt+X = return.' }, () => job.done));
  if (!result.ok) vscode.window.showErrorMessage((result.diagnostics[0] && result.diagnostics[0].message) || result.message);
}

async function importTurbo() {
  let kind = 'File';
  if (process.platform !== 'darwin') { kind = await vscode.window.showQuickPick([{ label: 'File', description: 'a .7z or .zip with the install disks' }, { label: 'Folder', description: 'with the disks, or an installed copy' }], { title: 'Where is your own copy of Turbo C++ 3.0?' }); if (!kind) return; kind = kind.label; }
  const pick = await vscode.window.showOpenDialog({ title: 'Choose your own copy of Turbo C++ 3.0', canSelectFiles: kind === 'File', canSelectFolders: kind === 'Folder' || process.platform === 'darwin', filters: kind === 'File' ? { Archives: ['7z', 'zip'] } : undefined });
  if (!pick) return;
  const job = start(['import', pick[0].fsPath, '--json']); if (!job) return;
  const result = parse(await vscode.window.withProgress({ location: vscode.ProgressLocation.Notification, title: 'Importing Turbo C++ 3.0...' }, () => job.done));
  if (result.ok) { helpCache.clear(); vscode.window.showInformationMessage('Turbo C++ 3.0 was imported. Press Ctrl+F9 to run a program.'); }
  else vscode.window.showErrorMessage((result.diagnostics[0] && result.diagnostics[0].message) || result.message || 'Import failed.');
}

/** Turns on the automatic features for this folder only, so modern C++ projects are left alone. */
async function setupFolder() {
  const doc = vscode.window.activeTextEditor && vscode.window.activeTextEditor.document;
  const folder = (doc && vscode.workspace.getWorkspaceFolder(doc.uri)) || (vscode.workspace.workspaceFolders || [])[0];
  if (!folder) { vscode.window.showInformationMessage('Open the folder with your Turbo C++ programs first (File > Open Folder).'); return; }
  const where = vscode.workspace.workspaceFile ? vscode.ConfigurationTarget.WorkspaceFolder : vscode.ConfigurationTarget.Workspace;
  const mtc = vscode.workspace.getConfiguration('mtc', folder.uri);
  await mtc.update('checkOnSave', true, where); await mtc.update('hoverHelp', true, where);
  for (const languageId of ['c', 'cpp']) await vscode.workspace.getConfiguration('files', { uri: folder.uri, languageId }).update('encoding', 'cp437', where, true);
  // Microsoft's C/C++ extension checks for modern C++ and would mark Turbo C++ headers and code as wrong.
  const ms = vscode.extensions.getExtension('ms-vscode.cpptools');
  if (ms) await vscode.workspace.getConfiguration('C_Cpp', folder.uri).update('errorSquiggles', 'disabled', where);
  vscode.window.showInformationMessage(`${folder.name} is set up for Turbo C++: files are checked when saved, and hovering shows Turbo C++ help.${ms ? ' Modern C++ error marks are off in this folder.' : ''}`);
}

const helpCache = new Map();
async function helpText(what) {
  if (!helpCache.has(what)) {
    const job = findTool() && start(['help', what]); if (!job) return null;
    const r = await job.done; helpCache.set(what, r.code === 0 ? r.out.trimEnd() : null);
  }
  return helpCache.get(what);
}
function showHelp(text) { helpView.clear(); helpView.appendLine(text.replace(/^\[.*\]\r?\n/, '')); helpView.show(true); }
function noPage() { vscode.window.showInformationMessage('The original help has no page for this message.'); }
function wordAt(doc, pos) { const r = doc.getWordRangeAtPosition(pos, /#?[A-Za-z_]\w*/); return r && doc.getText(r); }

async function help() {
  const ed = vscode.window.activeTextEditor; if (!ed) return;
  const w = wordAt(ed.document, ed.selection.active), text = w && await helpText(w);
  if (text) showHelp(text); else vscode.window.showInformationMessage(w ? `No help found for ${w}.` : 'Put the cursor on a word first.');
}
async function explain(message) {
  const ed = vscode.window.activeTextEditor;
  if (typeof message !== 'string') { const d = ed && (problems.get(ed.document.uri) || []).find(x => x.range.start.line === ed.selection.active.line); if (!d) { vscode.window.showInformationMessage('Put the cursor on a line that Turbo C++ marked.'); return; } message = d.message; }
  const text = await helpText(message); if (text) showHelp(text); else noPage();
}

function activate(context) {
  problems = vscode.languages.createDiagnosticCollection('turbo-cpp');
  helpView = vscode.window.createOutputChannel('Turbo C++ Help');
  screenView = vscode.window.createOutputChannel('Turbo C++ Output');
  const on = (id, f) => vscode.commands.registerCommand(id, f), files = [{ language: 'c', scheme: 'file' }, { language: 'cpp', scheme: 'file' }];
  context.subscriptions.push(problems, helpView, screenView,
    on('mtc.run', run), on('mtc.build', build), on('mtc.debug', debug), on('mtc.help', help), on('mtc.explain', explain), on('mtc.output', showOutput), on('mtc.import', importTurbo), on('mtc.setupFolder', setupFolder),
    on('mtc.stop', () => { if (running && running.child) { running.stopped = true; kill(running.child); } }),
    on('mtc.compile', async () => { const d = await target(); if (d) await compile(d, true); }),
    vscode.workspace.onDidSaveTextDocument(d => { if (isC(d) && d.uri.scheme === 'file' && isSource(d.fileName) && !running && vscode.workspace.isTrusted && setting('checkOnSave', d.uri) && findTool()) compile(d, false); }),
    vscode.workspace.onDidCloseTextDocument(d => problems.delete(d.uri)),
    vscode.languages.registerCodeActionsProvider(files, { provideCodeActions(doc, range, ctx) {
      return ctx.diagnostics.filter(d => d.source === 'Turbo C++').map(d => { const a = new vscode.CodeAction('Explain this Turbo C++ message', vscode.CodeActionKind.QuickFix); a.diagnostics = [d]; a.command = { command: 'mtc.explain', title: a.title, arguments: [d.message] }; return a; });
    } }, { providedCodeActionKinds: [vscode.CodeActionKind.QuickFix] }),
    vscode.languages.registerHoverProvider(files, { async provideHover(doc, pos) {
      if (!vscode.workspace.isTrusted || !setting('hoverHelp', doc.uri)) return null;
      const w = wordAt(doc, pos), before = doc.lineAt(pos.line).text.slice(0, pos.character); if (!w || before.includes('//')) return null;
      const t = await helpText(w); if (!t) return null;
      const lines = t.split(/\r?\n/), md = new vscode.MarkdownString(); md.appendMarkdown('**Turbo C++ help**');
      md.appendCodeblock(lines.slice(1).filter(l => !/^[\s▄▀]*$/.test(l)).slice(0, 18).join('\n'), 'text');
      return new vscode.Hover(md);
    } }));
}
function deactivate() { if (running && running.child) kill(running.child); }
module.exports = { activate, deactivate };
