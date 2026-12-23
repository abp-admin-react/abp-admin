import { postGridQuery } from '@/abp/gridQuery';

vi.mock('@/abp/gridQuery', () => ({ postGridQuery: vi.fn() }));

import {
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App as AntdApp, ConfigProvider } from 'antd';
import type React from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as service from '@/abp/scheduledJobs';

let jobAccess: Record<string, boolean> = {};

vi.mock('@umijs/max', () => ({ useAccess: () => jobAccess }));

vi.mock('@/abp/scheduledJobs', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/abp/scheduledJobs')>();
  return {
    ...actual,
    getJobTypes: vi.fn(),
    createScheduledJob: vi.fn(),
    updateScheduledJob: vi.fn(),
    deleteScheduledJob: vi.fn(),
    setJobEnabled: vi.fn(),
    triggerJob: vi.fn(),
    previewCron: vi.fn(),
  };
});

const mockJobs = {
  items: [
    {
      id: 'job-1',
      name: 'audit-cleanup',
      displayName: 'audit-cleanup',
      description: '清理超过保留期限的审计日志',
      jobType: 'AbpAdmin.AuditLogCleanup',
      cronExpression: '0 0 3 * * ?',
      isEnabled: true,
      lastRunTime: '2026-08-20T03:00:00Z',
      lastRunSuccess: true,
      nextRunTime: '2026-08-21T03:00:00Z',
    },
  ],
  totalCount: 1,
};

function renderPage(node: React.ReactElement) {
  return render(
    <ConfigProvider theme={{ token: { motion: false } }}>
      <AntdApp>{node}</AntdApp>
    </ConfigProvider>,
  );
}

describe('ScheduledJobsPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    jobAccess = {
      canCreateScheduledJobs: true,
      canUpdateScheduledJobs: true,
      canDeleteScheduledJobs: true,
      canTriggerScheduledJobs: true,
    };
    vi.mocked(postGridQuery).mockResolvedValue(mockJobs as never);
    vi.mocked(service.getJobTypes).mockResolvedValue({
      items: [
        {
          jobType: 'AbpAdmin.AuditLogCleanup',
          displayName: '过期审计日志清理',
        },
      ],
    } as never);
  });

  it('挂载即请求作业列表', async () => {
    const { default: Page } = await import('./index');
    renderPage(<Page />);

    await screen.findByText('历史');
    expect(postGridQuery).toHaveBeenCalledWith(
      expect.stringContaining('/query'),
      expect.objectContaining({ skipCount: 0, maxResultCount: 20 }),
      expect.any(AbortSignal),
    );
  });

  it('渲染规格要求的列', async () => {
    const { default: Page } = await import('./index');
    renderPage(<Page />);

    const columns = await screen.findAllByRole('columnheader');
    const titles = columns.map((c) => c.textContent?.trim());
    expect(titles.slice(0, 6)).toEqual([
      '名称',
      '备注',
      '启用',
      '上次结果',
      '下次执行',
      '上次执行',
    ]);
    expect(titles).not.toContain('作业类型');
    expect(titles).not.toContain('cron 表达式');
    expect(titles).toContain('操作');
    expect(await screen.findByText('清理超过保留期限的审计日志')).toBeVisible();
  });

  it('内置作业优先显示本地化名称，历史保留原始类型和备注', async () => {
    const job = {
      ...mockJobs.items[0],
      name: 'AbpAdmin.AuditLogCleanup',
      displayName: '过期审计日志清理',
    };
    vi.mocked(postGridQuery).mockResolvedValueOnce({
      items: [job],
      totalCount: 1,
    });
    const { default: Page } = await import('./index');
    renderPage(<Page />);
    expect(await screen.findByText(job.displayName)).toHaveAttribute(
      'title',
      job.name,
    );
    expect(
      screen.getByRole('switch', { name: '启用 过期审计日志清理' }),
    ).toBeVisible();
    fireEvent.click(screen.getByText('历史'));
    const drawer = await screen.findByRole('dialog');
    fireEvent.click(within(drawer).getByText('调度配置'));
    expect(drawer).toHaveTextContent(job.jobType);
    expect(drawer).toHaveTextContent(job.description);
  });

  it('空备注显示占位符，不把作业参数、执行结果或类型误当成说明', async () => {
    vi.mocked(postGridQuery).mockResolvedValueOnce({
      items: [{ ...mockJobs.items[0], description: '  ', payload: 'private' }],
      totalCount: 1,
    });
    const { default: Page } = await import('./index');
    renderPage(<Page />);
    const row = (await screen.findByText('audit-cleanup')).closest('tr');
    if (!row) throw new Error('缺少任务行');
    expect(within(row).getAllByRole('cell')[1]).toHaveTextContent('—');
    expect(row).not.toHaveTextContent('private');
  });

  it('工具栏有新建作业入口', async () => {
    const { default: Page } = await import('./index');
    renderPage(<Page />);

    expect(await screen.findByText('新建作业')).toBeInTheDocument();
  });

  it('表单加载作业类型下拉数据', async () => {
    const { default: Page } = await import('./index');
    renderPage(<Page />);

    await screen.findByText('历史');
    fireEvent.click(screen.getByRole('button', { name: '新建作业' }));
    const dialog = await screen.findByRole('dialog', { name: '新建定时作业' });
    await waitFor(() =>
      expect(
        within(dialog).getByRole('textbox', { name: '备注' }),
      ).toBeVisible(),
    );
    expect(within(dialog).getByText('cron 表达式')).toBeInTheDocument();
    fireEvent.mouseDown(
      within(dialog).getByRole('combobox', { name: '作业类型' }),
    );
    expect(await screen.findByText('过期审计日志清理')).toBeInTheDocument();
    expect(service.getJobTypes).toHaveBeenCalledTimes(1);
  });

  it('作业类型加载失败时给出错误提示（页面级单条，非每行表单一条）', async () => {
    vi.mocked(service.getJobTypes).mockRejectedValueOnce(new Error('boom'));
    const { default: Page } = await import('./index');
    renderPage(<Page />);

    expect(
      await screen.findByText('加载作业类型失败，请刷新页面重试'),
    ).toBeInTheDocument();
  });

  it('只读操作员可看列表和执行历史，不能修改、启停或触发任务', async () => {
    jobAccess = {};
    const { default: Page } = await import('./index');
    renderPage(<Page />);
    await screen.findByText('历史');
    expect(screen.getByRole('switch')).toBeDisabled();
    expect(screen.getByText('清理超过保留期限的审计日志')).toBeVisible();
    expect(screen.getByText('历史')).toBeInTheDocument();
    for (const label of ['新建作业', '编辑', '删除', '立即触发']) {
      expect(screen.queryByText(label)).not.toBeInTheDocument();
    }
    fireEvent.click(screen.getByRole('switch'));
    expect(service.setJobEnabled).not.toHaveBeenCalled();
    expect(service.getJobTypes).not.toHaveBeenCalled();
  });

  it('仅触发授权保留立即触发，不能连带编辑或新建', async () => {
    jobAccess = { canTriggerScheduledJobs: true };
    const { default: Page } = await import('./index');
    renderPage(<Page />);
    await screen.findByText('历史');
    expect(screen.getByText('立即触发')).toBeInTheDocument();
    expect(screen.getByText('历史')).toBeInTheDocument();
    expect(screen.queryByText('编辑')).not.toBeInTheDocument();
    expect(screen.queryByText('新建作业')).not.toBeInTheDocument();
    expect(service.getJobTypes).not.toHaveBeenCalled();
  });

  it('停用任务保留历史与获准的编辑操作，不显示会被后端拒绝的立即触发', async () => {
    vi.mocked(postGridQuery).mockResolvedValueOnce({
      items: [{ ...mockJobs.items[0], isEnabled: false }],
      totalCount: 1,
    });
    const { default: Page } = await import('./index');
    renderPage(<Page />);
    await screen.findByText('历史');
    expect(screen.getByText('历史')).toBeInTheDocument();
    expect(screen.queryByText('编辑')).toBeNull();
    fireEvent.click(
      screen.getByRole('button', { name: '更多操作 audit-cleanup' }),
    );
    expect(await screen.findByText('编辑')).toBeInTheDocument();
    expect(screen.getByText('删除')).toBeInTheDocument();
    expect(screen.queryByText('立即触发')).not.toBeInTheDocument();
    expect(service.triggerJob).not.toHaveBeenCalled();
  });
});
