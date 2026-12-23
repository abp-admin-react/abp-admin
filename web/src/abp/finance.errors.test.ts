import { describe, expect, it, vi } from 'vitest';
import {
  accountErrorText,
  accountInvalidFields,
  financeErrorFields,
  financeErrorText,
} from './finance';

vi.mock('@umijs/max', () => ({ request: vi.fn() }));

function serverError(error: object) {
  return { response: { data: { error } } };
}

describe('财务科目错误定位', () => {
  it.each([
    ['Type/Direction', ['type', 'normalSide']],
    ['direction', ['normalSide']],
    [' ParentID ', ['parentId']],
    ['Name', ['name']],
    ['Currency', []],
  ] as const)('业务字段 %s 映射到可编辑表单项', (field, expected) => {
    const error = serverError({
      code: 'Finance:InvalidEvent',
      data: { field },
      validationErrors: [{ members: ['Code'] }],
    });
    expect(accountInvalidFields(error)).toEqual(expected);
    expect(accountErrorText(error, 'create')).toBeNull();
  });

  it('合并多个模型校验错误，忽略缺失成员、只读字段和重复字段', () => {
    const error = serverError({
      validationErrors: [
        { members: ['Code', 'IsSystem', 'Direction'] },
        { message: 'invalid' },
        { members: ['CODE', 'ParentId', 'Type/Direction'] },
      ],
    });
    expect(accountInvalidFields(error)).toEqual([
      'code',
      'normalSide',
      'parentId',
      'type',
    ]);
  });

  it.each([
    ['Finance:AccountNotFound', { ParentId: 'SELF' }, '不能选自己做上级科目'],
    [
      'Finance:Account:NotFound',
      { parentId: 'parent' },
      '上级科目不存在，请刷新后重选',
    ],
    ['Finance:Account:NotFound', {}, '科目不存在，请刷新后重试'],
  ] as const)('%s 根据上级信息 %j 区分缺失对象', (code, data, expected) => {
    expect(
      accountErrorText(serverError({ code, data }), 'update', 'self'),
    ).toBe(expected);
  });

  it.each([
    ['delete', '科目 001 已有记账记录，不能删除，可以停用'],
    ['update', '科目 001 已有记账记录，不能改类型或方向'],
  ] as const)('已有分录时给出与 %s 操作对应的提示', (operation, expected) => {
    const error = {
      info: { code: 'Finance:Account:HasEntries', data: { Code: '001' } },
    };
    expect(accountErrorText(error, operation)).toBe(expected);
  });
});

describe('财务调账错误兼容', () => {
  it.each([
    [
      serverError({ data: { Fields: 'Amount,Lines; Summary' } }),
      ['amount', 'lines', 'summary'],
    ],
    [
      { info: { data: { fields: ['Lines', ' Amount ', 'Lines'] } } },
      ['lines', 'amount'],
    ],
    [{ data: { fields: 'Amount Summary' } }, ['amount', 'summary']],
    [
      {
        data: {
          error: { validationErrors: [{ members: ['Lines[0].Credit'] }] },
        },
      },
      ['lines[0].Credit'],
    ],
    [{ error: { data: { fields: 'Currency' } } }, ['currency']],
    [serverError({ code: 'Finance:InvalidInput' }), []],
    [serverError({ validationErrors: [{ members: null }, null] }), []],
    [null, []],
  ] as const)('从错误响应 %# 中还原表单字段', (error, expected) => {
    expect(financeErrorFields(error)).toEqual(expected);
  });

  it('同时存在业务校验和模型校验时保留首次出现顺序', () => {
    const error = serverError({
      data: { fields: 'Lines,Amount' },
      validationErrors: [{ members: ['Summary', 'Amount'] }],
    });
    expect(financeErrorFields(error)).toEqual(['lines', 'amount', 'summary']);
  });

  it('原始响应和标准化错误同时存在时按标准化错误码展示', () => {
    const error = {
      ...serverError({ code: 'Finance:Adjust:InvalidStatus' }),
      info: { code: 'Finance:Adjust:SelfApproveNotAllowed' },
    };
    expect(financeErrorText(error)).toBe('不能审批自己发起的调账');
  });

  it.each([
    [
      serverError({ code: 'Client:Forbidden', message: '本月已关账' }),
      '本月已关账',
    ],
    [{ info: { message: '请刷新' } }, '请刷新'],
    [undefined, '操作失败'],
  ] as const)(
    '没有专用文案时保留服务端原因或使用兜底提示 %#',
    (error, expected) => {
      expect(financeErrorText(error)).toBe(expected);
    },
  );
});
