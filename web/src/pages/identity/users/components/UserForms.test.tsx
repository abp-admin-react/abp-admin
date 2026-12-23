import type { ProFormInstance } from '@ant-design/pro-components';
import { describe, expect, it, vi } from 'vitest';
import { fillRandomPassword, generateRandomPassword } from './UserForms';

describe('generateRandomPassword', () => {
  const SAMPLES = 50;

  it('长度固定 16，且只含白名单字符', () => {
    for (let i = 0; i < SAMPLES; i++) {
      expect(generateRandomPassword()).toMatch(
        /^[A-Za-z0-9!@#$%^&*\-_=+]{16}$/,
      );
    }
  });

  it('每条都含小写/大写/数字/特殊字符各至少 1 位', () => {
    for (let i = 0; i < SAMPLES; i++) {
      const password = generateRandomPassword();
      expect(password).toMatch(/[a-z]/);
      expect(password).toMatch(/[A-Z]/);
      expect(password).toMatch(/[0-9]/);
      expect(password).toMatch(/[!@#$%^&*\-_=+]/);
    }
  });

  it('不包含易混淆字符（l / I / O / 0 / 1）', () => {
    for (let i = 0; i < SAMPLES; i++) {
      expect(generateRandomPassword()).not.toMatch(/[lIO01]/);
    }
  });

  it('多次调用不产出重复值（随机源有效）', () => {
    const samples = new Set(
      Array.from({ length: 20 }, () => generateRandomPassword()),
    );
    expect(samples.size).toBe(20);
  });

  it('随机源必须走 crypto.getRandomValues（密码材料不落 Math.random）', () => {
    const spy = vi.spyOn(crypto, 'getRandomValues');
    try {
      generateRandomPassword();
      expect(spy).toHaveBeenCalled();
    } finally {
      spy.mockRestore();
    }
  });
});

describe('fillRandomPassword', () => {
  it('把生成的密码写入表单的 password 字段', () => {
    const setFieldsValue = vi.fn();
    fillRandomPassword({ setFieldsValue } as unknown as ProFormInstance);
    expect(setFieldsValue).toHaveBeenCalledTimes(1);
    expect(setFieldsValue).toHaveBeenCalledWith({
      password: expect.stringMatching(/^[A-Za-z0-9!@#$%^&*\-_=+]{16}$/),
    });
  });

  it('表单引用为空时静默安全（弹窗未挂载时按钮不可达，防御可选链语义）', () => {
    expect(() => fillRandomPassword(undefined)).not.toThrow();
  });
});
