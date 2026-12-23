import { isExternalConstraint, isLicense } from './comment-policy.mjs';

export const auxiliaryPattern =
  /(?:^|\/)(?:Dockerfile(?:\.[^/]+)?|\.env(?:\.[^/]+)?|\.(?:dockerignore|editorconfig|gitignore|gitattributes|npmrc|yarnrc)|\.husky\/[^/]+|[^/]+\.(?:conf|template|ini|toml|sh|bash|sql))$/i;

export function checkNativeComment(line, column, value) {
  if (
    line === 1 &&
    column === 1 &&
    /^#!\/(?:usr\/bin\/env |bin\/)[\w.-]+$/.test(value)
  )
    return [];
  const text = value
    .replace(/^(?:<#|#|--|\/\*)\s*/, '')
    .replace(/(?:#>|\*\/)$/, '')
    .trim();
  if (isExternalConstraint(text) || isLicense(text)) return [];
  return [{ line, column, message: 'Unexpected comment' }];
}

export function checkAuxiliary(path, source) {
  const sql = path.endsWith('.sql');
  const shell = /\.(?:sh|bash)$|\/\.husky\//.test(path);
  const syntax = sql
    ? /'(?:''|[^'])*'|"(?:""|[^"])*"|(--[^\r\n]*|\/\*[\s\S]*?\*\/)/g
    : /"(?:\\.|[^"\\])*"|'[^']*'|(?:^|[ \t])([#][^\r\n]*)/gm;
  const errors = [];
  for (const match of source.matchAll(syntax)) {
    if (!match[1]) continue;
    const offset = match.index + match[0].length - match[1].length;
    const line = source.slice(0, offset).split('\n').length;
    const column = offset - source.lastIndexOf('\n', offset - 1);
    if (!shell && match[1].startsWith('#!')) {
      errors.push({
        line,
        column,
        message: 'Unexpected interpreter directive',
      });
    } else {
      errors.push(...checkNativeComment(line, column, match[1]));
    }
  }
  return errors;
}
