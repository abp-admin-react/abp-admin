import { postGridQuery } from '@/abp/gridQuery';

vi.mock('@/abp/gridQuery', () => ({ postGridQuery: vi.fn() }));

import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import {
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App as AntdApp } from 'antd';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as service from '@/abp/dataDictionary';

const allAccess = {
  canViewDataDictionary: true,
  canCreateDataDictionary: true,
  canUpdateDataDictionary: true,
  canDeleteDataDictionary: true,
};
let mockAccess: Partial<typeof allAccess> = allAccess;

vi.mock('@/abp/dataDictionary', async () => {
  const actual = await vi.importActual<typeof import('@/abp/dataDictionary')>(
    '@/abp/dataDictionary',
  );
  return {
    ...actual,
    getDataDictionaryByCode: vi.fn(),
    createDataDictionary: vi.fn(),
    deleteDataDictionary: vi.fn(),
    saveDataDictionaryItems: vi.fn(),
  };
});

vi.mock('@umijs/max', () => ({
  useAccess: () => mockAccess,
  useModel: () => ({
    initialState: {
      dataDictionaryTagTypes: [
        'success',
        'processing',
        'error',
        'warning',
        'default',
        'blue',
      ],
    },
  }),
}));

const genderDict = {
  id: 'dict-1',
  code: 'Gender',
  displayText: '性别',
  isStatic: true,
  items: [
    { code: 'Unknown', displayText: '未知' },
    { code: 'Male', displayText: '男' },
  ],
};

const customDict = {
  id: 'dict-2',
  code: 'CustomerLevel',
  displayText: '客户等级',
  isStatic: false,
  items: [{ code: 'VIP', displayText: '贵宾' }],
};

const renderPage = async () => {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  const { default: Page } = await import('./index');
  return render(
    <QueryClientProvider client={queryClient}>
      <AntdApp>
        <Page />
      </AntdApp>
    </QueryClientProvider>,
  );
};

describe('DataDictionaryPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mockAccess = allAccess;
    vi.mocked(postGridQuery).mockResolvedValue({
      items: [genderDict, customDict],
      totalCount: 2,
    } as never);
    vi.mocked(service.getDataDictionaryByCode).mockImplementation(
      (code: string) =>
        Promise.resolve(
          code === 'Gender'
            ? {
                code: 'Gender',
                displayText: '性别',
                isStatic: true,
                items: [
                  {
                    code: 'Unknown',
                    displayText: '未知',
                    isStatic: true,
                    order: 0,
                  },
                  {
                    code: 'Male',
                    displayText: '男',
                    isStatic: true,
                    tagType: 'blue',
                    order: 1,
                  },
                ],
              }
            : {
                code: 'CustomerLevel',
                displayText: '客户等级',
                isStatic: false,
                items: [{ code: 'VIP', displayText: '贵宾', order: 0 }],
              },
        ) as never,
    );
    vi.mocked(service.saveDataDictionaryItems).mockImplementation(
      async (code, { displayText, description, items }) => ({
        code,
        displayText,
        description: description ?? null,
        isStatic: code === 'Gender',
        items: items.map((item, order) => ({
          ...item,
          description: item.description ?? null,
          tagType: item.tagType ?? null,
          isStatic: code === 'Gender',
          order,
        })),
      }),
    );
  });

  it('挂载即请求字典列表', async () => {
    await renderPage();

    await waitFor(() => {
      expect(postGridQuery).toHaveBeenCalledWith(
        expect.stringContaining('/query'),
        expect.objectContaining({ skipCount: 0, maxResultCount: 20 }),
        expect.any(AbortSignal),
      );
    });
  });

  it('渲染规格要求的列（含静态标识）', async () => {
    await renderPage();

    const columns = await screen.findAllByRole('columnheader');
    const titles = columns.map((c) => c.textContent?.trim());
    expect(titles).toContain('编码');
    expect(titles).toContain('显示名');
    expect(titles).toContain('静态');
    expect(titles).toContain('操作');
  });

  it('工具栏有新建字典入口', async () => {
    await renderPage();

    expect(await screen.findByText('新建字典')).toBeInTheDocument();
  });

  it('选中字典后右侧加载其全部项（不分页）', async () => {
    await renderPage();

    fireEvent.click(await screen.findByRole('cell', { name: 'Gender' }));

    await waitFor(() => {
      expect(service.getDataDictionaryByCode).toHaveBeenCalledWith('Gender');
    });
    expect(await screen.findByRole('cell', { name: 'Unknown' })).toBeTruthy();
    expect(await screen.findByRole('cell', { name: 'Male' })).toBeTruthy();
  });

  it('在筛选结果中编辑只改变该项，保存仍含隐藏项的原顺序与展示元数据', async () => {
    await renderPage();
    fireEvent.click(await screen.findByRole('cell', { name: 'Gender' }));
    await screen.findByRole('cell', { name: 'Male' });
    const search = screen.getByLabelText('搜索字典项');
    fireEvent.change(search, { target: { value: 'Unknown' } });
    fireEvent.keyDown(search, { key: 'Enter', keyCode: 13 });
    expect(screen.queryByRole('cell', { name: 'Male' })).toBeNull();
    const row = screen.getByRole('cell', { name: 'Unknown' }).closest('tr');
    if (!row) throw new Error('未找到选中字典项');
    fireEvent.click(within(row).getByRole('button', { name: /编\s*辑/ }));
    const dialog = await screen.findByRole('dialog');
    fireEvent.change(within(dialog).getByLabelText('显示名'), {
      target: { value: '未设置' },
    });
    const form = dialog.querySelector('form');
    if (!form) throw new Error('缺少字典项表单');
    fireEvent.submit(form);
    await screen.findByRole('cell', { name: '未设置' });
    vi.mocked(service.saveDataDictionaryItems).mockResolvedValueOnce({
      code: 'Gender',
      displayText: '性别',
      description: null,
      isStatic: true,
      items: [
        {
          code: 'Unknown',
          displayText: '服务端确认值',
          order: 0,
          isStatic: true,
          description: null,
          tagType: null,
        },
        {
          code: 'Male',
          displayText: '男',
          order: 1,
          isStatic: true,
          description: null,
          tagType: 'blue',
        },
      ],
    });
    fireEvent.click(screen.getByText('保存全部字典项'));
    await waitFor(() =>
      expect(service.saveDataDictionaryItems).toHaveBeenCalledWith(
        'Gender',
        expect.objectContaining({
          items: [
            expect.objectContaining({ code: 'Unknown', displayText: '未设置' }),
            expect.objectContaining({
              code: 'Male',
              displayText: '男',
              tagType: 'blue',
            }),
          ],
        }),
      ),
    );
    await screen.findByText('已保存');
    expect(
      await screen.findByRole('cell', { name: '服务端确认值' }),
    ).toBeInTheDocument();
    expect(postGridQuery).toHaveBeenCalledOnce();
    expect(service.getDataDictionaryByCode).toHaveBeenCalledTimes(2);
  });

  it('点击其他字典的编辑不切换右侧草稿', async () => {
    await renderPage();
    fireEvent.click(await screen.findByRole('cell', { name: 'Gender' }));
    await screen.findByRole('cell', { name: 'Male' });
    const row = screen
      .getByRole('cell', { name: 'CustomerLevel' })
      .closest('tr');
    if (!row) throw new Error('未找到字典行');
    fireEvent.click(within(row).getByRole('button', { name: /编\s*辑/ }));
    expect(await screen.findByRole('dialog')).toHaveTextContent(
      'CustomerLevel',
    );
    expect(screen.getByRole('cell', { name: 'Male' })).toBeInTheDocument();
    expect(service.getDataDictionaryByCode).toHaveBeenCalledOnce();
  });

  it('保存是单端点原子提交：显示信息 + 完整 items + 展示元数据一次 PUT', async () => {
    await renderPage();

    fireEvent.click(await screen.findByRole('cell', { name: 'CustomerLevel' }));
    await screen.findByRole('cell', { name: 'VIP' });

    fireEvent.click(screen.getByText('保存全部字典项'));

    await waitFor(() => {
      expect(service.saveDataDictionaryItems).toHaveBeenCalledWith(
        'CustomerLevel',
        expect.objectContaining({
          displayText: '客户等级',
          items: [
            {
              code: 'VIP',
              displayText: '贵宾',
              description: undefined,
              tagType: undefined,
            },
          ],
        }),
      );
    });
  });

  it('保存失败时错误提示可见且不出现已保存', async () => {
    await renderPage();

    fireEvent.click(await screen.findByRole('cell', { name: 'CustomerLevel' }));
    await screen.findByRole('cell', { name: 'VIP' });

    vi.mocked(service.saveDataDictionaryItems).mockRejectedValueOnce(
      new Error('编码不能重复'),
    );

    fireEvent.click(screen.getByText('保存全部字典项'));

    expect(await screen.findByText('编码不能重复')).toBeTruthy();
    expect(screen.queryByText('已保存')).toBeNull();
  });

  it('静态字典显示只读提示', async () => {
    await renderPage();

    fireEvent.click(await screen.findByRole('cell', { name: 'Gender' }));
    await screen.findByRole('cell', { name: 'Male' });

    expect(screen.getByText(/这是静态字典/)).toBeTruthy();
  });

  it('只读权限可查看字典项但没有写入入口', async () => {
    mockAccess = { canViewDataDictionary: true };
    await renderPage();
    fireEvent.click(await screen.findByRole('cell', { name: 'CustomerLevel' }));
    expect(
      await screen.findByRole('cell', { name: 'VIP' }),
    ).toBeInTheDocument();
    expect(screen.queryByText('保存全部字典项')).toBeNull();
    expect(service.saveDataDictionaryItems).not.toHaveBeenCalled();
  });

  it('读不到当前数据时禁用整表保存并显示原因', async () => {
    vi.mocked(service.getDataDictionaryByCode).mockResolvedValueOnce(null);
    await renderPage();
    fireEvent.click(await screen.findByRole('cell', { name: 'CustomerLevel' }));
    expect(await screen.findByText('字典已不存在')).toBeInTheDocument();
    const save = screen.getByRole('button', { name: '保存全部字典项' });
    expect(save).toBeDisabled();
    fireEvent.click(save);
    expect(service.saveDataDictionaryItems).not.toHaveBeenCalled();
  });
});
