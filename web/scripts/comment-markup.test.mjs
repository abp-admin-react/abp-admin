import assert from 'node:assert/strict';
import test from 'node:test';
import { checkMarkup, markupPattern } from './comment-markup.mjs';

const rejected = [
  ['theme.less', 'a { color: red; // aside\n}', 1, 17],
  ['theme.css', '\n  /* stylelint-disable */', 2, 3],
  ['theme.scss', '$red: red;// old', 1, 11],
  ['data.json', '{"x":// disabled\ntrue}', 1, 6],
  ['data.jsonc', '{"x": 1 /* old */}', 1, 9],
  ['config.json.example', '// TODO', 1, 1],
  ['project.csproj', '<Project>\r\n  <!-- note -->\r\n</Project>', 2, 3],
  [
    'Directory.Build.props',
    '<Project><!-- 外部约束：TODO --></Project>',
    1,
    10,
  ],
  ['NuGet.Config', '<!-- -->', 1, 1],
  ['jobs.yml', 'build: true  # enable', 1, 14],
  ['compose.yaml', 'a: | # old\n  run', 1, 6],
  ['shape.svg', '<svg><!-- note --></svg>', 1, 6],
  ['index.html', '<script>/* disabled */</script>', 1, 9],
  ['index.html', '<style>\n /* old */\n</style>', 2, 2],
  ['login.cshtml', '<main>@* note *@</main>', 1, 7],
  ['login.cshtml', '@{\n  // old\n}', 2, 3],
  ['login.cshtml', '<script>\n  // TODO\n</script>', 2, 3],
];

for (const [path, source, line, column] of rejected) {
  test(`reports ${path} at ${line},${column}`, () => {
    assert.ok(markupPattern.test(path));
    const errors = checkMarkup(path, source);
    assert.equal(errors.length, 1);
    assert.equal(errors[0].line, line);
    assert.equal(errors[0].column, column);
  });
}

test('keeps literals, URLs, globs, block scalars and embedded regular expressions', () => {
  const examples = [
    [
      'theme.less',
      '.a { background: url(//example.com/icon.svg); content:"//"; }',
    ],
    [
      'theme.css',
      '.a { content:"/* */"; background: url(https://example.com); }',
    ],
    [
      'package.json',
      '{"files": ["**/*.js", "https://example.com", "\\"//literal"]}',
    ],
    ['workflow.yaml', 'key: "# value"\nother: |-\n  # literal\n'],
    ['index.html', '<span title="<!-- literal -->">text</span>'],
    ['index.html', '<script type="application/json">{"a":"//"}</script>'],
    ['form.cshtml', '<script>fn.replace(/\\//g, "_");</script>'],
    ['library.xml', '<![CDATA[<!-- literal -->]]>'],
  ];
  for (const [path, source] of examples) {
    assert.deepEqual(checkMarkup(path, source), [], path);
  }
});

test('permits structured external constraints and SPDX notices', () => {
  const source =
    '/* SPDX-License-Identifier: MIT */\n/* 外部约束：ProLayout 缓存顶栏旧宽度。修改风险：收窄视口时菜单可能被挤出屏幕。 */';
  assert.deepEqual(checkMarkup('a.less', source), []);
});
