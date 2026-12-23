import type { RequestOptions } from '@@/plugin-request/request';
import { type RequestConfig, getIntl, getLocale, history } from '@umijs/max';
import type { App } from 'antd';
import { toAbpCulture } from './abp/culture';
import { getAccessToken, getAccessTokenSnapshot } from './abp/oidc';
import { getAbpHeaders } from './abp/tenant';
import { formatRetryAfter } from './utils/format';
import { LOGIN_RETRY_PATH } from './utils/redirect';

export type AbpValidationError = { message?: string; members?: string[] };

type AbpError = {
  error?: {
    code?: string;
    message?: string;
    details?: string;
    validationErrors?: AbpValidationError[];
  };
};

type AppApi = ReturnType<typeof App.useApp>;
type RequestFeedback = {
  message: Pick<AppApi['message'], 'error'>;
  notification: Pick<AppApi['notification'], 'error'>;
};

let feedback: RequestFeedback | undefined;
// 外部约束：Umi 的账号和头像请求早于 App 挂载。修改风险：不暂存首次错误会丢失提示，卸载后继续排队会污染新会话。
let startupErrors: ((app: RequestFeedback) => void)[] | undefined = [];

export function bindRequestFeedback(app: RequestFeedback) {
  feedback = app;
  for (const show of startupErrors ?? []) show(app);
  startupErrors = undefined;
  return () => {
    if (feedback === app) feedback = undefined;
  };
}

function showError(show: (app: RequestFeedback) => void) {
  if (feedback) show(feedback);
  else startupErrors?.push(show);
}

export function isNotFound(error: unknown): boolean {
  return (
    (error as { response?: { status?: number } } | null)?.response?.status ===
    404
  );
}

export class RequestSessionContextChangedError extends Error {
  constructor(readonly scope: 'tenant' | 'user') {
    super(
      scope === 'tenant'
        ? '租户已切换，请重新打开页面。'
        : '登录账号已更换或会话已失效，请重新打开页面。',
    );
    this.name = 'RequestSessionContextChangedError';
  }
}

function getAntiForgeryHeaders(): Record<string, string> {
  if (typeof document === 'undefined') {
    return {};
  }
  const token = document.cookie
    .split('; ')
    .find((row) => row.startsWith('XSRF-TOKEN='))
    ?.slice('XSRF-TOKEN='.length);
  if (!token) {
    return {};
  }
  return { RequestVerificationToken: decodeURIComponent(token) };
}

export const errorConfig = {
  errorConfig: {
    errorThrower: (res) => {
      const payload = res as { success?: boolean } & AbpError;
      if (payload.success === false) {
        const error: any = new Error(
          payload.error?.message || 'Request failed',
        );
        error.name = 'BizError';
        error.info = payload.error;
        throw error;
      }
    },
    errorHandler: (error: any, opts: any) => {
      if (opts?.signal?.aborted && error.code === 'ERR_CANCELED') return;
      if (
        opts?.showRequestError &&
        !opts.skipErrorHandler &&
        error instanceof RequestSessionContextChangedError
      ) {
        const description = error.message;
        showError(({ notification }) =>
          notification.error({ title: '会话已变更', description }),
        );
      }
      if (
        opts?.skipErrorHandler ||
        error instanceof RequestSessionContextChangedError
      )
        throw error;
      if (error.response?.status === 401) {
        history.replace(LOGIN_RETRY_PATH);
        return;
      }
      if (opts?.expectedUserId !== undefined && !opts.showRequestError)
        throw error;
      const abpError = error.response?.data?.error as AbpError['error'];
      const validationErrors = abpError?.validationErrors;
      if (
        error.response?.status === 400 &&
        abpError?.code === 'Client:ValidationFailed' &&
        Array.isArray(validationErrors) &&
        opts?.onValidationErrors?.(validationErrors)
      )
        return;
      const validationText = Array.isArray(validationErrors)
        ? validationErrors
            .map((item) => item?.message)
            .filter(Boolean)
            .join('; ')
        : undefined;
      const text =
        validationText ||
        abpError?.details ||
        abpError?.message ||
        error.message;
      if (error.response?.status === 403) {
        const forbiddenText =
          validationText ||
          abpError?.details ||
          abpError?.message ||
          '没有权限执行此操作';
        showError(({ message }) =>
          message.error({ content: forbiddenText, key: 'http-403' }),
        );
        return;
      }
      if (error.response?.status === 429) {
        const data = (error.response.data?.error?.data ?? {}) as Record<
          string,
          any
        >;
        const seconds = Number(
          data.RetryAfterSeconds ?? data.retryAfterSeconds ?? 0,
        );
        const retryText =
          seconds > 0
            ? `操作过于频繁，请在 ${formatRetryAfter(seconds)} 后重试`
            : '该操作已被限制，请联系管理员';
        showError(({ message }) => message.error(retryText));
        return;
      }
      if (error.response) {
        if (isNotFound(error)) {
          if (process.env.NODE_ENV === 'development') {
            console.warn(
              '[request] 404 silenced (page layer should catch):',
              error.config?.url?.split(/[?#]/, 1)[0],
            );
          }
          return;
        }
        const title = `HTTP ${error.response.status}`;
        showError(({ notification }) =>
          notification.error({ title, description: text }),
        );
        return;
      }
      if (typeof navigator !== 'undefined' && !navigator.onLine) {
        showError(({ message }) =>
          message.error(
            getIntl().formatMessage({
              id: 'app.request.offline',
              defaultMessage: '网络不可用',
            }),
          ),
        );
        return;
      }
      showError(({ message }) => message.error(text || '请求失败'));
    },
  },
  requestInterceptors: [
    async (config: RequestOptions) => {
      const expectedUserId = config.expectedUserId;
      const credential =
        expectedUserId === undefined
          ? { token: await getAccessToken(), userId: undefined }
          : await getAccessTokenSnapshot();
      const tenantHeaders = getAbpHeaders();
      if (
        config.expectedTenantId !== undefined &&
        (tenantHeaders.__tenant ?? null) !== config.expectedTenantId
      ) {
        throw new RequestSessionContextChangedError('tenant');
      }
      if (
        expectedUserId !== undefined &&
        (!credential?.token || credential.userId !== expectedUserId)
      ) {
        throw new RequestSessionContextChangedError('user');
      }
      const headers = {
        ...(config.headers || {}),
        ...tenantHeaders,
        ...getAntiForgeryHeaders(),
      } as Record<string, string>;
      if (credential?.token) {
        headers.Authorization = `Bearer ${credential.token}`;
      }
      if (typeof document !== 'undefined') {
        headers['Accept-Language'] = toAbpCulture(getLocale());
      }
      return {
        ...config,
        headers,
      };
    },
  ],
  responseInterceptors: [
    async (response: any) => {
      const endpoint: string = (response?.config?.url || '').split(
        /[?#]/,
        1,
      )[0];
      const contentType: string =
        response?.headers?.['content-type'] ||
        response?.headers?.get?.('content-type') ||
        '';
      const status: number = response?.status ?? 0;
      if (
        (endpoint.includes('/api/') || endpoint.includes('/signalr-hubs/')) &&
        status >= 200 &&
        status < 300 &&
        contentType.includes('text/html')
      ) {
        throw new Error(`接口返回了 HTML 页面，请核对后端路由：${endpoint}`);
      }
      return response;
    },
    [
      (response) => response,
      async (error) => {
        const failure = error as Error & {
          config?: RequestOptions;
          response?: { status: number; config?: RequestOptions };
        };
        const options = failure?.config ?? failure?.response?.config;
        if (
          failure?.response?.status === 401 &&
          options?.expectedUserId !== undefined
        ) {
          const current = await getAccessTokenSnapshot();
          if (
            options.expectedTenantId !== undefined &&
            (getAbpHeaders().__tenant ?? null) !== options.expectedTenantId
          ) {
            throw new RequestSessionContextChangedError('tenant');
          }
          if (current && current.userId !== options.expectedUserId) {
            throw new RequestSessionContextChangedError('user');
          }
        }
        throw error;
      },
    ],
  ],
} satisfies RequestConfig;
