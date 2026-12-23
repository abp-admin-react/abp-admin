import assert from 'node:assert/strict';
import test from 'node:test';
import { checkAuxiliary, checkNativeComment } from './comment-aux.mjs';
import { isExternalConstraint, isLicense } from './comment-policy.mjs';

for (const [path, example] of [
  ['Dockerfile', '# install deps'],
  ['a.sql', "select '--'; -- disabled query"],
  ['migration.sql', 'SELECT /* disabled */ 1'],
  ['.env.example', '# OLD_KEY=1'],
  ['.gitignore', '# TODO'],
  ['web/.husky/pre-commit', 'true # bypass'],
  ['proxy.conf', '# proxy_pass http://upstream;'],
]) {
  test(`reject ordinary comment in ${path}`, () => {
    assert.equal(checkAuxiliary(path, example).length, 1);
  });
}

test('distinguish executable directives and literals from comments', () => {
  assert.deepEqual(
    checkAuxiliary('a.sh', '#!/usr/bin/env bash\necho "a # b"'),
    [],
  );
  assert.deepEqual(
    checkAuxiliary('a.sql', "SELECT '--', 'it''s /* data */';"),
    [],
  );
  assert.deepEqual(checkNativeComment(1, 1, '#!/usr/bin/env python3'), []);
  assert.equal(checkNativeComment(2, 1, '#!/usr/bin/env python3').length, 1);
});

test('reject suppression directives and inactive code', () => {
  assert.equal(checkNativeComment(1, 1, '# noqa: F401').length, 1);
  assert.equal(checkNativeComment(2, 6, '<# Write-Host ok #>').length, 1);
  assert.equal(
    isExternalConstraint('外部约束：具体原因。修改风险：可观察后果。'),
    false,
  );
  assert.equal(isLicense('License: old code'), false);
  assert.equal(
    isLicense('SPDX-License-Identifier: MIT\nconst debug = 1;'),
    false,
  );
});

test('preserve license notices and documented external constraints', () => {
  assert.equal(isLicense('SPDX-License-Identifier: Apache-2.0'), true);
  assert.equal(isLicense('Copyright (c) 2026 Example'), true);
  assert.deepEqual(
    checkNativeComment(
      3,
      1,
      '# 外部约束：旧版客户端按固定顺序解析。修改风险：调换字段会破坏签名校验。',
    ),
    [],
  );
});
