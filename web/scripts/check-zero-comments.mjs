import { execFileSync, spawnSync } from 'node:child_process';
import {
  existsSync,
  mkdtempSync,
  readFileSync,
  rmSync,
  writeFileSync,
} from 'node:fs';
import { tmpdir } from 'node:os';
import { join, sep } from 'node:path';
import { fileURLToPath } from 'node:url';
import {
  auxiliaryPattern,
  checkAuxiliary,
  checkNativeComment,
} from './comment-aux.mjs';
import { checkScript } from './comment-lint.mjs';
import { checkMarkup, markupPattern } from './comment-markup.mjs';

const repo = fileURLToPath(new URL('../../', import.meta.url));
const temp = mkdtempSync(join(tmpdir(), 'abp-comments-'));
const staged = process.argv.includes('--staged');
const root = staged ? temp : repo;
const options = { cwd: repo, encoding: 'utf8', maxBuffer: 32 * 1024 * 1024 };
const manifest = join(temp, 'sources.json');
const tools = 'scripts/CommentLint';
const dotnet = [
  'run',
  '--project',
  tools,
  '--configuration',
  'Release',
  '--no-launch-profile',
  '--',
];
const checks = [
  [/\.[cm]?[jt]sx?$/i, checkScript],
  [markupPattern, checkMarkup],
  [auxiliaryPattern, checkAuxiliary],
];

function gitPaths() {
  const args = staged
    ? ['diff', '--cached', '--name-only', '--diff-filter=ACMRT', '-z']
    : ['ls-files', '--cached', '--others', '--exclude-standard', '-z'];
  const paths = execFileSync('git', args, options).split('\0').filter(Boolean);
  if (staged && paths.length) {
    execFileSync(
      'git',
      ['checkout-index', '--stdin', '-z', `--prefix=${temp}${sep}`],
      {
        ...options,
        input: `${paths.join('\0')}\0`,
      },
    );
  }
  return staged ? paths : paths.filter((p) => existsSync(join(root, p)));
}

function report(path, errors) {
  for (const { line, column, message } of errors) {
    console.error(`${path}(${line},${column}): error ZC001: ${message}`);
    process.exitCode = 1;
  }
}

function lintStagedWeb(paths) {
  if (!paths.some((path) => /^web\/.*\.(?:[cm]?[jt]sx?|css)$/i.test(path)))
    return;
  const config = 'web/biome.json';
  writeFileSync(
    join(temp, config),
    execFileSync('git', ['show', `:${config}`], options),
  );
  const biome = fileURLToPath(import.meta.resolve('@biomejs/biome/bin/biome'));
  execFileSync(process.execPath, [biome, 'lint', '--error-on-warnings', '.'], {
    cwd: join(temp, 'web'),
    stdio: 'inherit',
  });
}

function checkNative(paths, pattern, executable, args) {
  const files = paths.filter((p) => pattern.test(p));
  if (!files.length) return;
  writeFileSync(manifest, JSON.stringify(files));
  const result = execFileSync(executable, [...args, root, manifest], options);
  for (const [path, line, column, value] of JSON.parse(result)) {
    report(path, checkNativeComment(line, column, value));
  }
}

try {
  const paths = gitPaths();
  const cs = paths.filter((p) => /\.csx?$/i.test(p));
  if (cs.length) {
    writeFileSync(manifest, JSON.stringify(cs));
    const result = spawnSync('dotnet', [...dotnet, root, manifest], {
      cwd: repo,
      env: { ...process.env, MSBUILDUSESERVER: '0' },
      stdio: 'inherit',
    });
    if (result.error) throw result.error;
    if (result.status !== 0) process.exitCode = 1;
  }
  checkNative(
    paths,
    /\.py$/i,
    process.platform === 'win32' ? 'python' : 'python3',
    [`${tools}/python_comments.py`],
  );
  checkNative(paths, /\.(?:ps1|psm1|psd1)$/i, 'pwsh', [
    '-NoProfile',
    '-File',
    `${tools}/powershell-comments.ps1`,
  ]);
  let checked = 0;
  for (const path of paths) {
    const entry = checks.find(([pattern]) => pattern.test(path));
    if (!entry) continue;
    const source = readFileSync(join(root, path), 'utf8').replace(
      /^\uFEFF/,
      '',
    );
    report(path, entry[1](path, source));
    checked++;
  }
  console.log(`Checked ${checked} script, markup and configuration files.`);
  if (staged && !process.exitCode) lintStagedWeb(paths);
} finally {
  rmSync(temp, { recursive: true, force: true });
}
