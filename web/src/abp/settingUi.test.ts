import { describe, expect, it, vi } from 'vitest';

vi.mock('@umijs/max', () => ({ request: vi.fn() }));
vi.mock('@/services/abpadmin/settingUi', () => ({
  getApiSettingUi: vi.fn(),
  putApiSettingUiResetSettingValues: vi.fn(),
  putApiSettingUiSetSettingValues: vi.fn(),
}));

const { fromSettingString, toSettingString, SettingUiComponentTypes } =
  await import('./settingUi');

describe('fromSettingString', () => {
  it('空串/纯空白数字值应转 undefined（而不是 0）', () => {
    expect(
      fromSettingString('', SettingUiComponentTypes.Number),
    ).toBeUndefined();
    expect(
      fromSettingString('  ', SettingUiComponentTypes.Number),
    ).toBeUndefined();
  });

  it('非数字数字值应转 undefined，合法数字正常转换', () => {
    expect(
      fromSettingString('abc', SettingUiComponentTypes.Number),
    ).toBeUndefined();
    expect(fromSettingString('42', SettingUiComponentTypes.Number)).toBe(42);
    expect(fromSettingString('0', SettingUiComponentTypes.Number)).toBe(0);
  });

  it('checkbox 按布尔转换', () => {
    expect(fromSettingString('true', SettingUiComponentTypes.Checkbox)).toBe(
      true,
    );
    expect(fromSettingString('False', SettingUiComponentTypes.Checkbox)).toBe(
      false,
    );
  });

  it('text 原样透传，undefined/null 输入返回 undefined', () => {
    expect(fromSettingString('plain', SettingUiComponentTypes.Text)).toBe(
      'plain',
    );
    expect(
      fromSettingString(undefined, SettingUiComponentTypes.Text),
    ).toBeUndefined();
  });
});

describe('toSettingString', () => {
  it('布尔转 true/false，undefined/null 转空串，数字转十进制串', () => {
    expect(toSettingString(true)).toBe('true');
    expect(toSettingString(false)).toBe('false');
    expect(toSettingString(undefined)).toBe('');
    expect(toSettingString(null)).toBe('');
    expect(toSettingString(42)).toBe('42');
  });

  it('往返：合法数字与布尔应稳定', () => {
    expect(
      fromSettingString(toSettingString(7), SettingUiComponentTypes.Number),
    ).toBe(7);
    expect(
      fromSettingString(
        toSettingString(true),
        SettingUiComponentTypes.Checkbox,
      ),
    ).toBe(true);
  });
});
