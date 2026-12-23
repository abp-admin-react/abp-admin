import assert from 'node:assert/strict';
import test from 'node:test';
import { checkScript } from './comment-lint.mjs';

const constraint =
  '外部约束：SignalR 允许同名处理器共存。修改风险：重复订阅会使同一消息触发两次刷新。';
const endpoint =
  "export function users() {return request('/api/users',{method:'GET'})}";

for (const [name, path, source] of [
  [
    'URL、正则、字符串及模板字面量',
    'client.ts',
    "const s = ['https://a/', /[/*]/, `/*text*/`];",
  ],
  ['JSX 文本', 'view.tsx', 'const v = <span>// literal</span>'],
  ['Node 解释器声明', 'cli.mjs', '#!/usr/bin/env node\nprocess.exitCode = 0;'],
  ['许可声明', 'licenses.js', '/* SPDX-License-Identifier: MIT */'],
  [
    '绑定真实导出请求的 API 契约',
    'users.ts',
    `/** 返回当前用户可访问的账号 GET /api/users */\n${endpoint}`,
  ],
  [
    '公开声明字段契约',
    'types.d.ts',
    'declare namespace API { type Limit = { /** null 表示不限制。 */ max: number | null; }; }',
  ],
  ['外部接口约束', 'signalr.ts', `// ${constraint}`],
  ['测试环境指令', 'client.test.ts', '// @vitest-environment node\nexport {};'],
]) {
  test(name, () => assert.deepEqual(checkScript(path, source), []));
}

for (const [name, path, source] of [
  ['行尾复述', 'a.cjs', 'const a=1; // 定义变量'],
  ['废弃代码', 'b.mjs', '/* doWork() */'],
  ['JSX 表达式注释', 'c.tsx', 'const v = <div>{/* hidden */}</div>'],
  ['模板插值内的注释', 'd.mts', `const v = \`text \${ /* hidden */ ${4} }\`;`],
  ['禁用类型检查', 'e.cts', '// @ts-ignore'],
  ['伪造环境指令', 'f.ts', '// @vitest-environment node'],
  ['借许可证禁用检查', 'l.js', '// Copyright 2026 Example eslint-disable'],
  ['普通 JSDoc', 'g.ts', '/** 描述实现 */ export const x = 1;'],
  [
    '伪装为契约的禁用指令',
    'h.ts',
    `/** eslint-disable GET /api/users */\n${endpoint}`,
  ],
  [
    '接口路径不匹配',
    'h.ts',
    `/** 返回当前用户可访问的账号 GET /api/user */\n${endpoint}`,
  ],
  [
    '接口方法不匹配',
    'i.ts',
    `/** 返回当前用户可访问的账号 POST /api/users */\n${endpoint}`,
  ],
  [
    '生成器空文档',
    'i.ts',
    `/** 此处后端没有提供注释 GET /api/users */\n${endpoint}`,
  ],
  ['约束缺少修改风险', 'j.ts', '// 外部约束：整个操作由上游系统管理。'],
  ['语法错误', 'k.ts', 'const broken = {'],
]) {
  test(name, () => assert.equal(checkScript(path, source).length, 1));
}

test('多个错误使用 1 起始行列号', () => {
  const locations = checkScript('many.ts', '// first\n  /* second */').map(
    ({ line, column }) => [line, column],
  );
  assert.deepEqual(locations, [
    [1, 1],
    [2, 3],
  ]);
});
