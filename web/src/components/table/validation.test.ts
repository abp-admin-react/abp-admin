import { describe, expect, it } from 'vitest';
import type { GridQuery } from '@/abp/gridQuery';
import { type ColumnKind, inputHint, serverHint } from './validation';

const columns = [
  { field: 'count', label: '次数', kind: 'number' },
  { field: 'id', label: '会员 ID', kind: 'uuid' },
  { field: 'amount', label: '余额', kind: 'decimal' },
] satisfies { field: string; label: string; kind: ColumnKind }[];

function input(field: string, value: string, valueTo?: string): GridQuery {
  return {
    skipCount: 0,
    maxResultCount: 20,
    sort: [],
    filters: [
      {
        field,
        join: 'and',
        conditions: [{ op: valueTo ? 'between' : 'eq', value, valueTo }],
      },
    ],
  };
}

describe('列表查询校验', () => {
  it.each([
    '2B36C3D1-FBDD-46DD-AJD9-F069FEF44075',
    '2B36C3D1FBDD46DDA0D9F069FEF44075',
    '{2B36C3D1-FBDD-46DD-A0D9-F069FEF44075}',
    '2b36c3d1-fbdd-46dd-a0d9-f069fef4407',
    '2b36c3d1-fbdd-46dd-a0d9-f069fef440750',
    '2b36c3d1-fbdd-46dd-a0d9-f069fef44075 ',
  ])('拒绝格式不完整的 UUID 区间端点 %s', (value) => {
    const valid = '2b36c3d1-fbdd-46dd-a0d9-f069fef44075';
    expect(inputHint(input('id', valid, value), columns)).toContain(
      '完整的 UUID',
    );
    expect(inputHint(input('id', value, valid), columns)).toContain(
      '完整的 UUID',
    );
  });
  it('UUID 只限制格式，兼容大写和空 GUID，重复校验不会改变结果', () => {
    const query = input(
      'id',
      '2B36C3D1-FBDD-46DD-A0D9-F069FEF44075',
      '00000000-0000-0000-0000-000000000000',
    );
    expect(inputHint(query, columns)).toBeUndefined();
    expect(inputHint(query, columns)).toBeUndefined();
  });
  it('拒绝非数字和无穷值，范围两端与不等条件同样校验', () => {
    const excludes = input('count', 'NaN');
    excludes.filters[0].conditions[0].op = 'ne';
    expect(inputHint(excludes, columns)).toContain('「次数」');
    expect(inputHint(input('count', '0', '1x'), columns)).toContain('「次数」');
    expect(inputHint(input('count', '9'.repeat(400)), columns)).toContain(
      '「次数」',
    );
    expect(inputHint(input('count', '-1', '0'), columns)).toBeUndefined();
  });
  it('本地识别未输完的 UUID 和金额区间两端的非法字符', () => {
    expect(inputHint(input('id', '1fba'), columns)).toContain('完整的 UUID');
    expect(
      inputHint(input('id', '23ab946e-cb89-4f83-b767-cdb76cb98c83'), columns),
    ).toBeUndefined();
    expect(inputHint(input('amount', '1', '2x'), columns)).toContain(
      '「余额」',
    );
    expect(
      inputHint(input('amount', '-.5', '+9007199254740993.89'), columns),
    ).toBeUndefined();
  });
  it('只解释后端 400 校验信封，未知成员使用本地通用文案', () => {
    const data = {
      error: { validationErrors: [{ members: ['query'], message: 'secret' }] },
    };
    expect(serverHint({ response: { status: 400, data } }, columns)).toBe(
      '查询条件无效，请检查关键词、各列筛选和排序。',
    );
    expect(
      serverHint({ response: { status: 500, data } }, columns),
    ).toBeUndefined();
    expect(serverHint(new Error('secret'), columns)).toBeUndefined();
  });
});
