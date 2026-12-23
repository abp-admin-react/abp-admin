import { ProTable } from '@ant-design/pro-components';
import {
  act,
  fireEvent,
  render,
  screen,
  waitFor,
} from '@testing-library/react';
import { useState } from 'react';
import { describe, expect, it, vi } from 'vitest';
import type { GridQuery } from '@/abp/gridQuery';
import { ListHistoryProvider } from './listHistory';
import { useLocalRows } from './useLocalRows';
import { listDefaults, type PageQuery, useProQuery } from './useProQuery';

type Row = { id: string; amount: string };
type Props = {
  query: PageQuery<Row>;
  enabled?: boolean;
  remember?: boolean;
  scope?: string;
};
const columns = [{ title: '金额', dataIndex: 'amount', sorter: true }];
const options = {
  name: '流水',
  columns,
  kinds: { amount: 'decimal' },
} as const;
const page = (amount: string, totalCount = 1) => ({
  items: [{ id: '1', amount }],
  totalCount,
});
function List({ query, enabled, remember, scope }: Props) {
  const [exportQuery, setExportQuery] = useState<GridQuery>();
  const { queryProps, refresh, searchBox } = useProQuery(query, {
    ...options,
    enabled,
    remember,
    scope,
    onQueryChange: setExportQuery,
  });
  return (
    <>
      {searchBox}
      <button type="button" onClick={refresh}>
        重新读取
      </button>
      <output>
        {exportQuery ? (exportQuery.keyword ?? '已加载') : '不可导出'}
      </output>
      <ProTable<Row>
        {...listDefaults}
        rowKey="id"
        columns={columns}
        pagination={{ defaultPageSize: 10, hideOnSinglePage: true }}
        {...queryProps}
      />
    </>
  );
}
async function choose(label: string, value: string) {
  fireEvent.mouseDown(screen.getByRole('combobox', { name: label }));
  fireEvent.click(
    await screen.findByText(value, {
      selector: '.ant-select-item-option-content',
    }),
  );
}
function submit(value: string) {
  const input = screen.getByLabelText('搜索流水');
  fireEvent.change(input, { target: { value } });
  fireEvent.keyDown(input, { key: 'Enter', keyCode: 13 });
  fireEvent.keyUp(input, { key: 'Enter', keyCode: 13 });
}
describe('ProTable 分页和筛选', () => {
  it('同一轮重建活动页时用最后成功查询重新取数，不复用结果或未提交输入', async () => {
    let revision = 1;
    const query = vi.fn(async (input: GridQuery) =>
      page(`结果${revision}-${input.keyword ?? '全部'}`),
    );
    const body = () => (
      <ListHistoryProvider>
        <List key={revision} query={query} remember />
      </ListHistoryProvider>
    );
    const view = render(body());
    await screen.findByText('结果1-全部');
    submit('已提交');
    await screen.findByText('结果1-已提交');
    fireEvent.change(screen.getByLabelText('搜索流水'), {
      target: { value: '未提交' },
    });
    query.mockClear();
    revision++;
    view.rerender(body());
    expect(screen.queryByText('结果1-已提交')).toBeNull();
    expect(screen.getByLabelText('搜索流水')).toHaveValue('已提交');
    await screen.findByText('结果2-已提交');
    expect(query).toHaveBeenCalledTimes(1);
    expect(query.mock.calls[0][0].keyword).toBe('已提交');
  });

  it('刷新时中止正在进行的查询，迟到的旧响应不覆盖新行或恢复条件', async () => {
    const pending = Promise.withResolvers<ReturnType<typeof page>>();
    const query = vi
      .fn<PageQuery<Row>>()
      .mockResolvedValueOnce(page('原结果'))
      .mockReturnValueOnce(pending.promise)
      .mockResolvedValue(page('刷新结果'));
    const body = (revision: number) => (
      <ListHistoryProvider>
        <List key={revision} query={query} remember />
      </ListHistoryProvider>
    );
    const view = render(body(1));
    await screen.findByText('原结果');
    submit('请求中');
    await waitFor(() => expect(query).toHaveBeenCalledTimes(2));
    view.rerender(body(2));
    expect(query.mock.calls[1][1].aborted).toBe(true);
    await screen.findByText('刷新结果');
    await act(async () => pending.resolve(page('迟到的结果')));
    expect(screen.queryByText('迟到的结果')).toBeNull();
    expect(screen.getByLabelText('搜索流水')).toHaveValue('');
    expect(query.mock.calls[2][0]).toEqual(query.mock.calls[0][0]);
    expect(query).toHaveBeenCalledTimes(3);
  });

  it('失败条件不覆盖最近一次成功的空结果，标签刷新重查该条件', async () => {
    const query = vi
      .fn<PageQuery<Row>>()
      .mockResolvedValueOnce(page('初始行'))
      .mockResolvedValueOnce({ items: [], totalCount: 0 })
      .mockRejectedValueOnce(new Error('offline'))
      .mockResolvedValueOnce(page('最新行'));
    const body = (version: number) => (
      <ListHistoryProvider>
        <List key={version} query={query} remember />
      </ListHistoryProvider>
    );
    const view = render(body(1));
    await screen.findByText('初始行');
    submit('未命中');
    await screen.findByText('未命中');
    submit('断网时提交');
    await screen.findByText('加载失败，请重试。');
    view.rerender(body(2));
    await screen.findByText('最新行');
    expect(query.mock.calls.map(([q]) => q.keyword)).toEqual([
      undefined,
      '未命中',
      '断网时提交',
      '未命中',
    ]);
    expect(screen.getByLabelText('搜索流水')).toHaveValue('未命中');
  });

  it('切换业务范围后未成功加载即离开，不能把旧范围的查询存到新范围', async () => {
    const query = vi.fn<PageQuery<Row>>().mockResolvedValue(page('正常结果'));
    const body = (scope?: string, enabled = true) => (
      <ListHistoryProvider>
        {scope && (
          <List query={query} scope={scope} enabled={enabled} remember />
        )}
      </ListHistoryProvider>
    );
    const view = render(body('A'));
    await screen.findByText('正常结果');
    submit('甲部门');
    await screen.findByText('甲部门');
    view.rerender(body('B', false));
    view.rerender(body());
    view.rerender(body('B'));
    await screen.findByText('正常结果');
    expect(screen.getByLabelText('搜索流水')).toHaveValue('');
    expect(query.mock.lastCall?.[0].keyword).toBeUndefined();
    view.rerender(body());
    view.rerender(body('A'));
    await screen.findByText('正常结果');
    expect(screen.getByLabelText('搜索流水')).toHaveValue('甲部门');
  });

  it('返回列表等候取数时已聚焦搜索框，旧行定位不再抢走焦点', async () => {
    const query = vi.fn<PageQuery<Row>>().mockResolvedValue(page('选中行'));
    const body = (show: boolean) => (
      <ListHistoryProvider>
        {show && <List query={query} remember />}
      </ListHistoryProvider>
    );
    const view = render(body(true));
    fireEvent.click(await screen.findByText('选中行'));
    view.rerender(body(false));
    view.rerender(body(true));
    const input = screen.getByLabelText('搜索流水');
    act(() => input.focus());
    const cell = await screen.findByText('选中行');
    const row = cell.closest('tr');
    if (!row) throw new Error('未找到历史行');
    const rect = vi
      .spyOn(row, 'getClientRects')
      .mockReturnValue(Object.assign([new DOMRect()], { item: () => null }));
    try {
      await act(
        () => new Promise<void>((done) => requestAnimationFrame(() => done())),
      );
      expect(input).toHaveFocus();
    } finally {
      rect.mockRestore();
    }
  });

  it('返回历史项恢复搜索排序和页码并重新取数，独立打开、切换身份和清空均不带回旧值', async () => {
    let rev = 0;
    const query = vi.fn(async ({ skipCount }: GridQuery) =>
      page(`批次${rev}-${skipCount}`, 32),
    );
    const state = window.history.state;
    const body = (show: boolean, session = 'same') => (
      <ListHistoryProvider key={session}>
        {show && <List query={query} remember />}
      </ListHistoryProvider>
    );
    window.history.replaceState({ key: 'source' }, '');
    const view = render(body(true));
    try {
      await screen.findByText('批次0-0');
      submit('会员小林');
      await waitFor(() =>
        expect(query.mock.lastCall?.[0].keyword).toBe('会员小林'),
      );
      fireEvent.click(screen.getByRole('columnheader', { name: /金额/ }));
      await waitFor(() =>
        expect(query.mock.lastCall?.[0].sort).toEqual([
          { field: 'amount', direction: 'asc' },
        ]),
      );
      fireEvent.click(screen.getByText('3'));
      await waitFor(() => expect(query.mock.lastCall?.[0].skipCount).toBe(20));
      await screen.findByText('批次0-20');
      const prior = query.mock.lastCall?.[0];
      view.rerender(body(false));
      expect(JSON.stringify(window.history.state)).not.toContain('会员小林');
      rev++;
      window.history.replaceState({ key: 'fresh' }, '');
      view.rerender(body(true));
      expect(screen.getByLabelText('搜索流水')).toHaveValue('');
      await screen.findByText('批次1-0');
      view.rerender(body(false));
      window.history.replaceState({ key: 'source' }, '');
      view.rerender(body(true));
      expect(screen.queryByText('批次0-20')).toBeNull();
      await screen.findByText('批次1-20');
      expect(query.mock.lastCall?.[0]).toEqual(prior);
      expect(screen.getByLabelText('搜索流水')).toHaveValue('会员小林');
      fireEvent.click(screen.getByText('清空筛选'));
      await waitFor(() =>
        expect(query.mock.lastCall?.[0].keyword).toBeUndefined(),
      );
      await screen.findByText('批次1-0');
      submit('敏感条件');
      await waitFor(() =>
        expect(query.mock.lastCall?.[0].keyword).toBe('敏感条件'),
      );
      view.rerender(body(true, 'other'));
      expect(screen.getByLabelText('搜索流水')).toHaveValue('');
      await screen.findByText('批次1-0');
      expect(query.mock.lastCall?.[0].keyword).toBeUndefined();
    } finally {
      view.unmount();
      window.history.replaceState(state, '');
    }
  });

  it('末页最后一条记录删除后回退到有效页，仍能返回首页', async () => {
    let total = 21;
    const query = vi.fn(async ({ skipCount }: GridQuery) =>
      skipCount >= total
        ? { items: [], totalCount: total }
        : page(`起点${skipCount}`, total),
    );
    render(<List query={query} />);
    await screen.findByText('起点0');
    fireEvent.click(screen.getByText('3'));
    await screen.findByText('起点20');
    total = 20;
    fireEvent.click(screen.getByText('重新读取'));
    await screen.findByText('起点10');
    expect(query.mock.calls.map(([q]) => q.skipCount)).toEqual([0, 20, 20, 10]);
    fireEvent.click(screen.getByText('1'));
    await screen.findByText('起点0');
    expect(query.mock.calls.length).toBe(5);
  });
  it('更换条件后第一页仅一条时收起分页，清空后恢复分页', async () => {
    const query = vi.fn(async (input: GridQuery) =>
      input.keyword ? page('仅一条') : page(`流水${input.skipCount}`, 15),
    );
    render(<List query={query} />);
    await screen.findByText('流水0');
    expect(screen.getByTitle('2')).toBeInTheDocument();
    fireEvent.click(screen.getByText('2'));
    await screen.findByText('流水10');
    submit('筛掉重复');
    await screen.findByText('仅一条');
    expect(query.mock.lastCall?.[0]).toMatchObject({
      skipCount: 0,
      keyword: '筛掉重复',
    });
    expect(screen.queryByTitle('2')).toBeNull();
    fireEvent.click(screen.getByText('清空筛选'));
    await screen.findByText('流水0');
    expect(screen.getByTitle('2')).toBeInTheDocument();
  });
  it('不完整金额范围保留草稿，完整区间与同列 OR 精确传输，撤销不改已生效条件', async () => {
    const query = vi.fn(async (input: GridQuery) =>
      page(input.filters.length ? '已过滤' : '全部流水'),
    );
    render(<List query={query} />);
    await screen.findByText('全部流水');
    expect(screen.queryByLabelText('金额匹配方式')).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: /^筛\s*选$/ }));
    await screen.findByText('应用筛选');
    await choose('金额匹配方式', '介于');
    const field = (name: string, value: string) =>
      fireEvent.change(screen.getByRole('textbox', { name }), {
        target: { value },
      });
    field('金额', '0');
    fireEvent.click(screen.getByText('应用筛选'));
    expect(
      await screen.findByText('请填写「金额」的完整范围。'),
    ).toBeInTheDocument();
    expect(query).toHaveBeenCalledOnce();
    const amount = '9007199254740993.000000000000000001';
    field('金额上限', amount);
    fireEvent.click(screen.getByLabelText('添加金额条件'));
    await choose('金额条件关系', '或者');
    field('金额第二条件', '-0.01');
    fireEvent.click(screen.getByText('应用筛选'));
    await screen.findByText('已过滤');
    expect(query.mock.lastCall?.[0]?.filters).toEqual([
      {
        field: 'amount',
        join: 'or',
        conditions: [
          { op: 'between', value: '0', valueTo: amount },
          { op: 'eq', value: '-0.01' },
        ],
      },
    ]);
    fireEvent.click(screen.getByText('筛选（1）'));
    field('金额上限', '100');
    fireEvent.click(screen.getByRole('button', { name: /^取\s*消$/ }));
    expect(screen.getByText('筛选（1）')).toBeInTheDocument();
    expect(query).toHaveBeenCalledTimes(2);
    expect(screen.getByText('已加载')).toBeInTheDocument();
    fireEvent.click(screen.getByText('筛选（1）'));
    expect(screen.getByLabelText('金额上限')).toHaveValue(amount);
    field('金额上限', '100');
    fireEvent.click(screen.getByText('应用筛选'));
    await waitFor(() => expect(query).toHaveBeenCalledTimes(3));
    expect(query.mock.lastCall?.[0].filters[0].conditions).toEqual([
      { op: 'between', value: '0', valueTo: '100' },
      { op: 'eq', value: '-0.01' },
    ]);
  });
});
it('已加载的旧范围行在切换后立即不可操作，不等新范围返回', async () => {
  const pending = Promise.withResolvers<ReturnType<typeof page>>();
  const query = vi
    .fn<PageQuery<Row>>()
    .mockResolvedValueOnce(page('旧范围可操作行'))
    .mockReturnValueOnce(pending.promise);
  const view = render(<List query={query} scope="A" />);
  await screen.findByText('旧范围可操作行');
  view.rerender(<List query={query} scope="B" />);
  expect(screen.queryByText('旧范围可操作行')).toBeNull();
  await waitFor(() => expect(query).toHaveBeenCalledTimes(2));
  expect(screen.queryByText('旧范围可操作行')).toBeNull();
  await act(async () => pending.resolve(page('新范围可操作行')));
  await screen.findByText('新范围可操作行');
  view.rerender(<List query={query} scope="B" enabled={false} />);
  expect(screen.queryByText('新范围可操作行')).toBeNull();
});

it('未选中资源不查询，收起后取消请求，恢复时只显示新资源', async () => {
  let release = () => {};
  const old = vi.fn<PageQuery<Row>>().mockImplementationOnce(
    () =>
      new Promise((resolve) => {
        release = () => resolve(page('旧结果'));
      }),
  );
  const next = vi.fn<PageQuery<Row>>().mockResolvedValue(page('新结果'));
  const view = render(<List query={old} enabled={false} />);
  expect(old).not.toHaveBeenCalled();
  view.rerender(<List query={old} />);
  await waitFor(() => expect(old).toHaveBeenCalledOnce());
  view.rerender(<List query={old} enabled={false} />);
  expect(old.mock.calls[0][1].aborted).toBe(true);
  view.rerender(<List query={next} />);
  await screen.findByText('新结果');
  await act(async () => release());
  expect(screen.queryByText('旧结果')).toBeNull();
  expect(screen.getByText('新结果')).toBeInTheDocument();
});
it('短明细隐藏搜索，长明细只按关键词检索', () => {
  function Short({ count }: { count: number }) {
    const data = Array.from({ length: count }, (_, id) => ({ id }));
    const { searchBox } = useLocalRows(data, {
      name: '备注',
      keywordFields: ['id'],
    });
    return <>{searchBox}</>;
  }
  const view = render(<Short count={10} />);
  expect(screen.queryByLabelText('搜索备注')).toBeNull();
  view.rerender(<Short count={11} />);
  expect(screen.getByLabelText('搜索备注')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: /^筛\s*选/ })).toBeNull();
});

it.each(['翻页', '排序'])(
  '%s立即中止上次刷新，防抖期间的迟到结果不能重新允许导出',
  async (action) => {
    const old = Promise.withResolvers<ReturnType<typeof page>>();
    const current = Promise.withResolvers<ReturnType<typeof page>>();
    const query = vi
      .fn<PageQuery<Row>>()
      .mockResolvedValueOnce(page('初始', 21))
      .mockReturnValueOnce(old.promise)
      .mockReturnValueOnce(current.promise);
    render(<List query={query} />);
    await screen.findByText('初始');
    fireEvent.click(screen.getByText('重新读取'));
    await waitFor(() => expect(query).toHaveBeenCalledTimes(2));
    const pending = query.mock.calls[1][1];
    fireEvent.click(
      action === '翻页'
        ? screen.getByText('2')
        : screen.getByRole('columnheader', { name: /金额/ }),
    );
    await act(async () => old.resolve(page('过期', 21)));
    expect(screen.getByText('不可导出')).toBeInTheDocument();
    expect(pending.aborted).toBe(true);
    await waitFor(() => expect(query).toHaveBeenCalledTimes(3));
    expect(screen.queryByText('过期')).toBeNull();
    await act(async () => current.resolve(page('当前', 21)));
    await screen.findByText('当前');
    expect(screen.getByText('已加载')).toBeInTheDocument();
  },
);

it('读取失败时不展示上一页数据，也不能导出，原生刷新成功后恢复', async () => {
  const query = vi
    .fn<PageQuery<Row>>()
    .mockResolvedValueOnce(page('旧行'))
    .mockRejectedValueOnce(new Error('服务内部信息'))
    .mockResolvedValueOnce(page('最新行'));
  render(<List query={query} />);
  await screen.findByText('旧行');
  submit('新条件');
  await screen.findByText('加载失败，请重试。');
  expect(screen.queryByText('旧行')).toBeNull();
  expect(screen.queryByText('服务内部信息')).toBeNull();
  expect(screen.getByText('不可导出')).toBeInTheDocument();
  fireEvent.click(screen.getByRole('button', { name: /重\s*试/ }));
  await screen.findByText('最新行');
  expect(screen.getByText('新条件')).toBeInTheDocument();
  expect(query.mock.calls[1][0]).toEqual(query.mock.calls[2][0]);
});

it('切换明细记录后，上一条记录的检索条件不隐藏新行', () => {
  function Lines({ id }: { id: string }) {
    const data = Array.from({ length: 12 }, (_, i) => ({ name: `${id}-${i}` }));
    const { searchBox, dataSource } = useLocalRows(data, {
      name: '分录',
      keywordFields: ['name'],
      recordId: id,
    });
    return (
      <>
        {searchBox}
        <output>{dataSource.length} 条分录</output>
      </>
    );
  }
  const view = render(<Lines id="A" />);
  const input = screen.getByLabelText('搜索分录');
  fireEvent.change(input, { target: { value: 'A-11' } });
  fireEvent.keyDown(input, { key: 'Enter', keyCode: 13 });
  expect(screen.getByText('1 条分录')).toBeInTheDocument();
  view.rerender(<Lines id="B" />);
  expect(screen.getByText('12 条分录')).toBeInTheDocument();
  expect(screen.getByLabelText('搜索分录')).toHaveValue('');
});
