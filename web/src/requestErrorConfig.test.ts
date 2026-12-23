import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { getAccessToken, getAccessTokenSnapshot } from './abp/oidc';
import { getAbpHeaders } from './abp/tenant';
import {
  bindRequestFeedback,
  errorConfig,
  isNotFound,
  RequestSessionContextChangedError,
} from './requestErrorConfig';

const mockHistoryReplace = vi.hoisted(() => vi.fn());

const message = { error: vi.fn() };
const notification = { error: vi.fn() };

vi.mock('@umijs/max', () => ({
  getIntl: vi.fn(() => ({
    formatMessage: vi.fn(({ defaultMessage }) => defaultMessage),
  })),
  getLocale: vi.fn(() => 'zh-CN'),
  history: {
    replace: mockHistoryReplace,
  },
}));

vi.mock('./abp/oidc', () => ({
  getAccessToken: vi.fn(),
  getAccessTokenSnapshot: vi.fn(),
}));

vi.mock('./abp/tenant', () => ({
  getAbpHeaders: vi.fn(() => ({})),
}));

describe('requestErrorConfig', () => {
  const { errorThrower, errorHandler } = errorConfig.errorConfig;

  let unbind: () => void;
  beforeEach(() => {
    vi.clearAllMocks();
    unbind = bindRequestFeedback({ message, notification });
  });
  afterEach(() => unbind());

  describe('errorThrower', () => {
    it('should throw BizError with ABP error payload when success is false', () => {
      const response = {
        success: false,
        error: {
          code: 'AbpAdmin:01001',
          message: 'Bad Request',
          details: 'field invalid',
        },
      };

      expect.assertions(3);
      try {
        errorThrower(response);
      } catch (error: any) {
        expect(error.name).toBe('BizError');
        expect(error.message).toBe('Bad Request');
        expect(error.info).toEqual(response.error);
      }
    });

    it('should fall back to default message when error payload is missing', () => {
      expect(() => {
        errorThrower({ success: false });
      }).toThrow('Request failed');
    });

    it('should not throw error when success is true', () => {
      expect(() => {
        errorThrower({ success: true, data: { id: 1 } });
      }).not.toThrow();
    });
  });

  describe('errorHandler', () => {
    it('返回 HTML 的接口在诊断中只显示路径，忽略查询字符串中的其他路由', async () => {
      const inspect = errorConfig.responseInterceptors?.[0] as (
        response: unknown,
      ) => Promise<unknown>;
      const html = (url: string) => ({
        config: { url },
        headers: { 'content-type': 'text/html' },
        status: 200,
      });
      await expect(
        inspect(html('/api/download?token=example#fragment')),
      ).rejects.toThrow(
        /^接口返回了 HTML 页面，请核对后端路由：\/api\/download$/,
      );
      const page = html('/help?next=/api/download');
      await expect(inspect(page)).resolves.toBe(page);
    });
    it('should rethrow error when skipErrorHandler is true', () => {
      const error = new Error('Test error');

      expect(() => {
        errorHandler(error, { skipErrorHandler: true });
      }).toThrow('Test error');
    });

    it('交给表单处理已识别的账号错误，未处理的仍有全局提示', () => {
      const validationErrors = [
        { message: '邮箱已被占用', members: ['email'] },
      ];
      const onValidationErrors = vi.fn().mockReturnValueOnce(true);
      const error = Object.assign(new Error('Bad Request'), {
        response: {
          status: 400,
          data: {
            error: { code: 'Client:ValidationFailed', validationErrors },
          },
        },
      });

      errorHandler(error, { onValidationErrors });
      expect(onValidationErrors).toHaveBeenCalledWith(validationErrors);
      expect(notification.error).not.toHaveBeenCalled();

      errorHandler(error, { onValidationErrors });
      expect(notification.error).toHaveBeenCalledWith({
        title: 'HTTP 400',
        description: '邮箱已被占用',
      });
    });

    it('会话切换取消请求时不弹出网络错误', () => {
      const signal = AbortSignal.abort();
      const error = Object.assign(new Error('canceled'), {
        code: 'ERR_CANCELED',
      });

      errorHandler(error, { signal });

      expect(message.error).not.toHaveBeenCalled();
      expect(notification.error).not.toHaveBeenCalled();
      expect(mockHistoryReplace).not.toHaveBeenCalled();
    });

    it('should redirect to login on 401 without showing message', () => {
      const error: any = new Error('Unauthorized');
      error.response = { status: 401, data: {} };

      errorHandler(error, {});

      expect(mockHistoryReplace).toHaveBeenCalledWith('/user/login?retry=1');
      expect(message.error).not.toHaveBeenCalled();
      expect(notification.error).not.toHaveBeenCalled();
    });

    it('仍为角色权限请求的 401 跳转登录', () => {
      const error = Object.assign(new Error('Unauthorized'), {
        response: { status: 401 },
      });

      errorHandler(error, { expectedUserId: 'initial-account' });

      expect(mockHistoryReplace).toHaveBeenCalledWith('/user/login?retry=1');
      expect(message.error).not.toHaveBeenCalled();
      expect(notification.error).not.toHaveBeenCalled();
    });

    it.each([
      ['another-account', null, 'user'],
      ['initial-account', 'other-tenant', 'tenant'],
      ['initial-account', null, undefined],
      [undefined, null, undefined],
    ] as const)(
      '已发送角色请求的 401 按当前主体和租户处理 %s %s',
      async (userId, tenantId, changed) => {
        const options = {
          expectedUserId: 'initial-account',
          expectedTenantId: null,
        };
        const unauthorized = Object.assign(new Error('Unauthorized'), {
          config: options,
          response: { status: 401 },
        });
        vi.mocked(getAccessTokenSnapshot).mockResolvedValueOnce(
          userId ? { userId, token: 'test-token' } : undefined,
        );
        vi.mocked(getAbpHeaders).mockReturnValueOnce(
          tenantId ? { __tenant: tenantId } : {},
        );
        const pair = errorConfig.responseInterceptors?.[1];
        if (!Array.isArray(pair) || !pair[1])
          throw new Error('缺少 401 会话拦截器');
        const result = pair[1](unauthorized);
        await expect(result).rejects.toBeInstanceOf(Error);
        const failure = await result.catch((error: Error) => error);
        if (changed) {
          expect(failure).toEqual(
            new RequestSessionContextChangedError(changed),
          );
          expect(() => errorHandler(failure, options)).toThrow(failure);
          expect(mockHistoryReplace).not.toHaveBeenCalled();
        } else {
          expect(failure).toBe(unauthorized);
          errorHandler(failure, options);
          expect(mockHistoryReplace).toHaveBeenCalledWith(
            '/user/login?retry=1',
          );
        }
      },
    );

    it.each([403, 500])('角色权限请求的 %i 由编辑器展示', (status) => {
      const error = Object.assign(new Error('Request failed'), {
        response: { status },
      });

      expect(() =>
        errorHandler(error, { expectedUserId: 'initial-account' }),
      ).toThrow(error);
      expect(mockHistoryReplace).not.toHaveBeenCalled();
      expect(message.error).not.toHaveBeenCalled();
      expect(notification.error).not.toHaveBeenCalled();
    });

    it('角色与菜单保存绑定会话后仍展示服务端拒绝原因', () => {
      const error = Object.assign(new Error('Request failed'), {
        response: {
          status: 409,
          data: { error: { message: '请先解除部门绑定' } },
        },
      });
      errorHandler(error, {
        expectedUserId: 'initial-account',
        showRequestError: true,
      });
      expect(notification.error).toHaveBeenCalled();
      expect(
        JSON.stringify(vi.mocked(notification.error).mock.calls),
      ).toContain('请先解除部门绑定');
    });
    it('should show ABP error message on 403', () => {
      const error: any = new Error('Forbidden');
      error.response = {
        status: 403,
        data: { error: { message: '没有权限执行该操作' } },
      };

      errorHandler(error, {});

      expect(message.error).toHaveBeenCalledWith({
        content: '没有权限执行该操作',
        key: 'http-403',
      });
    });

    it('should join validation errors on 403', () => {
      const error: any = new Error('Forbidden');
      error.response = {
        status: 403,
        data: {
          error: {
            message: 'Validation failed',
            validationErrors: [
              { message: '名称必填' },
              { message: '邮箱格式错误' },
            ],
          },
        },
      };

      errorHandler(error, {});

      expect(message.error).toHaveBeenCalledWith({
        content: '名称必填; 邮箱格式错误',
        key: 'http-403',
      });
    });

    it('should show Chinese fallback (never axios English) on 403 without ABP message', () => {
      const error: any = new Error('Request failed with status code 403');
      error.response = { status: 403, data: '' };

      errorHandler(error, {});

      expect(message.error).toHaveBeenCalledTimes(1);
      expect(message.error).toHaveBeenCalledWith({
        content: '没有权限执行此操作',
        key: 'http-403',
      });
      expect(notification.error).not.toHaveBeenCalled();
    });

    it('should show retry hint with camelCase retryAfterSeconds on 429', () => {
      const error: any = new Error('Too Many Requests');
      error.response = {
        status: 429,
        data: { error: { data: { retryAfterSeconds: 90 } } },
      };

      errorHandler(error, {});

      expect(message.error).toHaveBeenCalledWith(
        '操作过于频繁，请在 1 分 30 秒 后重试',
      );
    });

    it('should show retry hint with seconds on 429', () => {
      const error: any = new Error('Too Many Requests');
      error.response = {
        status: 429,
        data: { error: { data: { RetryAfterSeconds: 90 } } },
      };

      errorHandler(error, {});

      expect(message.error).toHaveBeenCalledWith(
        '操作过于频繁，请在 1 分 30 秒 后重试',
      );
    });

    it('should show generic limit message on 429 without seconds', () => {
      const error: any = new Error('Too Many Requests');
      error.response = { status: 429, data: {} };

      errorHandler(error, {});

      expect(message.error).toHaveBeenCalledWith(
        '该操作已被限制，请联系管理员',
      );
    });

    it('should open error notification for other response errors', () => {
      const error: any = new Error('Server Error');
      error.response = {
        status: 500,
        data: { error: { message: '服务器内部错误' } },
      };

      errorHandler(error, {});

      expect(notification.error).toHaveBeenCalledWith({
        title: 'HTTP 500',
        description: '服务器内部错误',
      });
      expect(message.error).not.toHaveBeenCalled();
    });

    it('should NOT open global notification for 404 (business semantics, page-level catch)', () => {
      const error: any = new Error('Not Found');
      error.response = { status: 404, data: {} };

      errorHandler(error, {});
      errorHandler(error, {
        expectedUserId: 'operator',
        showRequestError: true,
      });

      expect(notification.error).not.toHaveBeenCalled();
      expect(message.error).not.toHaveBeenCalled();
    });

    it('更新 App 实例后，旧实例的清理不会解绑新实例', () => {
      const current = {
        message: { error: vi.fn() },
        notification: { error: vi.fn() },
      };
      const detach = bindRequestFeedback(current);
      unbind();
      try {
        errorHandler(new Error('网络错误'), {});
        errorHandler(
          Object.assign(new Error('服务异常'), { response: { status: 500 } }),
          {},
        );
        expect(current.message.error).toHaveBeenCalledExactlyOnceWith(
          '网络错误',
        );
        expect(current.notification.error).toHaveBeenCalledExactlyOnceWith({
          title: 'HTTP 500',
          description: '服务异常',
        });
        expect(message.error).not.toHaveBeenCalled();
        expect(notification.error).not.toHaveBeenCalled();
      } finally {
        detach();
      }
    });

    it('卸载后的迟到错误不会使用旧实例或在新会话重放', () => {
      unbind();
      errorHandler(new Error('旧会话错误'), {});
      unbind = bindRequestFeedback({ message, notification });
      expect(message.error).not.toHaveBeenCalled();
    });

    it('should show offline message when navigator is offline', () => {
      const error: any = new Error('Network Error');

      const originalOnLine = navigator.onLine;
      Object.defineProperty(navigator, 'onLine', {
        configurable: true,
        get: () => false,
      });

      try {
        errorHandler(error, {});

        expect(message.error).toHaveBeenCalledWith('网络不可用');
      } finally {
        Object.defineProperty(navigator, 'onLine', {
          configurable: true,
          get: () => originalOnLine,
        });
      }
    });

    it('should show error message for generic errors', () => {
      errorHandler(new Error('Generic error'), {});

      expect(message.error).toHaveBeenCalledWith('Generic error');
    });
  });

  describe('requestInterceptors', () => {
    const interceptor = errorConfig.requestInterceptors?.[0] as (config: {
      url?: string;
      method?: string;
      headers?: Record<string, string>;
      expectedTenantId?: string | null;
      expectedUserId?: string;
    }) => Promise<{ url?: string; headers: Record<string, string> }>;

    it('should attach ABP headers and bearer token', async () => {
      vi.mocked(getAccessToken).mockResolvedValue('token-1');
      vi.mocked(getAbpHeaders).mockReturnValue({ 'x-tenant': 'tenant-1' });

      const result = await interceptor({
        url: 'https://api.example.com/users',
        method: 'GET',
      });

      expect(result.url).toBe('https://api.example.com/users');
      expect(result.headers.Authorization).toBe('Bearer token-1');
      expect(result.headers['x-tenant']).toBe('tenant-1');
      expect(result.headers['Accept-Language']).toBe('zh-Hans');
    });

    it('cancels a role update if the tenant header changes before dispatch', async () => {
      vi.mocked(getAbpHeaders).mockReturnValueOnce({
        __tenant: 'another-tenant',
      });
      await expect(
        interceptor({ method: 'PUT', expectedTenantId: null }),
      ).rejects.toMatchObject({
        name: 'RequestSessionContextChangedError',
        scope: 'tenant',
      });
    });

    it.each(['GET', 'PUT'])(
      '同租户切换账号后发送前阻止角色权限 %s',
      async (method) => {
        vi.mocked(getAbpHeaders).mockReturnValueOnce({ __tenant: 'tenant-1' });
        vi.mocked(getAccessTokenSnapshot).mockResolvedValueOnce({
          token: 'replacement-token',
          userId: 'replacement-account',
        });

        await expect(
          interceptor({
            method,
            expectedTenantId: 'tenant-1',
            expectedUserId: 'initial-account',
          }),
        ).rejects.toEqual(new RequestSessionContextChangedError('user'));
        expect(getAccessToken).not.toHaveBeenCalled();
      },
    );

    it('角色权限请求仍使用同一账号的新令牌并附加已核对的租户', async () => {
      vi.mocked(getAbpHeaders).mockReturnValueOnce({ __tenant: 'tenant-1' });
      vi.mocked(getAccessTokenSnapshot).mockResolvedValueOnce({
        token: 'refreshed-token',
        userId: 'initial-account',
      });

      const result = await interceptor({
        method: 'PUT',
        expectedTenantId: 'tenant-1',
        expectedUserId: 'initial-account',
      });

      expect(result.headers).toMatchObject({
        Authorization: 'Bearer refreshed-token',
        __tenant: 'tenant-1',
      });
      expect(getAccessTokenSnapshot).toHaveBeenCalledTimes(1);
      expect(getAccessToken).not.toHaveBeenCalled();
    });

    it('should pass through config without Authorization when no token', async () => {
      vi.mocked(getAccessToken).mockResolvedValue(undefined);

      const result = await interceptor({
        url: 'https://api.example.com/users',
        method: 'GET',
      });

      expect(result.url).toBe('https://api.example.com/users');
      expect(result.headers.Authorization).toBeUndefined();
    });
  });
});

describe('isNotFound', () => {

  it('识别 response.status 为 404 的错误', () => {
    const error = Object.assign(new Error('HTTP 404'), {
      response: { status: 404 },
    });
    expect(isNotFound(error)).toBe(true);
  });

  it.each([403, 500])('非 404 状态码返回 false（%d）', (status) => {
    const error = Object.assign(new Error(`HTTP ${status}`), {
      response: { status },
    });
    expect(isNotFound(error)).toBe(false);
  });

  it('无 response 形态（网络层错误/null）返回 false 而不是抛错', () => {
    expect(isNotFound(new Error('Network Error'))).toBe(false);
    expect(isNotFound(null)).toBe(false);
    expect(isNotFound(undefined)).toBe(false);
  });
});
