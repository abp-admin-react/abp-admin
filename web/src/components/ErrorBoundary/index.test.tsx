import { fireEvent, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import ErrorBoundary from './index';

vi.mock('@umijs/max', () => ({
  getIntl: () => ({ formatMessage: ({ id }: { id: string }) => id }),
}));

function Page({ error }: { error?: Error }): React.ReactNode {
  if (error) throw error;
  return <p>订单列表</p>;
}

describe('页面异常回退', () => {
  beforeEach(() => {
    vi.spyOn(console, 'error').mockImplementation(() => {});
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true);
  });
  afterEach(() => vi.restoreAllMocks());

  it.each([
    new Error('Loading chunk 56 failed'),
    new Error('Failed to load CSS chunk main'),
    new Error('Failed to fetch dynamically imported module'),
    Object.assign(new Error('missing'), { name: 'ChunkLoadError' }),
  ])('分包失败可重试并恢复内容 $message', (error) => {
    const view = render(
      <ErrorBoundary>
        <Page error={error} />
      </ErrorBoundary>,
    );
    expect(
      screen.getByText('app.error.chunk.description.online'),
    ).toBeInTheDocument();
    view.rerender(
      <ErrorBoundary>
        <Page />
      </ErrorBoundary>,
    );
    fireEvent.click(screen.getByRole('button', { name: 'app.error.retry' }));
    expect(screen.getByText('订单列表')).toBeInTheDocument();
    expect(screen.queryByText('app.error.chunk.title')).toBeNull();
  });

  it('普通渲染异常不展示内部消息或分包重试按钮', () => {
    render(
      <ErrorBoundary>
        <Page error={new Error('internal error')} />
      </ErrorBoundary>,
    );
    expect(screen.getByText('app.error.render.title')).toBeInTheDocument();
    expect(
      screen.getByRole('link', { name: 'app.error.home' }),
    ).toHaveAttribute('href', '/');
    expect(
      screen.getByRole('button', { name: 'app.error.reload' }),
    ).toBeInTheDocument();
    expect(screen.queryByText('internal error')).toBeNull();
    expect(screen.queryByText('app.error.retry')).toBeNull();
  });

  it('断网时更新分包失败提示', () => {
    render(
      <ErrorBoundary>
        <Page error={new Error('loading chunk 1')} />
      </ErrorBoundary>,
    );
    fireEvent(window, new Event('offline'));
    expect(
      screen.getByText('app.error.chunk.description.offline'),
    ).toBeInTheDocument();
    expect(screen.queryByText('app.error.chunk.description.online')).toBeNull();
  });
});
