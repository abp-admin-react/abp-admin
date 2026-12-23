import { Parser } from 'yaml';
import { checkScript } from './comment-lint.mjs';
import { isExternalConstraint, isLicense } from './comment-policy.mjs';

export const markupPattern =
  /\.(?:css|less|scss|html?|cshtml|svg|jsonc?|json\.example|csproj|slnx|props|targets|config|xml|dotsettings|ya?ml)$/i;

function position(source, offset) {
  const lines = source.slice(0, offset).split(/\r\n?|\n/);
  return { line: lines.length, column: lines.at(-1).length + 1 };
}

function visitYaml(token, report) {
  if (!token || typeof token !== 'object') return;
  if (token.type === 'comment') {
    report(token.offset, token.source.slice(1));
    return;
  }
  for (const child of Object.values(token)) visitYaml(child, report);
}

function scanSlashComments(source, report, start = 0) {
  const tokens =
    /"(?:\\[\s\S]|[^"\\])*"|'(?:\\[\s\S]|[^'\\])*'|url\(\s*[^\s()'"]+\s*\)|https?:\/\/[^\s<>"']*|\/\*([\s\S]*?)(?:\*\/|$)|\/\/([^\r\n]*)/gi;
  for (const match of source.matchAll(tokens)) {
    const text = match[1] ?? match[2];
    if (text !== undefined) report(start + match.index, text);
  }
}

function scanMarkup(path, source, report, errors) {
  const razor = /\.cshtml$/i.test(path);
  if (razor) {
    source = source.replace(/@\*([\s\S]*?)(?:\*@|$)/g, (raw, text, offset) => {
      report(offset, text);
      return raw.replace(/[^\r\n]/g, ' ');
    });
  }
  const tokens =
    /<!\[CDATA\[[\s\S]*?\]\]>|<!--(?<comment>[\s\S]*?)(?:-->|$)|<(?<tag>script|style)\b(?<attrs>[^>]*)>(?<body>[\s\S]*?)<\/\k<tag>\s*>|<[a-z](?:[^>"']|"[^"]*"|'[^']*')*>/dgi;
  let previous = 0;
  for (const match of source.matchAll(tokens)) {
    if (razor)
      scanSlashComments(source.slice(previous, match.index), report, previous);
    previous = match.index + match[0].length;
    const { comment, tag, attrs, body } = match.groups;
    if (comment !== undefined) report(match.index, comment);
    if (!tag) continue;

    const start = match.indices.groups.body[0];
    if (
      tag.toLowerCase() === 'style' ||
      /type\s*=\s*["']?application\/(?:ld\+)?json\b/i.test(attrs)
    ) {
      scanSlashComments(body, report, start);
    } else {
      const base = position(source, start);
      for (const issue of checkScript('inline.js', body)) {
        errors.push({
          line: base.line + issue.line - 1,
          column: issue.column + (issue.line === 1 ? base.column - 1 : 0),
          message: issue.message,
        });
      }
    }
  }
  if (razor) scanSlashComments(source.slice(previous), report, previous);
}

export function checkMarkup(path, source) {
  const errors = [];
  function report(offset, raw) {
    const text = raw.trim();
    if (isLicense(text) || isExternalConstraint(text)) return;
    errors.push({
      ...position(source, offset),
      message: '不允许配置、样式或标记中的普通注释',
    });
  }

  if (/\.ya?ml$/i.test(path)) {
    for (const token of new Parser().parse(source)) visitYaml(token, report);
  } else if (/\.(?:css|less|scss|jsonc?|json\.example)$/i.test(path)) {
    scanSlashComments(source, report);
  } else {
    scanMarkup(path, source, report, errors);
  }
  return errors;
}
