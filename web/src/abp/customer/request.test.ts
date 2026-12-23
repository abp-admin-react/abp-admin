// @vitest-environment node
import { describe, expect, it, vi } from 'vitest';
import { isCustomerError } from './errors';
import {
  type CustomerAuthAdapter,
  type CustomerTransport,
  type CustomerTransportResult,
  createCustomerRequest,
} from './request';
import { localMessages } from './testMessages';

const unauthorized = {
  status: 401,
  body: {
    error: {
      code: 'Client:AuthenticationRequired',
      message: '请先登录后再试。',
      data: { correlationId: 'c' },
    },
  },
  headers: {},
};

function client(
  transport: CustomerTransport,
  overrides: Partial<CustomerAuthAdapter> = {},
) {
  const notify = { global: vi.fn(), form: vi.fn(), page: vi.fn() };
  const request = createCustomerRequest({
    transport,
    auth: {
      getSnapshot: () => ({ sessionGeneration: 1 }),
      applyHeaders: () => {},
      recoverFromUnauthorized: async () => true,
      ...overrides,
    },
    messages: localMessages,
    notify,
  });
  return { request, notify };
}

describe('createCustomerRequest', () => {
  it('保留重复参数、等号和加号，过滤空值但保留零和 false', async () => {
    const transport = vi
      .fn<CustomerTransport>()
      .mockResolvedValue({ status: 200, body: 'ok' });
    const { request } = client(transport);
    await request('/api/client/list?tag=a', {
      params: {
        tag: 'b',
        token: 'a+b==',
        blank: '',
        q: 'a b',
        skip: 0,
        active: false,
        nil: null,
        missing: undefined,
      },
    });
    expect(transport.mock.calls[0][0].url).toBe(
      '/api/client/list?tag=a&tag=b&token=a%2Bb%3D%3D&q=a+b&skip=0&active=false',
    );
  });

  it('同一请求参数用于不同会话时不复用旧身份', async () => {
    const transport = vi
      .fn<CustomerTransport>()
      .mockResolvedValue({ status: 204 });
    let sessionGeneration = 1;
    const { request } = client(transport, {
      getSnapshot: () => ({ sessionGeneration }),
      applyHeaders: (headers, snapshot) => {
        headers.Session = String(snapshot.sessionGeneration);
      },
    });
    const headers = Object.freeze({ Language: 'zh' });
    await request('/api/client/list', { headers });
    sessionGeneration++;
    await request('/api/client/list', { headers });
    expect(transport.mock.calls.map(([input]) => input.headers)).toEqual([
      { Language: 'zh', Session: '1' },
      { Language: 'zh', Session: '2' },
    ]);
  });

  it.each([
    { body: null },
    { body: 0 },
    { body: false },
    { body: '' },
    { body: ['list'] },
    { body: { code: 'ok', message: 'ok', items: [] } },
  ])('成功响应 %j 不触发错误提示', async ({ body }) => {
    const { request, notify } = client(async () => ({ status: 200, body }));
    expect(await request('/api/client/result')).toEqual(body);
    expect(notify.global).not.toHaveBeenCalled();
  });

  it.each(['global', 'form', 'page', 'none'] as const)(
    '展示模式 %s 只通知指定位置',
    async (display) => {
      const { request, notify } = client(async () => ({ status: 404 }));
      await expect(
        request('/api/client/item', { display }),
      ).rejects.toMatchObject({ kind: 'notFound' });
      for (const [name, handler] of Object.entries(notify)) {
        expect(handler).toHaveBeenCalledTimes(display === name ? 1 : 0);
      }
    },
  );

  it('同会话 5 个并发 401 只恢复一次', async () => {
    let generation = 1;
    const started = Promise.withResolvers<void>();
    const release = Promise.withResolvers<void>();
    const recoverFromUnauthorized = vi.fn(async () => {
      started.resolve();
      await release.promise;
      generation += 1;
      return true;
    });
    const auth = {
      getSnapshot: () => ({ sessionGeneration: generation }),
      recoverFromUnauthorized,
    };
    const { request } = client(async () => unauthorized, auth);

    const pending = Promise.allSettled([
      request('/api/client/a'),
      request('/api/client/b'),
      request('/api/client/c'),
      request('/api/client/d'),
      request('/api/client/e'),
    ]);
    await started.promise;
    release.resolve();
    const results = await pending;
    expect(recoverFromUnauthorized).toHaveBeenCalledExactlyOnceWith({
      sessionGeneration: 1,
    });
    expect(generation).toBe(2);
    expect(results.every((item) => item.status === 'rejected')).toBe(true);
    for (const item of results) {
      if (item.status === 'rejected') {
        expect(isCustomerError(item.reason)).toBe(true);
      }
    }
  });

  it('迟到的旧会话 401 不会清除新会话', async () => {
    let generation = 1;
    const recoverFromUnauthorized = vi.fn(async () => true);
    const auth = {
      getSnapshot: () => ({ sessionGeneration: generation }),
      recoverFromUnauthorized,
    };
    const { request } = client(async () => {
      generation = 2;
      return unauthorized;
    }, auth);

    await expect(request('/api/client/late')).rejects.toMatchObject({
      kind: 'authentication',
    });
    expect(recoverFromUnauthorized).not.toHaveBeenCalled();
    expect(generation).toBe(2);
  });

  it('403 不触发恢复', async () => {
    const recoverFromUnauthorized = vi.fn(async () => true);
    const { request } = client(
      async () => ({
        status: 403,
        body: {
          error: {
            code: 'Client:Forbidden',
            message: '没有权限执行此操作。',
            data: { correlationId: 'c' },
          },
        },
        headers: {},
      }),
      { recoverFromUnauthorized },
    );
    await expect(request('/api/client/x')).rejects.toMatchObject({
      kind: 'forbidden',
    });
    expect(recoverFromUnauthorized).not.toHaveBeenCalled();
  });

  it('HTTP 200 任务认证失败不恢复会话', async () => {
    const recoverFromUnauthorized = vi.fn(async () => true);
    const { request } = client(
      async () => ({
        status: 200,
        body: {
          code: 'Client:AuthenticationRequired',
          message: '请先登录后再试。',
          correlationId: 'task',
          data: { correlationId: 'task' },
        },
        headers: {},
      }),
      { recoverFromUnauthorized },
    );
    await expect(request('/api/client/task')).rejects.toMatchObject({
      kind: 'authentication',
      httpStatus: 200,
    });
    expect(recoverFromUnauthorized).not.toHaveBeenCalled();
  });

  it('skipErrorHandler 仍归一化且不展示', async () => {
    const { request, notify } = client(async () => ({
      status: 404,
      body: '<html>not found</html>',
      headers: {},
    }));
    await expect(
      request('/api/client/missing', { skipErrorHandler: true }),
    ).rejects.toMatchObject({
      kind: 'notFound',
      message: 'local-notFound',
    });
    expect(notify.global).not.toHaveBeenCalled();
    expect(notify.form).not.toHaveBeenCalled();
    expect(notify.page).not.toHaveBeenCalled();
  });

  it('写超时结果未知且不重试', async () => {
    let calls = 0;
    const { request } = client(async () => {
      calls += 1;
      return { timeout: true } satisfies CustomerTransportResult;
    });
    await expect(
      request('/api/client/write', { method: 'POST', data: { name: 'x' } }),
    ).rejects.toMatchObject({
      kind: 'outcomeUnknown',
      message: 'local-outcomeUnknown',
    });
    expect(calls).toBe(1);
  });

  it('Abort 静默展示但仍以 cancelled reject', async () => {
    const { request, notify } = client(async () => ({ aborted: true }));
    await expect(request('/api/client/abort')).rejects.toMatchObject({
      kind: 'cancelled',
    });
    expect(notify.global).not.toHaveBeenCalled();
  });

  it('会话恢复失败时调用方仍收到原请求的认证错误', async () => {
    const recover = vi.fn().mockRejectedValue(new Error('adapter detail'));
    const { request } = client(async () => ({ status: 401, headers: {} }), {
      recoverFromUnauthorized: recover,
    });
    await expect(request('/api/client/protected')).rejects.toMatchObject({
      kind: 'authentication',
    });
    expect(recover).toHaveBeenCalledTimes(1);
  });

  it('有 fieldErrors 时走 form 展示', async () => {
    const { request, notify } = client(async () => ({
      status: 400,
      body: {
        error: {
          code: 'Client:ValidationFailed',
          message: '输入校验未通过。',
          data: { correlationId: 'c' },
          validationErrors: [{ message: '名称不能为空', members: ['name'] }],
        },
      },
      headers: {},
    }));
    await expect(
      request('/api/client/form', { method: 'POST' }),
    ).rejects.toMatchObject({
      kind: 'validation',
    });
    expect(notify.form).toHaveBeenCalledTimes(1);
    expect(notify.global).not.toHaveBeenCalled();
  });
});
