import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import type React from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

let mockAccess = { canViewServerMonitor: true };

vi.mock('@umijs/max', () => ({
  useAccess: () => mockAccess,
}));

vi.mock('@/abp/proModules', () => ({
  getServerMonitor: vi.fn(),
}));

vi.mock('@ant-design/pro-components', () => ({
  PageContainer: ({ children }: any) => <div>{children}</div>,
}));

import { getServerMonitor } from '@/abp/proModules';

const baseInfo = {
  machineName: 'test-machine',
  osDescription: 'Linux 6.1',
  osArchitecture: 'X64',
  processArchitecture: 'X64',
  processorCount: 8,
  dotNetVersion: '9.0.0',
  processStartTimeUtc: '2026-09-21T00:00:00Z',
  uptimeSeconds: 3600,
  workingSetBytes: 1024 ** 3,
  privateMemoryBytes: 1024 ** 3,
  gcHeapSizeBytes: 100,
  gcTotalMemoryLimitBytes: 2 * 1024 ** 3,
  isServerGc: true,
  gen0Collections: 1,
  gen1Collections: 1,
  gen2Collections: 1,
  threadCount: 20,
  threadPoolAvailableWorkerThreads: 100,
  threadPoolMinWorkerThreads: 8,
  disks: [],
};

function renderPage(node: React.ReactElement) {
  return render(
    <ConfigProvider theme={{ token: { motion: false } }}>
      {node}
    </ConfigProvider>,
  );
}

function getCpuCard(): HTMLElement {
  const el = screen.getByText('进程 CPU').closest('.ant-card');
  expect(el).not.toBeNull();
  return el as HTMLElement;
}

describe('ServerMonitorPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mockAccess = { canViewServerMonitor: true };
    vi.mocked(getServerMonitor).mockResolvedValue({
      ...baseInfo,
      processCpuUsagePercent: 12.5,
    } as never);
  });

  it('CPU 采样成功时显示数值与进度条，无警告', async () => {
    vi.mocked(getServerMonitor).mockResolvedValue({
      ...baseInfo,
      processCpuUsagePercent: 42.7,
    } as never);
    const { default: Page } = await import('./index');
    renderPage(<Page />);

    await waitFor(() => {
      expect(getCpuCard().textContent).toContain('42.7');
    });
    expect(getCpuCard().querySelectorAll('.ant-progress')).toHaveLength(1);
    expect(screen.queryByText(/CPU 采样失败/)).toBeNull();
  });

  it('首次加载失败只显示错误和重试，不留下空白采样卡片', async () => {
    vi.mocked(getServerMonitor).mockRejectedValueOnce(new Error('offline'));
    const { default: Page } = await import('./index');
    renderPage(<Page />);
    await screen.findByText('加载服务器信息失败');
    expect(screen.queryByText('进程 CPU')).toBeNull();
    fireEvent.click(await screen.findByRole('button', { name: '重试采样' }));
    await screen.findByText('test-machine');
    expect(screen.queryByText('加载服务器信息失败')).toBeNull();
    expect(getServerMonitor).toHaveBeenCalledTimes(2);
  });

  it('采样失败标记上一次成功结果，重试成功后更新数据并移除告警', async () => {
    const { default: Page } = await import('./index');
    renderPage(<Page />);
    await screen.findByText('test-machine');
    vi.mocked(getServerMonitor).mockRejectedValueOnce(new Error('offline'));
    fireEvent.click(await screen.findByRole('button', { name: '重新采样' }));
    expect(getServerMonitor).toHaveBeenCalledTimes(2);
    await screen.findByText('采样失败，当前显示上次成功的数据');
    expect(screen.getByText('test-machine')).toBeVisible();
    fireEvent.click(await screen.findByRole('button', { name: '重试采样' }));
    await screen.findByRole('button', { name: '重新采样' });
    expect(screen.queryByText(/当前显示上次成功的数据/)).toBeNull();
    expect(getServerMonitor).toHaveBeenCalledTimes(3);
  });

  it('CPU 采样失败（null）时显示警告且不渲染进度条，不误导为 0%', async () => {
    vi.mocked(getServerMonitor).mockResolvedValue({
      ...baseInfo,
      processCpuUsagePercent: null,
    } as never);
    const { default: Page } = await import('./index');
    renderPage(<Page />);

    expect(await screen.findByText(/CPU 采样失败/)).toBeInTheDocument();

    const cpuCard = getCpuCard();
    expect(cpuCard.textContent).toContain('-');
    expect(cpuCard.textContent).not.toContain('0.0');
    expect(cpuCard.querySelectorAll('.ant-progress')).toHaveLength(0);
  });

  it('无权限时显示无权限提示，不发起请求', async () => {
    mockAccess = { canViewServerMonitor: false };
    const { default: Page } = await import('./index');
    renderPage(<Page />);

    expect(await screen.findByText('无权限查看服务监控。')).toBeInTheDocument();
    expect(getServerMonitor).not.toHaveBeenCalled();
  });
});
