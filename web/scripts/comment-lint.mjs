import { parse } from '@babel/parser';
import {
  isExternalConstraint,
  isLicense,
  suppression,
} from './comment-policy.mjs';

function docOf(node) {
  const comment = node.leadingComments?.at(-1);
  if (
    comment?.type === 'CommentBlock' &&
    comment.value.startsWith('*') &&
    node.loc.start.line - comment.loc.end.line <= 1 &&
    !suppression.test(comment.value) &&
    !/(?:TODO|FIXME|此处后端没有提供注释)/i.test(comment.value)
  ) {
    return comment;
  }
}

function documentsEndpoint(doc, fn, source) {
  const match = /\s(GET|POST|PUT|DELETE|PATCH) (\/api\/\S+)\s*$/.exec(
    doc.value,
  );
  if (!match || doc.value.slice(1, match.index).trim().length < 6) return false;
  const [, method, path] = match;
  const call = fn.body.body.find(
    (node) => node.type === 'ReturnStatement',
  )?.argument;
  if (call?.type !== 'CallExpression' || call.callee.name !== 'request')
    return false;
  const [url, options] = call.arguments;
  return (
    options?.type === 'ObjectExpression' &&
    source.slice(url.start + 1, url.end - 1) === path &&
    options.properties.some(
      (prop) =>
        prop.type === 'ObjectProperty' &&
        prop.key.name === 'method' &&
        prop.value.value === method,
    )
  );
}

function publicContracts(program, source, ambient) {
  const allowed = new Set();
  for (const statement of program.body) {
    if (
      ambient &&
      statement.type === 'TSModuleDeclaration' &&
      statement.declare &&
      statement.body?.type === 'TSModuleBlock'
    ) {
      for (const type of statement.body.body) {
        if (
          type.type !== 'TSTypeAliasDeclaration' ||
          type.typeAnnotation.type !== 'TSTypeLiteral'
        )
          continue;
        for (const property of type.typeAnnotation.members) {
          const doc = docOf(property);
          if (
            doc &&
            property.type === 'TSPropertySignature' &&
            doc.value.slice(1).trim().length >= 6
          ) {
            allowed.add(doc);
          }
        }
      }
    }
    if (statement.type !== 'ExportNamedDeclaration') continue;
    const fn = statement.declaration;
    if (fn?.type !== 'FunctionDeclaration') continue;
    const doc = docOf(statement);
    if (doc && documentsEndpoint(doc, fn, source)) allowed.add(doc);
  }
  return allowed;
}

export function checkScript(path, source) {
  const typed = /\.[cm]?tsx?$/i.test(path);
  const ambient = /\.d\.[cm]?ts$/i.test(path);
  const plugins = ['decorators-legacy'];
  if (typed) plugins.push(['typescript', { dts: ambient }]);
  if (!typed || path.endsWith('x')) plugins.push('jsx');
  let ast;
  try {
    ast = parse(source, { sourceType: 'unambiguous', plugins });
  } catch (error) {
    if (!error.loc) throw error;
    return [
      {
        line: error.loc.line,
        column: error.loc.column + 1,
        message: error.message,
      },
    ];
  }
  if (!ast.comments.length) return [];
  const contracts = publicContracts(ast.program, source, ambient);
  const errors = [];
  for (const comment of ast.comments) {
    const text = comment.value.trim();
    const { line, column } = comment.loc.start;
    if (isLicense(text) || isExternalConstraint(text) || contracts.has(comment))
      continue;
    if (
      line === 1 &&
      column === 0 &&
      /\.(?:test|spec)\.[cm]?[jt]sx?$/.test(path) &&
      /^@vitest-environment (?:node|happy-dom|jsdom)$/.test(text)
    )
      continue;
    errors.push({
      line,
      column: column + 1,
      message: '禁止普通脚本注释，请用命名或类型表达意图',
    });
  }
  return errors;
}
